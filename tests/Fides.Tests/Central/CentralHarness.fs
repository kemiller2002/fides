/// A harness for the central authority: the pure authority, an in-memory
/// store that honours expiry and atomic take, the GitHub simulator, and
/// browsers that keep cookies the way a browser does.
module Fides.Tests.Central.CentralHarness

open System
open System.Security.Cryptography
open Fides
open Fides.Authority
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator

let issuer = "https://fides.test"
let signingReference = "ref:signing-current"
let sealingReference = fixtureSealingKeyReference
let signingPem = RSA.Create(2048).ExportRSAPrivateKeyPem()
/// A key the authority does not trust: another environment's.
let foreignPem = RSA.Create(2048).ExportRSAPrivateKeyPem()

let chrona = "chrona"
let probe = "probe"
let specula = "specula"
let chronaRedirect = "https://chrona.test/"
let probeRedirect = "https://probe.example/callback"
let speculaRedirect = "https://specula.test/"
let chronaRepository = "acme/chrona-data"
let probeRepository = "acme/probe-data"

/// Twelve further clients, to show the one callback serves any number.
let extraClients = [ for n in 1..12 -> $"extra-{n}", $"https://extra-{n}.test/" ]

let document =
    let client (id: string) (redirect: string) (resources: string) =
        $"""{{"clientId":"{id}","name":"{id}","redirectUris":["{redirect}"],"postLogoutRedirectUris":["{redirect}"],"resources":[{resources}]}}"""

    let clients =
        [ client chrona chronaRedirect $"""{{"repository":"{chronaRepository}","actions":["read","write"]}}"""
          client probe probeRedirect $"""{{"repository":"{probeRepository}","actions":["read","write"]}}"""
          client specula speculaRedirect $"""{{"repository":"{chronaRepository}","actions":["read"]}}""" ]
        @ (extraClients |> List.map (fun (id, redirect) -> client id redirect ""))
        |> String.concat ","

    $"""{{"issuer":"{issuer}","upstream":{{"clientId":"{fixtureClientId}","clientSecret":"ref:client-secret"}},"signingKeys":["{signingReference}"],"sealingKey":"{sealingReference}","session":{{"idleMinutes":60,"absoluteMinutes":480}},"clients":[{clients}]}}"""

let configuration =
    match Registry.parse document with
    | Ok configuration -> configuration
    | Error problems -> failwithf "fixture configuration: %A" problems

/// The world a test runs in: GitHub, the authority's store, and whether the
/// store answers.
type World =
    { GitHub: GitHubSimulator.World
      Store: Map<string, string * DateTimeOffset>
      StoreDown: bool
      Audit: string list }

let epoch = DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero)

let start =
    { GitHub =
        GitHubSimulator.initial epoch
        |> grantRead chronaRepository octocat
        |> grantRead probeRepository octocat
      Store = Map.empty
      StoreDown = false
      Audit = [] }

let advance (by: TimeSpan) (world: World) = { world with GitHub = GitHubSimulator.advance by world.GitHub }

let private secretFor (reference: string) =
    if reference = signingReference then signingPem else fixtureSecretFor reference

let private storeStep (world: World) (op: StoreOp) : World * StoreResult =
    let now = world.GitHub.Now
    let live key = world.Store.TryFind key |> Option.filter (fun (_, expires) -> now < expires)

    if world.StoreDown then
        world, StoreFailed
    else
        match op with
        | StoreGet key -> world, (live key |> Option.map (fst >> Found) |> Option.defaultValue Missing)
        | StorePut(key, value, expires) -> { world with Store = world.Store.Add(key, (value, expires)) }, Stored
        | StoreCreate(key, value, expires) ->
            if (live key).IsSome then world, Conflict else { world with Store = world.Store.Add(key, (value, expires)) }, Stored
        | StoreReplace(key, expected, value, expires) ->
            match live key with
            | Some(held, _) when held = expected -> { world with Store = world.Store.Add(key, (value, expires)) }, Stored
            | Some _ -> world, Conflict
            | None -> world, Missing
        | StoreTake key -> { world with Store = world.Store.Remove key }, (live key |> Option.map (fst >> Found) |> Option.defaultValue Missing)
        | StoreDelete key -> { world with Store = world.Store.Remove key }, Stored

/// Runs an effect against the world.
let rec run (world: World) (effect: Effect<'a>) : World * 'a =
    match effect with
    | Done value -> world, value
    | Send(request, next)
    | SendWithin(request, _, next) ->
        let github, outcome = SimulatedHost.send world.GitHub request
        run { world with GitHub = github } (next outcome)
    | ReadSecret(SecretReference reference, next) -> run world (next (Ok(Secret.create (secretFor reference))))
    | Now next -> run world (next world.GitHub.Now)
    | Entropy(count, next) -> run world (next (RandomNumberGenerator.GetBytes count))
    | Store(op, next) ->
        let world, result = storeStep world op
        run world (next result)

/// Runs an effect up to the first store operation `pause` picks out and
/// returns what is left of it, that operation first: the point at which
/// another request can be served before this one goes on.
let rec runUntil (pause: World -> StoreOp -> bool) (world: World) (effect: Effect<'a>) : World * Effect<'a> =
    match effect with
    | Done _ -> world, effect
    | Store(op, _) when pause world op -> world, effect
    | Send(request, next)
    | SendWithin(request, _, next) ->
        let github, outcome = SimulatedHost.send world.GitHub request
        runUntil pause { world with GitHub = github } (next outcome)
    | ReadSecret(SecretReference reference, next) -> runUntil pause world (next (Ok(Secret.create (secretFor reference))))
    | Now next -> runUntil pause world (next world.GitHub.Now)
    | Entropy(count, next) -> runUntil pause world (next (RandomNumberGenerator.GetBytes count))
    | Store(op, next) ->
        let world, result = storeStep world op
        runUntil pause world (next result)

/// Runs an effect while every store operation `fails` picks out fails and
/// the rest of the store works.
let rec private runFailing (fails: StoreOp -> bool) (world: World) (effect: Effect<'a>) : World * 'a =
    match runUntil (fun _ op -> fails op) world effect with
    | world, Store(_, next) -> runFailing fails world (next StoreFailed)
    | world, rest -> run world rest

/// A browser: the cookies it holds for the authority.
type Browser = Map<string, string>

let noCookies: Browser = Map.empty

let private cookieHeader (browser: Browser) =
    if browser.IsEmpty then [] else [ "Cookie", browser |> Map.toList |> List.map (fun (name, value) -> name + "=" + value) |> String.concat "; " ]

let private absorb (browser: Browser) (response: Service.HostResponse) : Browser =
    response.Headers
    |> List.filter (fun (name, _) -> name = "Set-Cookie")
    |> List.fold
        (fun (jar: Browser) (_, value) ->
            let pair = value.Split(';').[0].Split('=', 2)
            if value.Contains "Max-Age=0" then jar.Remove pair[0] else jar.Add(pair[0], pair[1]))
        browser

/// Everything the authority ever answered or logged in a test, to search for leaks.
let mutable private transcript: string list = []
let resetTranscript () = transcript <- []
let disclosed () = String.Join("\n", transcript)

/// One request, while the store operations `fails` picks out fail.
let callFailing (fails: StoreOp -> bool) (world: World) (browser: Browser) (httpMethod: string) (path: string) (headers: (string * string) list) (body: string) =
    let request: Service.HostRequest = { Method = httpMethod; Path = path; Headers = headers @ cookieHeader browser; Body = body }
    let world, (response, audit) = runFailing fails world (Authority.handle configuration request)
    transcript <- sprintf "%A\n%s\n%A" response.Headers response.Body audit :: transcript
    { world with Audit = audit.Outcome :: world.Audit }, absorb browser response, response

let call = callFailing (fun _ -> false)

let get world browser path = call world browser "GET" path [] ""

/// A request the authority has begun to serve, stopped just before the
/// store operation `pause` picks out.
let suspended (pause: World -> StoreOp -> bool) (world: World) (httpMethod: string) (path: string) (headers: (string * string) list) (body: string) =
    runUntil pause world (Authority.handle configuration { Method = httpMethod; Path = path; Headers = headers; Body = body })

/// Whether a suspended request is waiting at a store operation.
let waiting (rest: Effect<'a>) =
    match rest with
    | Store _ -> true
    | _ -> false

/// Lets a suspended request finish.
let resume (world: World) (rest: Effect<Service.HostResponse * Service.AuditRecord>) =
    let world, (response, _) = run world rest
    world, response

let form (pairs: (string * string) list) =
    pairs |> List.map (fun (name, value) -> Uri.EscapeDataString name + "=" + Uri.EscapeDataString value) |> String.concat "&"

let postFailing fails world path (pairs: (string * string) list) =
    let world, _, response = callFailing fails world noCookies "POST" path [ "Content-Type", "application/x-www-form-urlencoded" ] (form pairs)
    world, response

let post world path (pairs: (string * string) list) = postFailing (fun _ -> false) world path pairs

let location (response: Service.HostResponse) = response.Headers |> List.tryFind (fun (name, _) -> name = "Location") |> Option.map snd |> Option.defaultValue ""

let queryOf (address: string) =
    match address.Split('?', 2) with
    | [| _; query |] -> Web.pairs query |> Option.defaultValue Map.empty
    | _ -> Map.empty

let field (name: string) (body: string) =
    JsonRead.object (JsonRead.string name) body |> Option.defaultValue ""

let verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"
let challenge = Pkce.challenge (Secret.create verifier)

let authorizePath (client: string) (redirect: string) (extra: (string * string) list) =
    "/oauth2/authorize?"
    + form (
        [ "response_type", "code"
          "client_id", client
          "redirect_uri", redirect
          "scope", "openid"
          "state", "app-state"
          "nonce", "app-nonce"
          "code_challenge", challenge
          "code_challenge_method", "S256" ]
        @ extra
    )

/// The person approves at GitHub: GitHub's redirect back to the callback.
let approveAtGitHub (user: User) (world: World) (upstream: string) =
    let query = queryOf upstream
    let github, code = authorize user query["redirect_uri"] query["code_challenge"] world.GitHub
    { world with GitHub = github }, "/oauth2/callback?" + form [ "code", code; "state", query["state"] ]

/// The authorization code an application receives for a browser, signing
/// in at GitHub when the browser has no session.
let obtainCode (user: User) (client: string) (redirect: string) (world: World) (browser: Browser) =
    let world, browser, response = get world browser (authorizePath client redirect [])
    let target = location response

    if target.StartsWith redirect then
        world, browser, (queryOf target).TryFind "code" |> Option.defaultValue ""
    else
        let world, callback = approveAtGitHub user world target
        let world, browser, response = get world browser callback
        world, browser, (queryOf (location response)).TryFind "code" |> Option.defaultValue ""

let redeem (client: string) (redirect: string) (code: string) (world: World) =
    post world "/oauth2/token" [ "grant_type", "authorization_code"; "client_id", client; "redirect_uri", redirect; "code", code; "code_verifier", verifier ]

/// What an application holds after sign-in.
type Tokens = { Access: string; Id: string; Refresh: string }

let tokensOf (response: Service.HostResponse) =
    { Access = field "access_token" response.Body; Id = field "id_token" response.Body; Refresh = field "refresh_token" response.Body }

/// Signs a person in to an application and returns its tokens.
let signIn (user: User) (client: string) (redirect: string) (world: World) (browser: Browser) =
    let world, browser, code = obtainCode user client redirect world browser
    let world, response = redeem client redirect code world
    world, browser, tokensOf response

let refresh (client: string) (token: string) (world: World) =
    post world "/oauth2/token" [ "grant_type", "refresh_token"; "client_id", client; "refresh_token", token ]

/// A gateway call with an application's access token.
let gateway (world: World) (httpMethod: string) (path: string) (access: string) (headers: (string * string) list) (body: string) =
    let world, _, response = call world noCookies httpMethod ("/arca" + path) ([ "Authorization", "Bearer " + access ] @ headers) body
    world, response

let githubRequests (world: World) = world.GitHub.Requests.Length

/// The claims of a token, unverified, as text.
let payload (token: string) =
    let part = token.Split('.').[1].Replace('-', '+').Replace('_', '/')
    Text.Encoding.UTF8.GetString(Convert.FromBase64String(part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=')))
