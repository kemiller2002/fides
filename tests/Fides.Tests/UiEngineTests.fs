/// The Fides screens' Limen engine (WI-0031), driven message by message as
/// the Limen kernel would, against the exchange core and simulated GitHub
/// (FID-UX-002, FID-UX-005, FID-UX-006, FID-UX-007, FID-UX-009, FID-UX-013,
/// FID-UX-015).
module Fides.Tests.UiEngineTests

open System
open Fides
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.UI
open Limen.Contract
open Limen.Contract.Core
open Xunit

let private offer (capabilities: CapabilityOffer list) : HostHandshake option =
    Some
        { Protocol = { Major = Contract.ProtocolVersion; Minor = Contract.ProtocolMinor }
          Contract = { Unit = Contract.Unit; Version = Contract.Version; Fingerprint = Contract.Fingerprint }
          Capabilities = capabilities }

let private packs = Engine.requirements.Required

let private inputsAt (now: DateTimeOffset) (seed: int) : Engine.Inputs =
    { Now = now; Entropy = Array.init 69 (fun i -> byte ((i * 31 + seed * 17) % 256)) }

let private at = inputsAt epoch 1

let private location (path: string) (query: string) : BrowserLocation =
    { Origin = "https://chrona.example"; Path = path; Query = query; Hash = "" }

let configurationJson =
    """{"application":"chrona-test","applicationName":"Chrona","clientId":"Iv23fixtureclientid",
        "redirectUri":"https://chrona.example/auth/callback","exchange":"https://auth.chrona.example",
        "authorizeUrl":"https://github.com/login/oauth/authorize","privacyUrl":"https://chrona.example/privacy",
        "supportUrl":"https://chrona.example/support","timeoutSeconds":10,"maxLifetimeSeconds":3600,"warnBeforeSeconds":300}"""

let private httpEffects (response: EngineToBrowserMessage) =
    response.Effects |> List.choose (function EffectRequest.Http h -> Some h | _ -> None)

let private navigations (response: EngineToBrowserMessage) =
    response.Effects
    |> List.choose (function
        | EffectRequest.Navigation(NavigationEffectRequest.Replace(_, url)) -> Some("replace " + url)
        | EffectRequest.Navigation(NavigationEffectRequest.Push(_, url)) -> Some("push " + url)
        | _ -> None)

let private capabilityEffects (unit: string) (response: EngineToBrowserMessage) =
    response.Effects
    |> List.choose (function
        | EffectRequest.Capability c when c.Capability = CapabilityId unit -> Some c
        | _ -> None)

let private text key (response: EngineToBrowserMessage) =
    match response.View.TryFind key with
    | Some(ViewValue.Text t) -> t
    | other -> failwith $"{key} is {other}"

let private flag key (response: EngineToBrowserMessage) =
    match response.View.TryFind key with
    | Some(ViewValue.Flag f) -> f
    | other -> failwith $"{key} is {other}"

let private succeed (id: CorrelationId) (status: int) (body: string) =
    BrowserToEngineMessage.EffectResult(EffectResult.HttpResult(id, EffectOutcome.Success(int64 status, RawJson body, None)))

/// Opens the page at a location with this tab's record, and serves the
/// configuration file.
let private openPage (tab: Engine.TabRecord) (path: string) (query: string) =
    let model, response = Engine.handle at (Engine.initial tab) (BrowserToEngineMessage.Initialize([], location path query, offer packs))
    let config = httpEffects response |> List.exactlyOne
    Engine.handle at model (succeed config.CorrelationId 200 configurationJson)

let private send (inputs: Engine.Inputs) (message: BrowserToEngineMessage) (model: Engine.Model) = Engine.handle inputs model message

let private event name = BrowserToEngineMessage.Event { Name = name; Key = None; Value = None; Checked = None; Values = None; Submitter = None }

let private queryOf (url: string) =
    Uri(url).Query.TrimStart('?').Split('&')
    |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1])
    |> Map.ofArray

/// The exchange core with simulated GitHub answering an Http effect.
let private exchange (world: World) (request: HttpEffectRequest) =
    let host: Service.HostRequest =
        { Method = "POST"
          Path = Uri(request.Url).AbsolutePath
          Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
          Body = request.Body |> Option.defaultValue "" }

    let world, (response: Service.HostResponse, _) = SimulatedHost.run true world (Service.handle ExchangeFixture.configuration host)
    world, response

/// A person who chose "Sign in with GitHub" from a deep link, approved at
/// simulated GitHub, and came back to the callback in the same tab.
let private signedIn () =
    let model, response = openPage Engine.TabRecord.empty "/account" ""
    Assert.Equal("sign-in", text "screen" response)
    let query = queryOf (text "authorizeUrl" response)
    let world, code = GitHubSimulator.authorize octocat query["redirect_uri"] query["code_challenge"] (initial epoch)
    // The tab record survives the navigation through the host's session storage.
    let tab = Engine.tab model |> Dispatch.encodeTab |> Dispatch.decodeTab
    let state = query["state"]
    let model, response = openPage tab "/auth/callback" $"?code={code}&state={Uri.EscapeDataString state}"
    world, code, state, model, response

[<Fact>]
[<Trait("Verifies", "FID-UX-009")>]
let ``the engine requires focus and schedule from the host and loads its configuration`` () =
    let _, rejected = Engine.handle at (Engine.initial Engine.TabRecord.empty) (BrowserToEngineMessage.Initialize([], location "/" "", offer []))

    match rejected.Handshake with
    | Some(EngineHandshake.Rejected(HandshakeRejection.CapabilityUnavailable _)) -> ()
    | other -> failwith $"expected a rejection, got {other}"

    let _, accepted = Engine.handle at (Engine.initial Engine.TabRecord.empty) (BrowserToEngineMessage.Initialize([], location "/" "", offer packs))
    Assert.Equal(Engine.configurationUrl, (httpEffects accepted |> List.exactlyOne).Url)
    Assert.False(flag "started" accepted)

[<Fact>]
[<Trait("Verifies", "FID-UX-004")>]
let ``the start page states its links and moves focus to its heading`` () =
    let _, response = openPage Engine.TabRecord.empty "/" ""
    Assert.Equal("landing", text "screen" response)
    Assert.True(flag "started" response)
    Assert.Equal("https://chrona.example/privacy", text "privacyUrl" response)
    Assert.Equal("https://chrona.example/support", text "supportUrl" response)
    let focus = capabilityEffects Focus.Contract.Unit response |> List.exactlyOne
    let (RawJson request) = focus.Request
    Assert.Contains("\"heading\"", request)
    let generation = text "generation" response
    Assert.Contains($"\"generation\":\"{generation}\"", request)

[<Fact>]
[<Trait("Verifies", "FID-UX-013")>]
let ``sign-in goes to the provider's real address by a top-level link`` () =
    let model, response = openPage Engine.TabRecord.empty "/sign-in" ""
    let url = text "authorizeUrl" response
    Assert.StartsWith("https://github.com/login/oauth/authorize?", url)
    Assert.Equal("github.com", text "providerHost" response)
    Assert.Equal("https://chrona.example/auth/callback", (queryOf url)["redirect_uri"])
    Assert.True((Engine.tab model).Pending.IsSome)
    // Choosing it shows the redirecting wait while the browser leaves (S3).
    let _, waiting = send at (event "sign-in") model
    Assert.Equal("redirecting", text "screen" waiting)
    Assert.Equal("Taking you to GitHub", text "announcement" waiting)

[<Fact>]
[<Trait("Verifies", "FID-UX-002")>]
let ``a deep link through sign-in keeps its target and never an outside one`` () =
    let model, response = openPage Engine.TabRecord.empty "/account" ""
    Assert.Equal(Some "/account", (Engine.tab model).ReturnTo)
    // The guarded address is replaced by the sign-in route carrying it.
    Assert.Equal<string list>([ "replace /sign-in?returnTo=%2Faccount" ], navigations response)
    let _, direct = openPage Engine.TabRecord.empty "/sign-in" "?returnTo=%2Faccount"
    Assert.Empty(navigations direct)

    for outside in [ "%2F%2Fevil.example"; "https%3A%2F%2Fevil.example%2Fx"; "%2Fsign-in"; "%5Cevil" ] do
        let model, response = openPage Engine.TabRecord.empty "/sign-in" ("?returnTo=" + outside)
        Assert.Equal("sign-in", text "screen" response)
        Assert.Equal(None, (Engine.tab model).ReturnTo)

    Assert.Equal("/", Routes.resume true (Some "//evil.example"))
    Assert.Equal("/account", Routes.resume true (Some "/account"))

[<Fact>]
[<Trait("Verifies", "FID-UX-002")>]
let ``the route table declares the callback and refuses a credential-named parameter`` () =
    for name in [ "code"; "state"; "access_token"; "session" ] do
        Assert.True(Result.isError (Routes.withCredentialParameter name), name)

    Assert.True(Result.isOk (Routes.withCredentialParameter "tab"))
    let inventory = Routes.inventory ()
    Assert.Contains("/auth/callback", inventory)
    Assert.Equal(inventory, RepositoryFiles.read "ui/routes.json")

[<Fact>]
[<Trait("Verifies", "FID-UX-005")>]
let ``a callback with an invalid state is refused before any application content`` () =
    let _, response = openPage Engine.TabRecord.empty "/auth/callback" "?code=abc&state=forged"
    Assert.Equal("sign-in-failed", text "screen" response)
    Assert.Equal("authentication", text "problemClass" response)
    Assert.False(flag "onAccount" response)
    Assert.Empty(httpEffects response)
    Assert.Contains("replace /auth/callback", navigations response)
    Assert.True(flag "canSignInAgain" response)
    Assert.Matches("^FID-", text "reference" response)

[<Fact>]
[<Trait("Verifies", "FID-UX-005")>]
let ``a valid callback shows progress, exchanges the code and resumes the deep link`` () =
    let world, code, state, model, response = signedIn ()
    Assert.Equal("callback", text "screen" response)
    Assert.False(flag "onAccount" response)
    Assert.Contains("replace /auth/callback", navigations response)
    let token = httpEffects response |> List.exactlyOne
    Assert.Equal("https://auth.chrona.example/v1/token", token.Url)
    Assert.Contains(code, token.Body |> Option.defaultValue "")
    Assert.Empty((Engine.tab model).Pending |> Option.toList)

    let _, answer = exchange world token
    let model, response = send at (succeed token.CorrelationId answer.Status answer.Body) model
    Assert.Equal("account", text "screen" response)
    Assert.Equal("octocat", text "login" response)
    Assert.Contains("replace /account", navigations response)
    Assert.True(Engine.isSignedIn model)

    // The same callback again, in a tab that no longer holds the pending sign-in.
    let _, replay = openPage (Engine.tab model) "/auth/callback" $"?code={code}&state={Uri.EscapeDataString state}"
    Assert.Equal("sign-in-failed", text "screen" replay)

[<Fact>]
[<Trait("Verifies", "FID-UX-010")>]
let ``an exchange denial shows not-permitted with no sign-in-again`` () =
    let _, _, _, model, response = signedIn ()
    let token = httpEffects response |> List.exactlyOne
    let _, denied = send at (succeed token.CorrelationId 403 (Protocol.encodeRefusal Protocol.RepositoryAccessDenied)) model
    Assert.Equal("not-permitted", text "screen" denied)
    Assert.Equal("authorization", text "problemClass" denied)
    Assert.False(flag "canSignInAgain" denied)
    Assert.False(flag "canTryAgain" denied)
    Assert.True(flag "canReturnToStart" denied)

[<Fact>]
[<Trait("Verifies", "FID-UX-006")>]
let ``a wait beyond the timeout, a lost connection and a malformed answer show the outage screen`` () =
    let _, _, _, model, response = signedIn ()
    let token = httpEffects response |> List.exactlyOne
    Assert.Equal(10000L, token.TimeoutMs)

    let outcomes =
        [ EffectOutcome.OutcomeUnknown OutcomeUnknownReason.TimeoutAfterDispatch
          EffectOutcome.OutcomeUnknown OutcomeUnknownReason.ConnectionLost
          EffectOutcome.Failure(HttpFailureReason.Network, None)
          EffectOutcome.Success(200L, RawJson "{}", None)
          EffectOutcome.Success(503L, RawJson(Protocol.encodeRefusal Protocol.ProviderUnavailable), None) ]

    for outcome in outcomes do
        let _, shown = send at (BrowserToEngineMessage.EffectResult(EffectResult.HttpResult(token.CorrelationId, outcome))) model
        Assert.Equal("service-unavailable", text "screen" shown)
        Assert.Equal("outage", text "problemClass" shown)
        Assert.True(flag "canTryAgain" shown)

[<Fact>]
[<Trait("Verifies", "FID-UX-015")>]
let ``the session-lifetime warning is decided from the clock alone`` () =
    let lifetime = Engine.lifetime (TimeSpan.FromHours 1.) (TimeSpan.FromMinutes 5.) epoch
    Assert.Equal(Engine.Lifetime.Fresh(TimeSpan.FromMinutes 55.), lifetime epoch)
    Assert.Equal(Engine.Lifetime.Warning(TimeSpan.FromMinutes 5.), lifetime (epoch.AddMinutes 55.))
    Assert.Equal(Engine.Lifetime.Ended, lifetime (epoch.AddHours 1.))

[<Fact>]
[<Trait("Verifies", "FID-UX-015")>]
let ``the warning appears before the session ends and re-authentication keeps the route`` () =
    let world, _, _, model, response = signedIn ()
    let token = httpEffects response |> List.exactlyOne
    let _, answer = exchange world token
    let model, response = send at (succeed token.CorrelationId answer.Status answer.Body) model
    let timer = capabilityEffects Schedule.Contract.Unit response |> List.exactlyOne
    let (RawJson delay) = timer.Request
    Assert.Contains("3300000", delay)
    Assert.False(flag "warning" response)

    let fired id =
        BrowserToEngineMessage.EffectResult(
            EffectResult.CapabilityResult(id, CapabilityId Schedule.Contract.Unit, 1L, CapabilityOutcome.Completed(RawJson """{"kind":"Fired","elapsedMs":1}"""))
        )

    let before = text "generation" response
    let model, warned = send (inputsAt (epoch.AddMinutes 55.) 2) (fired timer.CorrelationId) model
    Assert.True(flag "warning" warned)
    Assert.Equal("account", text "screen" warned)
    Assert.Contains("5 minutes", text "warningText" warned)
    // Non-modal: the screen and its focus stay where they were.
    Assert.Equal(before, text "generation" warned)
    Assert.Empty(capabilityEffects Focus.Contract.Unit warned)

    let reauthenticated, again = send at (event "reauthenticate") model
    Assert.Equal("sign-in", text "screen" again)
    Assert.Contains("push /sign-in?returnTo=%2Faccount", navigations again)
    Assert.Equal(Some "/account", (Engine.tab reauthenticated).ReturnTo)

    // Re-authenticating as someone else carries only the route: the record
    // that crosses the navigation holds no identity, so the previous
    // person's session and anything shown for it do not come back.
    let carried = Engine.tab reauthenticated |> Dispatch.encodeTab
    Assert.DoesNotContain("octocat", carried)
    Assert.DoesNotContain("583231", carried)
    let query = queryOf (text "authorizeUrl" again)
    let other, code = GitHubSimulator.authorize hubot query["redirect_uri"] query["code_challenge"] world
    let state = Uri.EscapeDataString query["state"]
    let returned, callback = openPage (Dispatch.decodeTab carried) "/auth/callback" $"?code={code}&state={state}"
    let token = httpEffects callback |> List.exactlyOne
    let _, answer = exchange other token
    let _, resumed = send at (succeed token.CorrelationId answer.Status answer.Body) returned
    Assert.Equal("account", text "screen" resumed)
    Assert.Equal("hubot", text "login" resumed)
    Assert.Contains("replace /account", navigations resumed)

    let finalTimer = capabilityEffects Schedule.Contract.Unit warned |> List.exactlyOne
    let _, ended = send (inputsAt (epoch.AddHours 1.) 3) (fired finalTimer.CorrelationId) model
    Assert.Equal("session-expired", text "screen" ended)
    Assert.True(flag "canSignInAgain" ended)

[<Fact>]
[<Trait("Verifies", "FID-UX-007")>]
let ``sign-out waits with an indicator and says when GitHub did not confirm it`` () =
    let world, _, _, model, response = signedIn ()
    let token = httpEffects response |> List.exactlyOne
    let _, answer = exchange world token
    let model, _ = send at (succeed token.CorrelationId answer.Status answer.Body) model
    let model, signingOut = send at (event "sign-out") model
    Assert.Equal("signing-out", text "screen" signingOut)
    Assert.False(Engine.isSignedIn model)
    let revoke = httpEffects signingOut |> List.exactlyOne
    Assert.Equal("https://auth.chrona.example/v1/revoke", revoke.Url)

    let _, confirmed = send at (succeed revoke.CorrelationId 204 "") model
    Assert.Equal("signed-out", text "screen" confirmed)
    Assert.False(flag "revocationFailed" confirmed)

    let _, unconfirmed = send at (succeed revoke.CorrelationId 503 (Protocol.encodeRefusal Protocol.ProviderUnavailable)) model
    Assert.True(flag "revocationFailed" unconfirmed)
    Assert.Matches("^FID-", text "reference" unconfirmed)

[<Fact>]
[<Trait("Verifies", "FID-UX-009")>]
let ``unknown events and stale answers change nothing, and every view has the same keys`` () =
    let model, landing = openPage Engine.TabRecord.empty "/" ""
    let _, ignored = send at (event "delete-everything") model
    Assert.Equal<ViewState>(landing.View, ignored.View)
    Assert.Empty(ignored.Effects)

    let _, stale = send at (succeed (CorrelationId "c999") 200 "{}") model
    Assert.Equal<ViewState>(landing.View, stale.View)

    let _, failed = openPage Engine.TabRecord.empty "/auth/callback" "?state=x"
    let _, signIn = openPage Engine.TabRecord.empty "/sign-in" ""
    let keys (response: EngineToBrowserMessage) = response.View |> Map.keys |> List.ofSeq
    Assert.Equal<string list>(keys landing, keys failed)
    Assert.Equal<string list>(keys landing, keys signIn)

let private initialize (tab: Engine.TabRecord) (path: string) (query: string) =
    Engine.handle at (Engine.initial tab) (BrowserToEngineMessage.Initialize([], location path query, offer packs))

let private configFailure (id: CorrelationId) =
    succeed id 503 "Service Unavailable"

[<Fact>]
[<Trait("Verifies", "FID-UX-005")>]
let ``the callback's code and state leave the address in the first response, before the configuration loads`` () =
    let model, first = initialize Engine.TabRecord.empty "/auth/callback" "?code=abc&state=xyz"
    Assert.Equal<string list>([ "replace /auth/callback" ], navigations first)
    Assert.False(flag "started" first)
    // The query is kept in the model, so the callback still completes or refuses.
    let config = httpEffects first |> List.exactlyOne
    let _, shown = send at (succeed config.CorrelationId 200 configurationJson) model
    Assert.Equal("sign-in-failed", text "screen" shown)

    // A page without a callback query is not rewritten.
    let _, plain = initialize Engine.TabRecord.empty "/account" ""
    Assert.Empty(navigations plain)

[<Fact>]
[<Trait("Verifies", "FID-UX-005")>]
let ``a callback whose configuration fails still drops code and state, and try-again completes it`` () =
    // The tab holds a real pending sign-in from simulated GitHub.
    let model, response = openPage Engine.TabRecord.empty "/account" ""
    let query = queryOf (text "authorizeUrl" response)
    let world, code = GitHubSimulator.authorize octocat query["redirect_uri"] query["code_challenge"] (initial epoch)
    let tab = Engine.tab model |> Dispatch.encodeTab |> Dispatch.decodeTab
    let state = Uri.EscapeDataString query["state"]

    let model, first = initialize tab "/auth/callback" $"?code={code}&state={state}"
    Assert.Equal<string list>([ "replace /auth/callback" ], navigations first)
    let config = httpEffects first |> List.exactlyOne
    let model, failed = send at (configFailure config.CorrelationId) model
    Assert.Equal("service-unavailable", text "screen" failed)
    Assert.True(flag "canTryAgain" failed)

    // Try again fetches the configuration again instead of navigating.
    let model, retrying = send at (event "try-again") model
    Assert.Empty(navigations retrying)
    let again = httpEffects retrying |> List.exactlyOne
    Assert.Equal(Engine.configurationUrl, again.Url)
    Assert.Equal("starting", text "screen" retrying)

    let model, resumed = send at (succeed again.CorrelationId 200 configurationJson) model
    Assert.Equal("callback", text "screen" resumed)
    let token = httpEffects resumed |> List.exactlyOne
    let _, answer = exchange world token
    let _, signedIn = send at (succeed token.CorrelationId answer.Status answer.Body) model
    Assert.Equal("account", text "screen" signedIn)
    Assert.Contains("replace /account", navigations signedIn)

[<Fact>]
[<Trait("Verifies", "FID-UX-006")>]
let ``an undecodable configuration recovers on try-again`` () =
    let model, first = initialize Engine.TabRecord.empty "/sign-in" ""
    let config = httpEffects first |> List.exactlyOne
    let model, failed = send at (succeed config.CorrelationId 200 "{}") model
    Assert.Equal("service-unavailable", text "screen" failed)
    let model, retrying = send at (event "try-again") model
    let again = httpEffects retrying |> List.exactlyOne
    let _, shown = send at (succeed again.CorrelationId 200 configurationJson) model
    Assert.Equal("sign-in", text "screen" shown)

[<Fact>]
[<Trait("Verifies", "FID-UX-015")>]
let ``signing in again after the session expires returns to the route`` () =
    let world, _, _, model, response = signedIn ()
    let token = httpEffects response |> List.exactlyOne
    let _, answer = exchange world token
    let model, account = send at (succeed token.CorrelationId answer.Status answer.Body) model
    let timer = capabilityEffects Schedule.Contract.Unit account |> List.exactlyOne
    let fired = BrowserToEngineMessage.EffectResult(EffectResult.CapabilityResult(timer.CorrelationId, CapabilityId Schedule.Contract.Unit, 1L, CapabilityOutcome.Completed(RawJson """{"kind":"Fired","elapsedMs":1}""")))
    let model, ended = send (inputsAt (epoch.AddHours 1.) 2) fired model
    Assert.Equal("session-expired", text "screen" ended)
    let _, again = send at (event "sign-in-again") model
    Assert.Contains("push /sign-in?returnTo=%2Faccount", navigations again)

[<Fact>]
[<Trait("Verifies", "FID-UX-002")>]
let ``a callback failure keeps the deep link for signing in or trying again`` () =
    // Refused at the provider: S6, and signing in again keeps /account.
    let model, response = openPage Engine.TabRecord.empty "/account" ""
    let query = queryOf (text "authorizeUrl" response)
    let tab = Engine.tab model |> Dispatch.encodeTab |> Dispatch.decodeTab
    let state = Uri.EscapeDataString query["state"]
    let model, cancelled = openPage tab "/auth/callback" $"?error=access_denied&state={state}"
    Assert.Equal("sign-in-cancelled", text "screen" cancelled)
    let _, again = send at (event "sign-in-again") model
    Assert.Contains("push /sign-in?returnTo=%2Faccount", navigations again)

    // The exchange is down: S8, and trying again keeps /account.
    let _, _, _, model, response = signedIn ()
    let token = httpEffects response |> List.exactlyOne
    let model, down = send at (succeed token.CorrelationId 503 (Protocol.encodeRefusal Protocol.ProviderUnavailable)) model
    Assert.Equal("service-unavailable", text "screen" down)
    let _, retry = send at (event "try-again") model
    Assert.Contains("push /sign-in?returnTo=%2Faccount", navigations retry)

[<Fact>]
[<Trait("Verifies", "FID-UX-010")>]
let ``the engine accepts only the recovery the screen offers`` () =
    let _, _, _, model, response = signedIn ()
    let token = httpEffects response |> List.exactlyOne
    let model, denied = send at (succeed token.CorrelationId 403 (Protocol.encodeRefusal Protocol.RepositoryAccessDenied)) model
    Assert.True(flag "canReturnToStart" denied)

    // Not offered on a denial: nothing happens.
    for name in [ "sign-in-again"; "try-again"; "sign-out" ] do
        let _, ignored = send at (event name) model
        Assert.Empty(ignored.Effects)
        Assert.Equal<ViewState>(denied.View, ignored.View)

    let model, cancelled = openPage Engine.TabRecord.empty "/auth/callback" "?error=access_denied&state=x"
    Assert.True(flag "canSignInAgain" cancelled)

    for name in [ "try-again"; "sign-out"; "return-to-start" ] do
        let _, ignored = send at (event name) model
        Assert.Empty(ignored.Effects)

/// Writes the exchange's own answers for the real-browser check of the
/// screens (tests/browser/ui-check.mjs): a `/v1/token` grant from the
/// exchange core and simulated GitHub, and a denial. The file goes to
/// `dist/ui-fixture.json`, which is not committed.
[<Fact>]
[<Trait("Verifies", "FID-UX-005")>]
let ``the browser check is served the exchange's own sign-in answer`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)

    let body =
        Protocol.encodeTokenRequest
            { Application = "chrona-test"
              Code = context.Code
              CodeVerifier = verifier
              RedirectUri = chrona.RedirectUris.Head }

    let host: Service.HostRequest =
        { Method = "POST"
          Path = Protocol.TokenPath
          Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
          Body = body }

    let _, (answer: Service.HostResponse, _) = SimulatedHost.run true world (Service.handle ExchangeFixture.configuration host)
    Assert.Equal(200, answer.Status)

    let fixture =
        JsonWrite.render (
            JsonWrite.Object
                [ "grant", JsonWrite.String answer.Body
                  "denied", JsonWrite.String(Protocol.encodeRefusal Protocol.RepositoryAccessDenied)
                  "outage", JsonWrite.String(Protocol.encodeRefusal Protocol.ProviderUnavailable) ]
        )

    let directory = IO.Path.Combine(RepositoryFiles.root (), "dist")
    IO.Directory.CreateDirectory directory |> ignore
    IO.File.WriteAllText(IO.Path.Combine(directory, "ui-fixture.json"), fixture)

[<Fact>]
[<Trait("Verifies", "FID-UX-003")>]
let ``the screens take every colour from a brand manifest and add none of their own`` () =
    let css = RepositoryFiles.read "ui/fides.css"
    let page = RepositoryFiles.read "ui/index.html"
    // Layout only: a colour literal here would bypass the manifest.
    Assert.DoesNotMatch(@"#[0-9A-Fa-f]{3,8}\b|\b(rgb|rgba|hsl|hsla|oklch|color-mix)\(", css)
    Assert.Contains("""data-forma-brand="fides" """.TrimEnd(), page)
    Assert.DoesNotMatch(@"\sstyle=", page)
    // The manifest is Fides's own, with both themes; Forma ships no brand.
    let manifest = RepositoryFiles.read "ui/fides.brand.json"
    Assert.Contains("\"id\": \"fides\"", manifest)
    Assert.Contains("\"light\"", manifest)
    Assert.Contains("\"dark\"", manifest)
    Assert.DoesNotContain("echelon", manifest.ToLowerInvariant())

[<Fact>]
[<Trait("Verifies", "FID-UX-014")>]
let ``the page needs no inline script or style, so the strict policy can apply`` () =
    let page = RepositoryFiles.read "ui/index.html"
    for m in Text.RegularExpressions.Regex.Matches(page, @"<script\b[^>]*>") do
        Assert.Contains("src=", m.Value)
    Assert.DoesNotContain("<style", page)
    Assert.DoesNotMatch(@"\son[a-z]+=", page)
    Assert.DoesNotContain("javascript:", page)
