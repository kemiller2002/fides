/// The identity model (WI-0028): the provider-qualified principal applications
/// key people by (FID-IDN-003), no automatic linking across providers
/// (FID-IDN-006), the authentication time that sign-in sets and refresh keeps
/// (FID-IDN-010), and the account-recovery limits documented for applications
/// (FID-IDN-008).
module Fides.Tests.IdentityModelTests

open System
open Xunit
open Fides
open Fides.Client
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser

let private identity provider subject login : Identity =
    { Provider = ProviderId provider; Subject = subject; Login = login; Name = Some login; AuthenticatedAt = None }

let private principalOf (i: Identity) = Identity.principal i |> Option.map Principal.value

// ---------------------------------------------------------------------------
// FID-IDN-003: the principal.

[<Fact>]
[<Trait("Verifies", "FID-IDN-003")>]
let ``the principal is provider-qualified, so equal subjects from two providers differ`` () =
    Assert.Equal(Some "github:583231", principalOf (identity "github" "583231" "octocat"))
    Assert.Equal(Some "example:583231", principalOf (identity "example" "583231" "octocat"))
    Assert.NotEqual(Identity.principal (identity "github" "583231" "o"), Identity.principal (identity "example" "583231" "o"))

[<Fact>]
[<Trait("Verifies", "FID-IDN-003")>]
let ``a login or name change keeps the principal; a reused login with a new subject is a new principal`` () =
    let before = identity "github" "583231" "octocat"
    let renamed = { before with Login = "monalisa"; Name = Some "Mona" }
    let reused = identity "github" "999" "octocat"
    Assert.Equal(Identity.principal before, Identity.principal renamed)
    Assert.NotEqual(Identity.principal before, Identity.principal reused)

[<Theory>]
[<InlineData("github", "")>]
[<InlineData("", "1")>]
[<InlineData("git:hub", "1")>]
[<InlineData("github", "a b")>]
[<InlineData("github", "a\nb")>]
[<Trait("Verifies", "FID-IDN-003")>]
let ``a provider or subject that could not split back into the same two parts has no principal`` (provider: string, subject: string) =
    Assert.Equal(None, Identity.principal (identity provider subject "x"))

[<Fact>]
[<Trait("Verifies", "FID-IDN-003")>]
let ``a principal parses back to the same value`` () =
    let text = "github:583231"
    Assert.Equal(Some text, Principal.parse text |> Option.map Principal.value)
    Assert.Equal(None, Principal.parse "583231")
    Assert.Equal(None, Principal.parse ":1")

[<Fact>]
[<Trait("Verifies", "FID-IDN-003")>]
let ``the wire identity carries the principal and ignores a supplied one on reading`` () =
    let grant: TokenGrant =
        { AccessToken = Secret.create "a"; AccessTokenExpiresAt = epoch; RefreshToken = Secret.create "r"; RefreshTokenExpiresAt = epoch.AddDays 1. }

    let body = Protocol.encodeGrant grant (Some(identity "github" "583231" "octocat"))
    Assert.Contains("\"principal\":\"github:583231\"", body)
    // A forged principal in a body does not matter: the principal is derived.
    let forged = body.Replace("github:583231", "github:1")
    let _, read = (Protocol.decodeGrant forged).Value
    Assert.Equal(Some "github:583231", principalOf read.Value)

// ---------------------------------------------------------------------------
// FID-IDN-006: no automatic linking.

[<Fact>]
// FID-IDN-006 stays deferred: this guards the absence of any linking input, it
// does not verify linking, so it carries no Verifies trait.
let ``identities that share login and name across providers are two principals; there is no e-mail to match`` () =
    let a = identity "github" "1" "same"
    let b = identity "example" "1" "same"
    Assert.NotEqual(Identity.principal a, Identity.principal b)
    // The identity carries no e-mail, so nothing in it can link two providers.
    let fields = typeof<Identity>.GetProperties() |> Array.map _.Name |> Set.ofArray
    Assert.Equal<Set<string>>(Set.ofList [ "Provider"; "Subject"; "Login"; "Name"; "AuthenticatedAt" ], fields)

// ---------------------------------------------------------------------------
// FID-IDN-010: authentication time.

let private fixedNow = epoch.AddHours 3.

[<Fact>]
[<Trait("Verifies", "FID-IDN-010")>]
let ``recent authentication fails closed at its boundaries`` () =
    let at (t: DateTimeOffset option) = { identity "github" "1" "o" with AuthenticatedAt = t }
    let window = TimeSpan.FromMinutes 15.
    let recent t = Identity.authenticatedWithin window fixedNow (at t)
    Assert.True(recent (Some fixedNow))
    Assert.True(recent (Some(fixedNow - window)))
    Assert.False(recent (Some(fixedNow - window - TimeSpan.FromTicks 1L)))
    Assert.False(recent (Some(fixedNow + TimeSpan.FromTicks 1L)))
    Assert.False(recent None)
    Assert.False(Identity.authenticatedWithin TimeSpan.Zero fixedNow (at (Some fixedNow)))

[<Fact>]
[<Trait("Verifies", "FID-IDN-010")>]
let ``the exchange sets the authentication time when it answers the token request`` () =
    let configuration = ExchangeFixture.configuration
    let world, context = signedInAtGitHub chrona octocat (initial epoch)

    let request: Service.HostRequest =
        { Method = "POST"
          Path = Protocol.TokenPath
          Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
          Body = tokenBody chrona context.Code verifier chrona.RedirectUris.Head }

    let _, (response: Service.HostResponse, _) = SimulatedHost.run true world (Service.handle configuration request)
    Assert.Equal(200, response.Status)
    let _, read = (Protocol.decodeGrant response.Body).Value
    Assert.Equal(Some epoch, read.Value.AuthenticatedAt)
    Assert.Equal(Some "github:583231", principalOf read.Value)

let private signedInAt (browserNow: DateTimeOffset) (retention: Retention) (exchangeBody: string) =
    let browser = Browser(browserNow, fun _ _ -> respond 200 exchangeBody)
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn retention) |> ignore
    let state = (Codec.decodePending browser.Tab["fides.chrona-test.pending"] |> Option.get).State
    let outcome = run (client.CompleteCallback [ "code", "c"; "state", state ])
    browser, client, outcome

[<Fact>]
[<Trait("Verifies", "FID-IDN-010")>]
let ``sign-in records the authentication time on the browser's clock, whatever the exchange's clock says`` () =
    let slow = epoch.AddMinutes -10.
    let browser, client, outcome = signedInAt slow SessionScoped (grantBodyAt epoch 480. 260000. "a")

    match outcome with
    | CompletedSignIn identity -> Assert.Equal(Some slow, identity.AuthenticatedAt)
    | other -> failwith $"unexpected {other}"

    match client.State() with
    | SignedIn identity -> Assert.Equal(Some slow, identity.AuthenticatedAt)
    | other -> failwith $"unexpected {other}"

    let stored = Codec.decodeSession browser.Tab["fides.chrona-test.session"] |> Option.get
    Assert.Equal(Some slow, stored.Identity.AuthenticatedAt)

[<Fact>]
[<Trait("Verifies", "FID-IDN-010")>]
let ``a refreshed session keeps the authentication time, in memory and in storage`` () =
    let browser, client, _ = signedInAt epoch SessionScoped (grantBodyAt epoch 480. 260000. "a")
    browser.Now <- epoch.AddMinutes 476.
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt browser.Now 480. 260000. "b")
    Assert.Equal("ghu_fake_b", (run (client.TokenProvider()) |> Result.map Secret.reveal |> Result.defaultValue "none"))

    match client.State() with
    | SignedIn identity -> Assert.Equal(Some epoch, identity.AuthenticatedAt)
    | other -> failwith $"unexpected {other}"

    let stored = Codec.decodeSession browser.Tab["fides.chrona-test.session"] |> Option.get
    Assert.Equal(Some epoch, stored.Identity.AuthenticatedAt)
    // Eight hours after the sign-in, a refresh did not make the person recent.
    Assert.False(Identity.authenticatedWithin (TimeSpan.FromMinutes 15.) browser.Now stored.Identity)

[<Fact>]
[<Trait("Verifies", "FID-IDN-010")>]
let ``a session stored before the authentication time existed restores with an unknown time, which is not recent`` () =
    let browser, _, _ = signedInAt epoch SessionScoped (grantBodyAt epoch 480. 260000. "a")
    let key = "fides.chrona-test.session"
    // The 2.0.0 shape: no principal and no authenticatedAt in the identity.
    let legacy =
        browser.Tab[key]
            .Replace(",\"principal\":\"github:583231\"", "")
            .Replace($",\"authenticatedAt\":\"{Protocol.formatInstant epoch}\"", "")

    Assert.DoesNotContain("authenticatedAt", legacy)
    browser.Tab[key] <- legacy
    let again = FidesClient.create configuration catalog browser.Ports

    match run (again.Restore()) with
    | SignedIn identity ->
        Assert.Equal(None, identity.AuthenticatedAt)
        Assert.False(Identity.authenticatedWithin (TimeSpan.FromDays 365.) browser.Now identity)
    | other -> failwith $"unexpected {other}"

// ---------------------------------------------------------------------------
// FID-IDN-008: account recovery is the provider's (a documentation obligation).

[<Fact>]
[<Trait("Verifies", "FID-IDN-008")>]
let ``the client guide and the error screens say recovery is GitHub's and that Fides cannot detect it`` () =
    let guide = RepositoryFiles.read "docs/client/README.md"
    let screens = RepositoryFiles.read "docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md"
    Assert.Contains("Account recovery is GitHub's", guide)
    Assert.Contains("Fides\ncannot detect a recovered or taken-over GitHub account", guide.Replace("\r\n", "\n"))
    Assert.Contains("require recent authentication", guide)
    // S5 carries the sentence the person reads; S10 points to the same one.
    let row (prefix: string) = screens.Split('\n') |> Array.find (fun l -> l.StartsWith prefix)
    Assert.Contains("Recover your GitHub account with GitHub", row "| S5 ")
    Assert.Contains("FID-IDN-008", row "| S10 ")
