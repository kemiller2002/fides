namespace Fides.Authority

open System
open Fides
open Fides.Effect
open Fides.Service

/// The Arca repository gateway (FID-CEN-011 to FID-CEN-014). An application
/// calls it with its own access token and the paths of GitHub's REST API;
/// the gateway decides, from the token's registered client alone, whether
/// the repository and the action are that application's, and only then
/// calls GitHub with the signed-in person's own GitHub token. GitHub
/// therefore still enforces what the person and the App installation may
/// do: the gateway can narrow that, never widen it.
module Gateway =
    /// The path prefix the gateway answers under.
    [<Literal>]
    let Prefix = "/arca"

    /// What a request would do to a repository.
    let actionOf (httpMethod: string) =
        match httpMethod.ToUpperInvariant() with
        | "GET"
        | "HEAD" -> Some Read
        | "POST"
        | "PUT"
        | "PATCH"
        | "DELETE" -> Some Write
        | _ -> None

    /// The parts of a repository's API an application's data needs: its
    /// files and the Git objects behind them. Settings, hooks, secrets,
    /// collaborators, Actions and deletion of the repository are not among
    /// them, whatever the person could do at GitHub.
    let private families = [ "contents"; "git"; "branches"; "commits"; "compare"; "rules" ]

    type Target =
        /// `GET /user`: who the token's person is.
        | Self
        | Repository of repository: string * action: ResourceAction

    /// What a gateway path asks for, or `None` for a path the gateway does
    /// not serve. The path is taken literally: an encoded character, a
    /// dot segment or an empty segment is refused rather than interpreted,
    /// so the path the policy sees is the path GitHub sees.
    let target (httpMethod: string) (path: string) : Target option =
        let segments = path.Split '/' |> Array.toList

        let literal (segment: string) =
            segment <> ""
            && segment <> "."
            && segment <> ".."
            && segment |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '-' || c = '_' || c = '.' || c = '~' || c = '+' || c = '@' || c = ',' || c = '=' || c = ' ')

        match segments, actionOf httpMethod with
        | [ ""; "user" ], Some Read -> Some Self
        | "" :: "repos" :: owner :: name :: rest, Some action when List.forall literal (owner :: name :: rest) ->
            match rest, action with
            // The repository itself can be read, never changed or deleted.
            | [], Read -> Some(Repository($"{owner}/{name}", Read))
            | family :: _, action when List.contains family families -> Some(Repository($"{owner}/{name}", action))
            | _ -> None
        | _ -> None

    let private refuse (cors: (string * string) list) (status: int) (code: string) (client: string option) (principal: string option) =
        Web.json status cors (JsonWrite.Object [ "message", JsonWrite.String code; "error", JsonWrite.String code ]),
        Web.audit "gateway" client principal code

    /// Answers a gateway request.
    let handle (configuration: AuthorityConfiguration) (request: HostRequest) (path: string) (query: string) : Effect<HostResponse * AuditRecord> =
        let origin = Web.origin request

        let cors =
            match origin with
            | Some origin when (Registry.clientOfOrigin configuration origin).IsSome -> Web.cors origin
            | _ -> []

        if request.Method = "OPTIONS" then
            Done({ Status = 204; Headers = Web.baseHeaders @ cors; Body = "" }, Web.audit "gateway" None None "preflight")
        else
            effect {
                match! Oidc.caller configuration request with
                | Error Oidc.NotAuthenticated -> return refuse (cors @ [ "WWW-Authenticate", "Bearer" ]) 401 "invalid_token" None None
                | Error Oidc.Unavailable -> return refuse cors 503 "temporarily_unavailable" None None
                | Ok caller ->
                    let client = Some caller.Client.ClientId
                    let principal = Some caller.Session.Record.Subject
                    let deny = refuse cors 403

                    // A token is used from its own application's pages only.
                    if origin |> Option.exists (fun origin -> not (List.contains origin (Registry.origins caller.Client))) then
                        return deny "origin_not_this_clients" client principal
                    else
                        match target request.Method path with
                        | None -> return deny "operation_not_permitted" client principal
                        | Some(Repository(repository, action)) when not ((Registry.allowed caller.Client repository).Contains action) ->
                            return deny (if action = Write then "write_not_permitted" else "repository_not_permitted") client principal
                        | Some _ ->
                            match! Sessions.grant configuration caller.Keys caller.Now caller.Session with
                            | Sessions.Ended -> return refuse (cors @ [ "WWW-Authenticate", "Bearer" ]) 401 "invalid_token" client principal
                            | Sessions.Busy -> return refuse (cors @ [ "Retry-After", "1" ]) 503 "temporarily_unavailable" client principal
                            | Sessions.Down -> return refuse cors 502 "provider_unavailable" client principal
                            | Sessions.Granted(grant, _) ->
                                let endpoints = configuration.Upstream.Endpoints

                                let upstream: ProviderRequest =
                                    { Method = request.Method.ToUpperInvariant()
                                      Url = endpoints.ApiUrl + path + (if query = "" then "" else "?" + query)
                                      Headers =
                                        [ "Authorization", "Bearer " + Secret.reveal grant.AccessToken
                                          "Accept", "application/vnd.github+json"
                                          "X-GitHub-Api-Version", "2022-11-28"
                                          "User-Agent", endpoints.UserAgent ]
                                      Body = (if request.Body = "" then NoBody else Json request.Body) }

                                match! send upstream with
                                // GitHub did not answer: nothing is assumed (fail closed).
                                | Failed _ -> return refuse cors 502 "provider_unavailable" client principal
                                | Responded response ->
                                    // GitHub's headers do not travel, so a rate
                                    // limit is restated in the headers Arca
                                    // reads: it is an outage, not a denial.
                                    let limited =
                                        (response.Status = 403 || response.Status = 429)
                                        && response.Body.Contains("rate limit", StringComparison.OrdinalIgnoreCase)

                                    let limit =
                                        if limited then
                                            [ "Retry-After", "60"; "x-ratelimit-remaining", "0"; "Access-Control-Expose-Headers", "Retry-After, x-ratelimit-remaining" ]
                                        else
                                            []

                                    return
                                        { Status = response.Status
                                          Headers = Web.baseHeaders @ [ "Content-Type", "application/json; charset=utf-8" ] @ cors @ limit
                                          Body = response.Body },
                                        Web.audit "gateway" client principal (if response.Status < 400 then "forwarded" else $"provider_{response.Status}")
            }
