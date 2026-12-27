/// Client correctness (WI-0024): one clock for expiry, exact expiry
/// boundaries, a 401 that refreshes before it revokes, outages that keep the
/// session without handing out a bad token, session restore, and callbacks
/// bound to the tab and application that started them.
module Fides.Tests.ClientCorrectnessTests

open System
open Xunit
open Fides
open Fides.Client
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser

let private sessionKey = "fides.chrona-test.session"

let private refreshCalls (browser: Browser) =
    browser.Posted |> Seq.filter (fun (p, _) -> p = Protocol.RefreshPath) |> Seq.length

let private tokenText (result: Result<AccessToken, TokenUnavailable>) =
    match result with
    | Ok token -> Secret.reveal token
    | Error reason -> TokenUnavailable.code reason

let private pendingState (browser: Browser) (application: string) =
    (Codec.decodePending browser.Tab[$"fides.{application}.pending"] |> Option.get).State

/// Signs in through a callback; the exchange answers with `body`, and the
/// browser's clock reads `browserNow` throughout.
let private signedInWith (browserNow: DateTimeOffset) (retention: Retention) (body: string) =
    let browser = Browser(browserNow, fun _ _ -> respond 200 body)
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn retention) |> ignore
    let outcome = run (client.CompleteCallback [ "code", "c"; "state", pendingState browser "chrona-test" ])
    Assert.Equal("signed_in", CallbackOutcome.code outcome)
    browser, client

let private session (accessExpiry: DateTimeOffset) (refreshExpiry: DateTimeOffset) : Session =
    { Grant =
        { AccessToken = Secret.create "ghu_fake_s"
          AccessTokenExpiresAt = accessExpiry
          RefreshToken = Secret.create "ghr_fake_s"
          RefreshTokenExpiresAt = refreshExpiry }
      Identity = { Provider = ProviderId "github"; Subject = "583231"; Login = "octocat"; Name = None; AuthenticatedAt = None }
      Retention = SessionScoped; Tenancy = None }

let private decision =
    function
    | Tokens.Use _ -> "use"
    | Tokens.Refresh _ -> "refresh"
    | Tokens.Unavailable reason -> TokenUnavailable.code reason

// ---------------------------------------------------------------------------
// FID-REL-006: one clock.

[<Fact>]
[<Trait("Verifies", "FID-REL-006")>]
let ``the exchange's token response carries each token's lifetime measured on its own clock`` () =
    let body = grantBodyAt epoch 480. 260000. "x"
    Assert.Equal(Some 28800L, JsonRead.object (JsonRead.int64 "accessTokenExpiresIn") body)
    Assert.Equal(Some 15600000L, JsonRead.object (JsonRead.int64 "refreshTokenExpiresIn") body)
    // A lifetime is rounded down and never negative.
    Assert.Equal(0L, Protocol.lifetimeSeconds epoch (epoch.AddSeconds -5.))
    Assert.Equal(1L, Protocol.lifetimeSeconds epoch (epoch.AddSeconds 1.9))

[<Fact>]
[<Trait("Verifies", "FID-REL-006")>]
let ``a token response is placed on the reader's clock, and one without lifetimes is read as before`` () =
    let receivedAt = epoch.AddMinutes -10.
    let grant, _ = Protocol.decodeGrantReceivedAt receivedAt (grantBodyAt epoch 480. 260000. "x") |> Option.get
    Assert.Equal(receivedAt.AddMinutes 480., grant.AccessTokenExpiresAt)
    Assert.Equal(receivedAt.AddMinutes 260000., grant.RefreshTokenExpiresAt)
    let legacy, _ = Protocol.decodeGrantReceivedAt receivedAt (grantBody epoch 480. 260000. "x") |> Option.get
    Assert.Equal(epoch.AddMinutes 480., legacy.AccessTokenExpiresAt)

[<Fact>]
[<Trait("Verifies", "FID-REL-006")>]
let ``browser ten minutes fast: the token is refreshed at the right lifetime, not ten minutes early`` () =
    let fast = epoch.AddMinutes 10.
    let browser, client = signedInWith fast MemoryOnly (grantBodyAt epoch 480. 260000. "a")
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt (browser.Now.AddMinutes -10.) 480. 260000. "b")
    // One minute before the refresh margin on the browser's clock: used as is.
    browser.Now <- fast.AddMinutes 474.
    Assert.Equal("ghu_fake_a", tokenText (run (client.TokenProvider())))
    Assert.Equal(0, refreshCalls browser)
    // At the margin: refreshed.
    browser.Now <- fast.AddMinutes 475.
    Assert.Equal("ghu_fake_b", tokenText (run (client.TokenProvider())))
    Assert.Equal(1, refreshCalls browser)

[<Fact>]
[<Trait("Verifies", "FID-REL-006")>]
let ``browser ten minutes slow: an expired token is never handed to Arca`` () =
    let slow = epoch.AddMinutes -10.
    let browser, client = signedInWith slow MemoryOnly (grantBodyAt epoch 480. 260000. "a")
    // The token is truly expired at epoch + 480; the browser reads 10 minutes less.
    for trueMinutes in [ 476.; 480.; 484.; 490. ] do
        browser.Now <- slow.AddMinutes trueMinutes
        browser.Exchange <- fun _ _ -> async { return Failed Unreachable }
        Assert.Equal("provider_unavailable", tokenText (run (client.TokenProvider())))

    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt (browser.Now.AddMinutes 10.) 480. 260000. "b")
    Assert.Equal("ghu_fake_b", tokenText (run (client.TokenProvider())))

[<Fact>]
[<Trait("Verifies", "FID-REL-006")>]
let ``a refreshed token's deadline is the lifetime from the request on the browser's clock`` () =
    let slow = epoch.AddMinutes -10.
    let browser, client = signedInWith slow SessionScoped (grantBodyAt epoch 480. 260000. "a")
    browser.Now <- slow.AddMinutes 476.
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt (browser.Now.AddMinutes 10.) 480. 260000. "b")
    Assert.Equal("ghu_fake_b", tokenText (run (client.TokenProvider())))
    let stored = Codec.decodeSession browser.Tab[sessionKey] |> Option.get
    Assert.Equal(browser.Now.AddMinutes 480., stored.Grant.AccessTokenExpiresAt)

// ---------------------------------------------------------------------------
// FID-REL-007: exact boundaries that fail closed.

[<Fact>]
[<Trait("Verifies", "FID-REL-007")>]
let ``expiry boundaries are exact: margin, expiry instant and refresh-token expiry instant`` () =
    let expiry = epoch.AddHours 8.
    let refreshExpiry = epoch.AddDays 180.
    let s = Some(session expiry refreshExpiry)
    let at (now: DateTimeOffset) = decision (Tokens.decide now (SignedIn s.Value.Identity) s)
    let margin = expiry - Tokens.refreshMargin
    Assert.Equal("use", at (margin.AddTicks -1L))
    Assert.Equal("refresh", at margin)
    Assert.Equal("refresh", at (expiry.AddTicks -1L))
    Assert.Equal("refresh", at expiry)
    Assert.Equal("refresh", at (refreshExpiry.AddTicks -1L))
    Assert.Equal("expired", at refreshExpiry)
    Assert.Equal("expired", at (refreshExpiry.AddTicks 1L))

[<Fact>]
[<Trait("Verifies", "FID-REL-007")>]
let ``at the refresh token's expiry instant the session is expired and no refresh is called`` () =
    let browser, client = signedInWith epoch SessionScoped (grantBodyAt epoch 480. 600. "a")
    browser.Exchange <- noExchange
    browser.Now <- epoch.AddMinutes 600.
    Assert.Equal("expired", tokenText (run (client.TokenProvider())))
    Assert.Equal("expired", SessionState.code (client.State()))
    Assert.Equal(0, refreshCalls browser)
    Assert.False(browser.Tab.ContainsKey sessionKey)

[<Fact>]
[<Trait("Verifies", "FID-REL-007")>]
[<Trait("Verifies", "FID-SES-005")>]
let ``a 401 at the refresh token's expiry instant is expired, with no refresh call`` () =
    let refreshExpiry = epoch.AddHours 1.
    Assert.Equal("expired", decision (Tokens.afterUnauthorized refreshExpiry (Some(session (epoch.AddHours 8.) refreshExpiry))))
    Assert.Equal("refresh", decision (Tokens.afterUnauthorized (refreshExpiry.AddTicks -1L) (Some(session (epoch.AddHours 8.) refreshExpiry))))
    Assert.Equal("none", decision (Tokens.afterUnauthorized epoch None))

// ---------------------------------------------------------------------------
// FID-SES-005: a 401 refreshes before it revokes.

[<Fact>]
[<Trait("Verifies", "FID-SES-005")>]
let ``a 401 with a valid refresh grant yields a new token and the session stays signed in`` () =
    let browser, client = signedInWith epoch SessionScoped (grantBodyAt epoch 480. 260000. "a")
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt epoch 480. 260000. "b")
    run (client.ReportUnauthorized())
    Assert.Equal(1, refreshCalls browser)
    Assert.Equal("signed_in", SessionState.code (client.State()))
    Assert.Equal("ghu_fake_b", tokenText (run (client.TokenProvider())))
    Assert.Equal(1, refreshCalls browser)
    Assert.DoesNotContain("fides:chrona-test:revoked", browser.Broadcasts)

[<Fact>]
[<Trait("Verifies", "FID-SES-005")>]
let ``a 401 whose refresh is refused revokes: stores cleared and other tabs told`` () =
    let browser, client = signedInWith epoch SessionScoped (grantBodyAt epoch 480. 260000. "a")
    browser.Exchange <- fun _ _ -> respond 401 (Protocol.encodeRefusal Protocol.RefreshRejected)
    run (client.ReportUnauthorized())
    Assert.Equal(1, refreshCalls browser)
    Assert.Equal("revoked", SessionState.code (client.State()))
    Assert.Empty browser.Tab
    Assert.Empty browser.Device
    Assert.Equal("fides:chrona-test:revoked", Seq.last browser.Broadcasts)
    Assert.Equal("revoked", tokenText (run (client.TokenProvider())))

[<Fact>]
[<Trait("Verifies", "FID-SES-005")>]
let ``a 401 while a refresh is already running shares it instead of making a second one`` () =
    let browser, client = signedInWith epoch MemoryOnly (grantBodyAt epoch 480. 260000. "a")
    browser.Now <- epoch.AddMinutes 479.
    let gate = Threading.Tasks.TaskCompletionSource<HttpOutcome>()
    let inFlight = Threading.Tasks.TaskCompletionSource()
    browser.Exchange <- fun _ _ ->
        inFlight.TrySetResult() |> ignore
        Async.AwaitTask gate.Task
    let request = Async.StartAsTask(client.TokenProvider())
    // The token request's refresh is in flight before the 401 arrives. The
    // exchange says so itself: reading the calls recorded so far would race
    // with the thread recording them.
    Assert.True(inFlight.Task.Wait(TimeSpan.FromSeconds 30.), "the token request refreshes")

    // Started inline, so the report has marked the session and joined the
    // running refresh before the gate opens; a thread-pool start could run it
    // only after the refresh finished, which tests a different interleaving.
    let report = Async.StartImmediateAsTask(client.ReportUnauthorized())
    Assert.False(report.IsCompleted, "the 401 waits for the running refresh")
    gate.SetResult(Responded { Status = 200; Body = grantBodyAt browser.Now 480. 260000. "b" })
    report.Wait()
    Assert.Equal("ghu_fake_b", tokenText request.Result)
    Assert.Equal(1, refreshCalls browser)

// ---------------------------------------------------------------------------
// FID-REL-010: no access without a valid token, during or after an outage.

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
[<Trait("Verifies", "FID-SES-005")>]
let ``a 401 during an outage keeps the session but never hands out the rejected token, and recovery refreshes`` () =
    let browser, client = signedInWith epoch SessionScoped (grantBodyAt epoch 480. 260000. "a")
    browser.Exchange <- fun _ _ -> respond 503 (Protocol.encodeRefusal Protocol.ProviderUnavailable)
    run (client.ReportUnauthorized())
    Assert.Equal("provider_unavailable", SessionState.code (client.State()))
    Assert.True(browser.Tab.ContainsKey sessionKey, "the session is kept through the outage")

    for _ in 1..3 do
        Assert.Equal("provider_unavailable", tokenText (run (client.TokenProvider())))

    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt epoch 480. 260000. "b")
    Assert.Equal("ghu_fake_b", tokenText (run (client.TokenProvider())))
    Assert.Equal("signed_in", SessionState.code (client.State()))

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
let ``during an outage no token is returned for an expired access token, and the next request after it refreshes`` () =
    let browser, client = signedInWith epoch SessionScoped (grantBodyAt epoch 480. 260000. "a")
    browser.Now <- epoch.AddMinutes 481.
    browser.Exchange <- fun _ _ -> async { return Failed Unreachable }
    Assert.Equal("provider_unavailable", tokenText (run (client.TokenProvider())))
    browser.Now <- epoch.AddMinutes 500.
    Assert.Equal("provider_unavailable", tokenText (run (client.TokenProvider())))
    Assert.Equal("provider_unavailable", SessionState.code (client.State()))
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt epoch 480. 260000. "b")
    Assert.Equal("ghu_fake_b", tokenText (run (client.TokenProvider())))
    Assert.Equal("signed_in", SessionState.code (client.State()))

// ---------------------------------------------------------------------------
// FID-SES-009: restore on page load.

let private restoring (tab: (string * string) list) (device: (string * string) list) (now: DateTimeOffset) =
    let browser = Browser(now, noExchange)
    for k, v in tab do browser.Tab[k] <- v
    for k, v in device do browser.Device[k] <- v
    let client = FidesClient.create configuration catalog browser.Ports
    browser, client, run (client.Restore())

[<Fact>]
[<Trait("Verifies", "FID-SES-009")>]
let ``a valid stored session restores as signed in`` () =
    let stored = Codec.encodeSession (session (epoch.AddHours 8.) (epoch.AddDays 1.))
    let _, client, state = restoring [ sessionKey, stored ] [] epoch
    Assert.Equal("signed_in", SessionState.code state)
    Assert.Equal("ghu_fake_s", tokenText (run (client.TokenProvider())))

[<Fact>]
[<Trait("Verifies", "FID-SES-009")>]
let ``a stored session whose refresh token has expired is removed from both stores and reported expired`` () =
    let refreshExpiry = epoch.AddDays 1.
    let stored = Codec.encodeSession (session (epoch.AddHours 8.) refreshExpiry)
    let browser, client, state = restoring [ sessionKey, stored ] [ sessionKey, stored ] refreshExpiry
    Assert.Equal("expired", SessionState.code state)
    Assert.Empty browser.Tab
    Assert.Empty browser.Device
    Assert.Equal("expired", tokenText (run (client.TokenProvider())))
    Assert.Empty browser.Posted

[<Fact>]
[<Trait("Verifies", "FID-SES-009")>]
let ``a corrupt stored session, or a stored identity without its grant, is not trusted`` () =
    let identityOnly =
        """{"grant":{"identity":{"provider":"github","subject":"583231","login":"octocat"}},"meta":{"retention":"session"}}"""

    for stored in [ "{not json"; identityOnly; """{"meta":{"retention":"session"}}""" ] do
        let _, client, state = restoring [ sessionKey, stored ] [] epoch
        Assert.Equal("signed_out", SessionState.code state)
        Assert.Equal("none", tokenText (run (client.TokenProvider())))

// ---------------------------------------------------------------------------
// FID-IDN-004: a callback belongs to the tab and application that started it.

let private summa: ClientConfiguration =
    { configuration with
        Application = "summa-test"
        RedirectUri = "https://summa.example/auth/callback" }

[<Fact>]
[<Trait("Verifies", "FID-IDN-004")>]
let ``another application's callback in the same tab is refused without an exchange call, and the initiator's completes`` () =
    let browser = Browser(epoch, fun _ _ -> respond 200 (grantBodyAt epoch 480. 260000. "a"))
    let chrona = FidesClient.create configuration catalog browser.Ports
    let summaClient = FidesClient.create summa catalog browser.Ports
    run (chrona.SignIn MemoryOnly) |> ignore
    let state = pendingState browser "chrona-test"
    // Application B's callback page receives application A's code and state.
    Assert.Equal(StateInvalid, run (summaClient.CompleteCallback [ "code", "c"; "state", state ]))
    Assert.Empty browser.Posted
    // B also has its own sign-in pending: A's state still does not match it.
    run (summaClient.SignIn MemoryOnly) |> ignore
    Assert.Equal(StateInvalid, run (summaClient.CompleteCallback [ "code", "c"; "state", state ]))
    Assert.Empty browser.Posted
    Assert.Equal("signed_in", CallbackOutcome.code (run (chrona.CompleteCallback [ "code", "c"; "state", state ])))
    Assert.Equal(1, browser.Posted.Count)

[<Fact>]
[<Trait("Verifies", "FID-IDN-004")>]
let ``a callback in a tab that did not start the sign-in is refused without an exchange call`` () =
    let starting = Browser(epoch, noExchange)
    run ((FidesClient.create configuration catalog starting.Ports).SignIn MemoryOnly) |> ignore
    let other = Browser(epoch, noExchange)
    let client = FidesClient.create configuration catalog other.Ports
    Assert.Equal(StateInvalid, run (client.CompleteCallback [ "code", "c"; "state", pendingState starting "chrona-test" ]))
    Assert.Empty other.Posted

// ---------------------------------------------------------------------------
// FID-IDN-009: an outage during sign-in leaves an existing session alone.

[<Fact>]
[<Trait("Verifies", "FID-IDN-009")>]
let ``an outage during a signed-in person's re-sign-in leaves state and token unchanged, and a retry completes with a new state`` () =
    let browser, client = signedInWith epoch SessionScoped (grantBodyAt epoch 480. 260000. "a")
    let storedBefore = browser.Tab[sessionKey]
    run (client.SignIn SessionScoped) |> ignore
    Assert.Equal("signed_in", SessionState.code (client.State()))
    let firstState = pendingState browser "chrona-test"
    browser.Exchange <- fun _ _ -> respond 503 (Protocol.encodeRefusal Protocol.ProviderUnavailable)
    let outcome = run (client.CompleteCallback [ "code", "c2"; "state", firstState ])
    Assert.Equal("provider_unavailable", CallbackOutcome.code outcome)
    Assert.Equal("signed_in", SessionState.code (client.State()))
    Assert.Equal("ghu_fake_a", tokenText (run (client.TokenProvider())))
    Assert.Equal(storedBefore, browser.Tab[sessionKey])
    // Retry: a fresh state and verifier, and the sign-in completes.
    run (client.SignIn SessionScoped) |> ignore
    let retry = Codec.decodePending browser.Tab["fides.chrona-test.pending"] |> Option.get
    Assert.NotEqual<string>(firstState, retry.State)
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt epoch 480. 260000. "c")
    Assert.Equal("signed_in", CallbackOutcome.code (run (client.CompleteCallback [ "code", "c3"; "state", retry.State ])))
    Assert.Equal("ghu_fake_c", tokenText (run (client.TokenProvider())))

[<Fact>]
[<Trait("Verifies", "FID-IDN-009")>]
let ``an outage during a first sign-in reports provider_unavailable with no session`` () =
    let browser = Browser(epoch, fun _ _ -> respond 503 (Protocol.encodeRefusal Protocol.ProviderUnavailable))
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn MemoryOnly) |> ignore
    run (client.CompleteCallback [ "code", "c"; "state", pendingState browser "chrona-test" ]) |> ignore
    Assert.Equal("provider_unavailable", SessionState.code (client.State()))
    Assert.Equal("none", tokenText (run (client.TokenProvider())))
