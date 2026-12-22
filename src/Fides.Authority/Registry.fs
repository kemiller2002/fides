namespace Fides.Authority

open System
open Fides

/// What an application may do with a repository through the gateway.
type ResourceAction =
    | Read
    | Write

/// One repository an application may reach, and how (FID-CEN-012).
type Resource =
    { Repository: RepositoryName
      Actions: Set<ResourceAction> }

/// A registered downstream application: a public OpenID Connect client. It
/// has no secret, since it runs in a browser; what protects it is its exact
/// redirect URIs and PKCE (FID-CEN-002).
type Client =
    { ClientId: string
      Name: string
      /// Exact addresses the authority may send an authorization response to.
      RedirectUris: string list
      /// Exact addresses the authority may send the browser to after logout.
      PostLogoutRedirectUris: string list
      /// The repositories this application may reach, and nothing else.
      Resources: Resource list }

/// How long things live (FID-CEN-006, FID-CEN-009).
type Lifetimes =
    { AccessToken: TimeSpan
      IdToken: TimeSpan
      AuthorizationCode: TimeSpan
      PendingSignIn: TimeSpan
      /// A session ends when nothing has used it for this long.
      SessionIdle: TimeSpan
      /// A session ends this long after sign-in, whatever its use.
      SessionAbsolute: TimeSpan }

/// The one upstream GitHub App of this environment (FID-CEN-001).
type Upstream =
    { Provider: IdentityProvider
      Endpoints: GitHub.Endpoints
      ClientId: string
      ClientSecret: SecretReference }

/// The authority's configuration. It holds references to secrets, never the
/// secrets.
type AuthorityConfiguration =
    { /// The issuer identifier: the authority's https origin.
      Issuer: string
      Upstream: Upstream
      /// RSA private keys (PEM) by reference; the first signs.
      SigningKeys: SecretReference list
      /// The key document that seals GitHub credentials at rest.
      SealingKey: SecretReference
      Clients: Map<string, Client>
      Lifetimes: Lifetimes }

module Registry =
    /// The lifetimes used when the configuration names none.
    let defaultLifetimes =
        { AccessToken = TimeSpan.FromMinutes 5.
          IdToken = TimeSpan.FromMinutes 5.
          AuthorizationCode = TimeSpan.FromSeconds 60.
          PendingSignIn = TimeSpan.FromMinutes 10.
          SessionIdle = TimeSpan.FromHours 8.
          SessionAbsolute = TimeSpan.FromHours 24. }

    /// The one upstream callback: every application signs in through it.
    let callback (configuration: AuthorityConfiguration) = configuration.Issuer + "/oauth2/callback"

    /// The audience of an access token: the repository gateway.
    let gatewayAudience (configuration: AuthorityConfiguration) = configuration.Issuer + "/arca"

    /// The origin of an absolute address.
    let originOf (address: string) =
        match Uri.TryCreate(address, UriKind.Absolute) with
        | true, uri -> uri |> Option.ofObj |> Option.map _.GetLeftPart(UriPartial.Authority)
        | _ -> None

    /// The origins an application's pages are served from.
    let origins (client: Client) = client.RedirectUris |> List.choose originOf |> List.distinct

    /// The application an origin belongs to. Two applications never share one.
    let clientOfOrigin (configuration: AuthorityConfiguration) (origin: string) =
        configuration.Clients |> Map.toList |> List.map snd |> List.tryFind (fun client -> List.contains origin (origins client))

    /// What an application may do with a repository; repository names compare
    /// without regard to case, as GitHub's do.
    let allowed (client: Client) (repository: string) =
        client.Resources
        |> List.tryFind (fun resource -> String.Equals(RepositoryName.value resource.Repository, repository, StringComparison.OrdinalIgnoreCase))
        |> Option.map _.Actions
        |> Option.defaultValue Set.empty

    let private validId (value: string) =
        value.Length > 0 && value.Length <= 100 && value |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '-' || c = '_' || c = '.')

    let private resource (at: string) (element: Text.Json.JsonElement) =
        let actions =
            JsonRead.strings "actions" element
            |> Option.defaultValue []
            |> List.map (function
                | "read" -> Ok Read
                | "write" -> Ok Write
                | other -> Error $"{at}: '{other}' is not 'read' or 'write'")

        match JsonRead.string "repository" element |> Option.map RepositoryName.parse, actions |> List.tryPick (function Error e -> Some e | Ok _ -> None) with
        | _, Some problem -> Error [ problem ]
        | Some(Ok repository), None when not actions.IsEmpty ->
            let actions = actions |> List.choose Result.toOption |> Set.ofList
            // Writing a file needs its current state, so write implies read.
            Ok { Repository = repository; Actions = (if actions.Contains Write then actions.Add Read else actions) }
        | Some(Ok _), None -> Error [ $"{at}: a resource names at least one action" ]
        | _ -> Error [ $"{at}: a resource needs a 'repository' as owner/name" ]

    let private client (allowLoopback: bool) (element: Text.Json.JsonElement) =
        let id = JsonRead.string "clientId" element |> Option.defaultValue ""
        let at = $"client '{id}'"
        let redirects = JsonRead.strings "redirectUris" element |> Option.defaultValue []
        let logouts = JsonRead.strings "postLogoutRedirectUris" element |> Option.defaultValue []
        let resources = JsonRead.array "resources" element |> Option.defaultValue [] |> List.map (resource at)

        let problems =
            [ if not (validId id) then
                  "a client needs a 'clientId' of letters, digits, '-', '_' or '.'"
              if redirects.IsEmpty then
                  $"{at}: at least one redirect URI is required"
              for uri in redirects @ logouts do
                  if not (Configuration.validRedirectUri allowLoopback uri) then
                      $"{at}: '{uri}' is not an exact https address without a fragment"
              yield! resources |> List.collect (function Error e -> e | Ok _ -> []) ]

        match problems with
        | [] ->
            Ok
                { ClientId = id
                  Name = JsonRead.string "name" element |> Option.defaultValue id
                  RedirectUris = redirects
                  PostLogoutRedirectUris = logouts
                  Resources = resources |> List.choose Result.toOption }
        | problems -> Error problems

    let private minutes (name: string) (fallback: TimeSpan) (element: Text.Json.JsonElement option) =
        match element |> Option.bind (JsonRead.int64 name) with
        | Some value when value >= 1L && value <= 43200L -> Ok(TimeSpan.FromMinutes(float value))
        | Some _ -> Error [ $"'{name}' is a whole number of minutes from 1 to 43200" ]
        | None -> Ok fallback

    /// The authority's configuration from its JSON document:
    ///
    /// ```json
    /// {"issuer":"https://fides.example",
    ///  "upstream":{"clientId":"Iv23...","clientSecret":"<secret reference>"},
    ///  "signingKeys":["<secret reference>"],"sealingKey":"<secret reference>",
    ///  "session":{"idleMinutes":480,"absoluteMinutes":1440},
    ///  "clients":[{"clientId":"chrona","name":"Chrona",
    ///    "redirectUris":["https://chrona.example/"],
    ///    "postLogoutRedirectUris":["https://chrona.example/"],
    ///    "resources":[{"repository":"acme/chrona-data","actions":["read","write"]}]}]}
    /// ```
    ///
    /// Every problem is reported at once, and none of them holds a secret.
    let parseWith (allowLoopback: bool) (endpoints: GitHub.Endpoints) (document: string) : Result<AuthorityConfiguration, string list> =
        let read (root: Text.Json.JsonElement) =
            let issuer = JsonRead.string "issuer" root |> Option.defaultValue ""
            let upstream = JsonRead.child "upstream" root
            let clientId = upstream |> Option.bind (JsonRead.string "clientId") |> Option.defaultValue ""
            let clientSecret = upstream |> Option.bind (JsonRead.string "clientSecret") |> Option.defaultValue ""
            let signing = JsonRead.strings "signingKeys" root |> Option.defaultValue []
            let sealing = JsonRead.string "sealingKey" root |> Option.defaultValue ""
            let session = JsonRead.child "session" root
            let clients = JsonRead.array "clients" root |> Option.defaultValue [] |> List.map (client allowLoopback)
            let idle = minutes "idleMinutes" defaultLifetimes.SessionIdle session
            let absolute = minutes "absoluteMinutes" defaultLifetimes.SessionAbsolute session
            let registered = clients |> List.choose Result.toOption

            let shared =
                registered
                |> List.collect (fun client -> origins client |> List.map (fun origin -> origin, client.ClientId))
                |> List.groupBy fst
                |> List.filter (fun (_, owners) -> owners.Length > 1)
                |> List.map (fun (origin, _) -> $"origin '{origin}' is registered to more than one client")

            let problems =
                [ if not (Configuration.validOrigin allowLoopback issuer) then
                      "'issuer' is the authority's https origin, with no path"
                  if clientId = "" || clientSecret = "" then
                      "'upstream' needs the GitHub App's 'clientId' and a 'clientSecret' reference"
                  if signing.IsEmpty || signing |> List.exists String.IsNullOrWhiteSpace then
                      "'signingKeys' lists at least one secret reference"
                  if sealing = "" then
                      "'sealingKey' is a secret reference"
                  if clients.IsEmpty then
                      "at least one client is required"
                  yield! clients |> List.collect (function Error e -> e | Ok _ -> [])
                  yield! registered |> List.countBy _.ClientId |> List.filter (fun (_, n) -> n > 1) |> List.map (fun (id, _) -> $"client '{id}' is registered twice")
                  yield! shared
                  yield! [ idle; absolute ] |> List.collect (function Error e -> e | Ok _ -> []) ]

            match problems, idle, absolute with
            | [], Ok idle, Ok absolute ->
                Some(
                    Ok
                        { Issuer = issuer
                          Upstream =
                            { Provider = GitHub.provider endpoints
                              Endpoints = endpoints
                              ClientId = clientId
                              ClientSecret = SecretReference clientSecret }
                          SigningKeys = signing |> List.map SecretReference
                          SealingKey = SecretReference sealing
                          Clients = registered |> List.map (fun client -> client.ClientId, client) |> Map.ofList
                          Lifetimes = { defaultLifetimes with SessionIdle = min idle absolute; SessionAbsolute = absolute } }
                )
            | problems, _, _ -> Some(Error problems)

        JsonRead.object read document |> Option.defaultValue (Error [ "the authority configuration is not a JSON object" ])

    /// As `parseWith`, for github.com, refusing loopback addresses.
    let parse (document: string) = parseWith false GitHub.githubDotCom document
