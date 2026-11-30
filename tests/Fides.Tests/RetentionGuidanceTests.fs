/// Token-retention guidance (WI-0040, FID-SES-008, DF-FIDES-2026-0015): the
/// client guide states the risk of persistent retention, persistence is never
/// the default, and the sealed cookie is written down with the pieces the
/// decision asks for. The cookie is built since WI-0064 (CookieSealTests,
/// SealedCookieExchangeTests, CookieClientTests); these tests check the
/// documents and the `/v1` behaviour, and do not claim FID-SES-008 verified.
module Fides.Tests.RetentionGuidanceTests

open Xunit
open Fides
open Fides.Client
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser

let private guide () = RepositoryFiles.read "docs/client/README.md"
let private protocol () = RepositoryFiles.read "docs/architecture/EXCHANGE-PROTOCOL.md"

let private consent =
    PersistenceConsent.givenAfter "Keep me signed in on this device for up to 6 months."
    |> Result.defaultWith (fun () -> failwith "consent")

let private signIn (retention: Retention) =
    let browser = Browser(epoch, fun _ _ -> respond 200 (grantBody epoch 480. 260000. "a"))
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn retention) |> ignore
    let pending = Codec.decodePending browser.Tab["fides.chrona-test.pending"] |> Option.get
    run (client.CompleteCallback [ "code", "c"; "state", pending.State ]) |> ignore
    browser

[<Fact>]
let ``the client guide states that persistent retention keeps a six-month refresh token readable by page script`` () =
    let text = (guide ()).Replace("\n", " ")
    Assert.Contains("six-month refresh token in local storage", text)
    Assert.Contains("any script running in your application's origin can read it", text)
    Assert.Contains("Do not turn persistence on by default", text)
    Assert.Contains("Content Security Policy", text)

[<Fact>]
let ``persistent retention really keeps the refresh token in script-readable local storage, which is what the guide warns of`` () =
    let persistent = signIn (Persistent consent)
    let stored = persistent.Device["fides.chrona-test.session"]
    Assert.Contains("ghr_fake_a", stored)
    Assert.Empty (signIn MemoryOnly).Device
    Assert.Empty (signIn SessionScoped).Device

[<Fact>]
let ``persistence cannot be chosen without a disclosed consent`` () =
    Assert.True(Result.isError (PersistenceConsent.givenAfter ""))
    Assert.True(Result.isError (PersistenceConsent.givenAfter "   "))

[<Fact>]
let ``the sealed refresh cookie section names the cookie, sealing, same-site, CSRF and verification the decision needs`` () =
    let text = System.Text.RegularExpressions.Regex.Replace(protocol (), @"\s+", " ")
    for required in
        [ "## 7. Sealed refresh cookie, wire `/v2` (3.0.0, WI-0064)"
          "HttpOnly"
          "SameSite=Strict"
          "AES-256-GCM"
          "sealingKey"
          "registrable domain"
          "Sec-Fetch-Site"
          "cookie_invalid"
          "7.8 Verification" ] do
        Assert.Contains(required, text)

    // It is no longer a design only, and the decision is accepted.
    Assert.DoesNotContain("(design only)", text)
    Assert.Contains("status: accepted", RepositoryFiles.read "research/decisions/DF-FIDES-2026-0019--sealed-refresh-cookie-design.md")

[<Fact>]
let ``the client guide says how to use the cookie and what MemoryOnly means under it`` () =
    let text = (guide ()).Replace("\n", " ")

    for required in
        [ "createCookieSession"
          "credentials: \"include\""
          "MemoryOnly` stays strictly in memory"
          "same-site"
          "A lost or unreadable cookie is `expired`"
          "`/v1` stays" ] do
        Assert.Contains(required, text)
