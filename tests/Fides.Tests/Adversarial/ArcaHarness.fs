/// Arca's own GitHub adapter (EchelonFoundry.Arca.GitHub 0.7.1, from the
/// verified vendor feed) run against the GitHub simulator, with a Fides token
/// provider. Nothing here stands in for Arca: the adapter decides what to send,
/// the simulator is GitHub, and this module only carries each request across
/// and keeps what was sent (FID-TEST-006, FID-TEST-009).
module Fides.Tests.Adversarial.ArcaHarness

open System
open Fides
open Fides.Client
open Fides.Acceptance.GitHubSimulator

/// The simulated GitHub as one test holds it, and the requests that reached it.
type Github(initial: World) =
    member val World = initial with get, set

    /// What the repositories hold; see `Contents`.
    member val Contents: Map<string, Map<string, string>> = Map.empty with get, set

    /// What the adapter sent to GitHub, in order.
    member this.Sent = this.World.Requests

    /// Requests to GitHub's REST API that could change something: anything
    /// but a read. The OAuth token endpoint is the exchange's, not Arca's.
    member this.Mutations =
        this.World.Requests
        |> List.filter (fun r -> r.Url.StartsWith "https://api.github.com/" && r.Method <> "GET" && r.Method <> "HEAD")

    /// Every token GitHub has issued so far, for checking that none appears in
    /// anything a refusal reports.
    member this.IssuedTokens =
        Seq.append (this.World.AccessTokens |> Seq.map (fun kv -> kv.Key)) (this.World.RefreshTokens |> Seq.map (fun kv -> kv.Key))
        |> List.ofSeq

let private methodName (method': Arca.GitHub.HttpMethod) =
    if method'.IsGet then "GET"
    elif method'.IsPost then "POST"
    elif method'.IsPatch then "PATCH"
    elif method'.IsPut then "PUT"
    else "DELETE"

let private headers (authorized: Arca.GitHub.Authorized) =
    let request = authorized.Request

    let credential =
        authorized.Credential
        |> Option.map (fun token ->
            let name, value = Arca.AccessToken.authorization token
            name, value)
        |> Option.toList

    [ for name, value in request.Headers -> name, value ] @ credential

/// The repository contents a test gives GitHub to serve: `owner/name` to its
/// files. Who may see them is decided by the simulator's repository
/// permission, never here.
type Contents = Map<string, Map<string, string>>

let private sha (text: string) =
    System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes text) |> Convert.ToHexString |> fun s -> s.ToLowerInvariant()

let private blobSha (content: string) =
    sha ($"blob {System.Text.Encoding.UTF8.GetByteCount content}\u0000" + content)

let private head (files: Map<string, string>) =
    sha (files |> Map.toList |> List.map (fun (p, c) -> p + blobSha c) |> String.concat "\n")

let private json (pairs: (string * Fides.JsonWrite.Value) list) = Fides.JsonWrite.render (Fides.JsonWrite.Object pairs)

/// What GitHub says about a repository's contents once the repository
/// permission has let the request through: the branch head and one file.
let private serve (files: Map<string, string>) (meth: string) (rest: string) (query: string) =
    let text = Fides.JsonWrite.String
    let headSha = head files

    let created (name: string) = Some(201, json [ "sha", text (sha (name + headSha)) ])

    match rest with
    | "git/trees" when meth = "POST" -> created "tree"
    | "git/commits" when meth = "POST" -> created "commit"
    | "git/refs/heads/main" when meth = "PATCH" -> Some(200, json [ "ref", text "refs/heads/main"; "object", Fides.JsonWrite.Object [ "sha", text (sha ("commit" + headSha)) ] ])
    | path when meth = "GET" && path.StartsWith "git/commits/" ->
        Some(200, json [ "sha", text headSha; "tree", Fides.JsonWrite.Object [ "sha", text (sha ("tree0" + headSha)) ]; "parents", Fides.JsonWrite.Array [] ])
    | "git/ref/heads/main" -> Some(200, json [ "ref", text "refs/heads/main"; "object", Fides.JsonWrite.Object [ "sha", text headSha; "type", text "commit" ] ])
    | "branches/main" -> Some(200, json [ "name", text "main"; "protected", Fides.JsonWrite.Bool false ])
    | "rules/branches/main" -> Some(200, "[]")
    | path when path.StartsWith "contents/" ->
        let file = Uri.UnescapeDataString(path.Substring "contents/".Length)

        match files.TryFind file with
        | Some content ->
            Some(
                200,
                json
                    [ "type", text "file"
                      "path", text file
                      "name", text (file.Split('/') |> Array.last)
                      "size", Fides.JsonWrite.Number(int64 (System.Text.Encoding.UTF8.GetByteCount content))
                      "sha", text (blobSha content)
                      "encoding", text "base64"
                      "content", text (Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes content)) ]
            )
        | None -> Some(404, json [ "message", text "Not Found" ])
    | _ -> None

let private repositoryOf (url: string) =
    let uri = Uri url

    match uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) with
    | [| "repos"; owner; name; _ |] | [| "repos"; owner; name; _; _ |] | [| "repos"; owner; name; _; _; _ |] | [| "repos"; owner; name; _; _; _; _ |] ->
        Some($"{owner}/{name}", uri.AbsolutePath.Substring($"/repos/{owner}/{name}/".Length), uri.Query)
    | _ -> None

/// Hands a request to the simulator. A request for something inside a
/// repository is first put to GitHub's permission for that repository (the
/// simulator's answer to `GET /repos/owner/name` for this credential) and is
/// served only if GitHub would let the credential see it; the request that is
/// recorded is the one Arca sent.
let private route (contents: Contents) (world: World) (simulated: SimRequest) =
    match repositoryOf simulated.Url with
    | None -> handle world simulated
    | Some(repository, rest, query) ->
        let permission = { simulated with Method = "GET"; Url = $"https://api.github.com/repos/{repository}"; Body = "" }
        let checked', outcome = handle world permission
        let recorded = { checked' with Requests = world.Requests @ [ simulated ] }

        match outcome with
        | Responded(200, _) ->
            match serve (contents.TryFind repository |> Option.defaultValue Map.empty) simulated.Method rest query with
            | Some(status, body) -> recorded, Responded(status, body)
            | None -> recorded, Responded(404, json [ "message", Fides.JsonWrite.String "Not Found" ])
        | other -> recorded, other

/// Arca's host over the simulator: each request is handed to GitHub as it
/// arrives, with the credential Arca attached, and answered as GitHub would.
let host (github: Github) (tokens: Arca.TokenProvider) : Arca.GitHub.Host =
    { Send =
        fun authorized ->
            async {
                let request = authorized.Request

                let simulated: SimRequest =
                    { Method = methodName request.Method
                      Url = request.Url
                      Headers = headers authorized
                      Body = request.Body |> Option.defaultValue "" }

                let next, outcome = route github.Contents github.World simulated
                github.World <- next

                match outcome with
                | Responded(status, body) -> return Arca.GitHub.HttpOutcome.Response(status, Map.empty, body)
                | Unreachable -> return Arca.GitHub.HttpOutcome.Failed Arca.GitHub.HttpFailure.Network
            }
      Wait = fun _ -> async { return () }
      Tokens = tokens }

/// The Arca data location a repository `owner/name` names.
let location (repository: string) =
    let owner, name = repository.Split('/') |> fun parts -> parts[0], parts[1]

    match Arca.DataLocation.create owner name "main" "" with
    | Ok location -> location
    | Error problem -> failwith $"{problem}"

/// A namespace for one application at `repository`.
let namespaceAt (repository: string) =
    let binding: Arca.ApplicationBinding =
        { Application = Arca.AppId.create "chrona" |> Result.defaultWith (fun e -> failwith $"{e}")
          Environment = { Kind = Arca.EnvironmentKind.Test; Name = "test" }
          Location = location repository }

    Arca.Namespace.ofApplication binding |> Result.defaultWith (fun e -> failwith $"{e}")

/// Arca's GitHub storage for `repository`, over the simulator.
let storage (github: Github) (tokens: Arca.TokenProvider) (repository: string) : Arca.StorageProvider =
    let config = Arca.GitHub.GitHubConfig.create (location repository)
    Arca.GitHub.GitHubStorage.provider (host github tokens) config

/// A one-record create operation in `namespace'`.
let writeOperation (namespace': Arca.Namespace) =
    let path = Arca.RelativePath.parse "records/invoice-1.json" |> Result.defaultWith (fun e -> failwith $"{e}")

    let metadata: Arca.OperationMetadata =
        { Summary = "issue invoice"
          Actor = { Kind = Arca.ActorKind.Human; Id = Arca.ActorId.create "octocat" |> Result.defaultWith (fun e -> failwith $"{e}") }
          ProviderIdentity = None
          ExecutionId = None
          CorrelationId = Arca.CorrelationId.create "corr-1" |> Result.defaultWith (fun e -> failwith $"{e}")
          IdempotencyKey = Arca.IdempotencyKey.create "key-00000001" |> Result.defaultWith (fun e -> failwith $"{e}") }

    Arca.Operation.create namespace' metadata [ Arca.Change.Create(path, "{\"total\":1}") ]
    |> Result.defaultWith (fun e -> failwith $"{e}")

let relativePath (text: string) =
    Arca.RelativePath.parse text |> Result.defaultWith (fun e -> failwith $"{e}")

open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser

/// The exchange core behind HTTP, running against `github`.
let private exchangeOver (github: Github) (path: string) (body: string) =
    async {
        let request: Service.HostRequest =
            { Method = "POST"
              Path = path
              Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
              Body = body }

        let next, (response: Service.HostResponse, _) =
            Fides.Acceptance.SimulatedHost.run true github.World (Service.handle Fides.Acceptance.ExchangeFixture.configuration request)

        github.World <- next
        return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
    }

/// A Fides client signed in as `user` through the exchange and `github`. The
/// browser's clock starts at the scenarios' epoch, which is GitHub's.
let signedIn (github: Github) (user: User) =
    let browser = Browser(epoch, exchangeOver github)
    let client = FidesClient.create Fides.Tests.FakeBrowser.configuration Fides.Tests.FakeBrowser.catalog browser.Ports
    run (client.SignIn MemoryOnly) |> ignore
    let url = Uri(Seq.last browser.Navigations)
    let query = url.Query.TrimStart('?').Split('&') |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1]) |> Map.ofArray
    let next, code = authorize user query["redirect_uri"] query["code_challenge"] github.World
    github.World <- next

    match run (client.CompleteCallback [ "code", code; "state", query["state"] ]) with
    | CompletedSignIn _ -> ()
    | other -> failwith $"sign-in failed: {CallbackOutcome.code other}"

    browser, client
