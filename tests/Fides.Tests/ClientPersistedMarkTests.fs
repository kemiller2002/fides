/// WI-0050 (FID-REL-010, FID-SES-005, FID-SES-009): a 401's expiry mark on the
/// access token survives a reload, and is never written over a grant that was
/// renewed in the meantime.
module Fides.Tests.ClientPersistedMarkTests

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

let private signedInWith (retention: Retention) (body: string) =
    let browser = Browser(epoch, fun _ _ -> respond 200 body)
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn retention) |> ignore
    let pending = Codec.decodePending browser.Tab["fides.chrona-test.pending"] |> Option.get
    let outcome = run (client.CompleteCallback [ "code", "c"; "state", pending.State ])
    Assert.Equal("signed_in", CallbackOutcome.code outcome)
    browser, client

let private stored (store: Collections.Generic.Dictionary<string, string>) =
    Codec.decodeSession store[sessionKey] |> Option.get

/// A new page on the same browser: the same stores and clock, a fresh client.
let private reload (browser: Browser) =
    let client = FidesClient.create configuration catalog browser.Ports
    client, run (client.Restore())

let private consent text =
    Persistent(PersistenceConsent.givenAfter text |> Result.toOption |> Option.get)

let private outage = fun _ _ -> respond 503 (Protocol.encodeRefusal Protocol.ProviderUnavailable)

let private session (suffix: string) (accessExpiry: DateTimeOffset) : Session =
    { Grant =
        { AccessToken = Secret.create ("ghu_fake_" + suffix)
          AccessTokenExpiresAt = accessExpiry
          RefreshToken = Secret.create ("ghr_fake_" + suffix)
          RefreshTokenExpiresAt = epoch.AddDays 180. }
      Identity = { Provider = ProviderId "github"; Subject = "583231"; Login = "octocat"; Name = None; AuthenticatedAt = None }
      Retention = SessionScoped; Tenancy = None }

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
let ``the mark is written only over the unmarked grant it was made on`` () =
    let marked = session "a" epoch
    let write = Tokens.markToPersist (Some marked)
    // The store still holds the rejected grant, unmarked: the mark is written.
    let written = write (Some(session "a" (epoch.AddHours 8.))) |> Option.get
    Assert.Equal(epoch, written.Grant.AccessTokenExpiresAt)
    Assert.Equal<AccessToken>(marked.Grant.AccessToken, written.Grant.AccessToken)
    // A grant renewed since (here or in another tab) is never overwritten.
    Assert.True((write (Some(session "b" (epoch.AddHours 8.)))).IsNone)
    // Same access token but a rotated refresh token: not the marked grant.
    let rotated = { session "a" (epoch.AddHours 8.) with Grant = { (session "a" (epoch.AddHours 8.)).Grant with RefreshToken = Secret.create "ghr_fake_z" } }
    Assert.True((write (Some rotated)).IsNone)
    // Already marked, removed, or nothing marked: nothing to write.
    Assert.True((write (Some marked)).IsNone)
    Assert.True((write None).IsNone)
    Assert.True((Tokens.markToPersist None (Some marked)).IsNone)

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
[<Trait("Verifies", "FID-SES-009")>]
let ``a reload during an outage after a 401 does not restore the rejected token`` () =
    for retention, store in
        [ SessionScoped, (fun (b: Browser) -> b.Tab)
          consent "kept on this device", (fun (b: Browser) -> b.Device) ] do
        let browser, client = signedInWith retention (grantBodyAt epoch 480. 260000. "a")
        browser.Now <- epoch.AddMinutes 30.
        browser.Exchange <- outage
        run (client.ReportUnauthorized())
        Assert.Equal("provider_unavailable", SessionState.code (client.State()))
        Assert.Equal(epoch.AddMinutes 30., (stored (store browser)).Grant.AccessTokenExpiresAt)

        let reloaded, state = reload browser
        Assert.Equal("signed_in", SessionState.code state)
        Assert.Equal("provider_unavailable", tokenText (run (reloaded.TokenProvider())))

        // Once the exchange is back, the reloaded page refreshes and continues.
        browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt browser.Now 480. 260000. "b")
        Assert.Equal("ghu_fake_b", tokenText (run (reloaded.TokenProvider())))
        Assert.Equal("ghu_fake_b", Secret.reveal (stored (store browser)).Grant.AccessToken)

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
let ``a 401 whose refresh succeeds stores the new grant, not the mark`` () =
    let browser, client = signedInWith SessionScoped (grantBodyAt epoch 480. 260000. "a")
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt epoch 480. 260000. "b")
    run (client.ReportUnauthorized())
    let kept = stored browser.Tab
    Assert.Equal("ghu_fake_b", Secret.reveal kept.Grant.AccessToken)
    Assert.Equal(epoch.AddMinutes 480., kept.Grant.AccessTokenExpiresAt)
    let reloaded, _ = reload browser
    browser.Exchange <- noExchange
    Assert.Equal("ghu_fake_b", tokenText (run (reloaded.TokenProvider())))

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
let ``a 401 never writes its mark over a grant another tab renewed and stored`` () =
    let browser, client = signedInWith (consent "kept") (grantBodyAt epoch 480. 260000. "a")
    // Another tab rotated the grant and stored it before this tab's 401.
    let renewed = { stored browser.Device with Grant = (session "c" (epoch.AddHours 8.)).Grant }
    browser.Device[sessionKey] <- Codec.encodeSession renewed
    browser.Exchange <- outage
    run (client.ReportUnauthorized())
    let kept = stored browser.Device
    Assert.Equal("ghu_fake_c", Secret.reveal kept.Grant.AccessToken)
    Assert.Equal(epoch.AddHours 8., kept.Grant.AccessTokenExpiresAt)
    // With the refresh lock (WI-0029) the tab adopts the sibling's newer grant
    // under the lock instead of spending an exchange call on the old one.
    Assert.Equal(0, refreshCalls browser)

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
let ``a memory-only session's 401 writes nothing to any store`` () =
    let browser, client = signedInWith MemoryOnly (grantBodyAt epoch 480. 260000. "a")
    browser.Exchange <- outage
    run (client.ReportUnauthorized())
    Assert.Empty browser.Tab
    Assert.Empty browser.Device
    Assert.Equal("provider_unavailable", tokenText (run (client.TokenProvider())))
