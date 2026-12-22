/// The application side of the central flow: the sign-in client an
/// application runs in the browser, against the real authority, with a
/// second application alongside to show single sign-on and isolation.
module Fides.Tests.Central.CentralClientTests

open System
open Xunit
open Fides
open Fides.Client
open Fides.Authority
open Fides.Acceptance.GitHubSimulator
open Fides.Tests.Central.CentralHarness
open Fides.Tests.FakeBrowser

/// One person's browser: the authority's cookies, shared by every tab, and
/// the world behind it.
type Device() =
    member val World = start with get, set
    member val Cookies = noCookies with get, set

/// An application open in one tab of a device.
type Tab(device: Device, client: string, redirect: string) =
    let origin = (Registry.originOf redirect).Value

    let exchange (path: string) (body: string) =
        async {
            let headers = [ "Content-Type", CentralClient.FormContentType; "Origin", origin ]
            let world, _, response = call device.World noCookies "POST" path headers body
            device.World <- world
            return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
        }

    let browser = Browser(device.World.GitHub.Now, exchange)
    let fides = CentralClient.create { Authority = issuer; ClientId = client; RedirectUri = redirect } browser.Ports

    member _.Browser = browser
    member _.Fides = fides

    /// Follows the browser's last navigation to the authority, approving at
    /// GitHub as `user` if GitHub is reached, and returns where it lands.
    member _.Follow(user: User) =
        let address = browser.Navigations[browser.Navigations.Count - 1]
        let world, cookies, response = get device.World device.Cookies (address.Substring issuer.Length)
        device.World <- world
        device.Cookies <- cookies
        let target = location response

        if target.StartsWith "https://github.com/" then
            let world, callback = approveAtGitHub user device.World target
            let world, cookies, response = get world device.Cookies callback
            device.World <- world
            device.Cookies <- cookies
            location response
        else
            target

    member this.SignIn(user: User) =
        browser.Now <- device.World.GitHub.Now
        run (fides.SignIn SessionScoped) |> ignore
        let landed = this.Follow user
        Assert.StartsWith(redirect, landed)
        run (fides.CompleteCallback(queryOf landed |> Map.toList))

    member _.Token() =
        browser.Now <- device.World.GitHub.Now
        run (fides.TokenProvider())

    /// A gateway call as Arca makes it: with the token provider's token.
    member this.Arca (httpMethod: string) (path: string) (body: string) =
        match this.Token() with
        | Ok token ->
            let world, response = gateway device.World httpMethod path (Secret.reveal token) [ "Origin", origin ] body
            device.World <- world
            response.Status
        | Error _ -> 0

[<Fact>]
[<Trait("Verifies", "FID-CEN-017")>]
let ``an application signs in through the authority and reaches its data through the gateway`` () =
    let device = Device()
    let tab = Tab(device, chrona, chronaRedirect)

    match tab.SignIn octocat with
    | CompletedSignIn identity ->
        Assert.Equal("583231", identity.Subject)
        Assert.Equal("octocat", identity.Login)
        Assert.Equal(Some "github:583231", Identity.principal identity |> Option.map Principal.value)
    | other -> failwithf "sign-in: %A" other

    Assert.Equal(SessionState.code (tab.Fides.State()), "signed_in")
    // The address bar no longer shows the code.
    Assert.Equal(chronaRedirect, tab.Browser.Addresses[tab.Browser.Addresses.Count - 1])
    Assert.Equal(201, tab.Arca "PUT" $"/repos/{chronaRepository}/contents/a.json" "{}")
    Assert.Equal(200, tab.Arca "GET" $"/repos/{chronaRepository}/contents/a.json" "")
    Assert.Equal(403, tab.Arca "GET" $"/repos/{probeRepository}/contents/a.json" "")

    // Nothing the browser holds is a GitHub credential.
    let held = String.Join("\n", Seq.append tab.Browser.Tab.Values tab.Browser.Device.Values)
    Assert.DoesNotContain("ghu_", held)
    Assert.DoesNotContain("ghr_", held)
    Assert.True(tab.Browser.Device.Count = 0)
    // The token Arca is given is refused by GitHub itself: it is not a GitHub token.
    let token = match tab.Token() with Ok token -> Secret.reveal token | Error _ -> ""
    let asGitHubToken = (GitHub.provider GitHub.githubDotCom).IdentityRequest(Secret.create token)
    let _, outcome = Fides.Acceptance.SimulatedHost.send device.World.GitHub asGitHubToken
    Assert.Equal(HttpOutcome.Responded { Status = 401; Body = """{"message":"Bad credentials"}""" }, outcome)

[<Fact>]
[<Trait("Verifies", "FID-CEN-017")>]
[<Trait("Verifies", "FID-CEN-005")>]
let ``a second application signs in with no GitHub prompt, and each is confined to its own repository`` () =
    let device = Device()
    let first = Tab(device, chrona, chronaRedirect)
    let second = Tab(device, probe, probeRedirect)
    Assert.True(match first.SignIn octocat with CompletedSignIn _ -> true | _ -> false)
    let before = githubRequests device.World

    // The second application was never registered with GitHub: it is a
    // client of the authority only, and the session signs it in.
    match second.SignIn hubot with
    | CompletedSignIn identity -> Assert.Equal("octocat", identity.Login)
    | other -> failwithf "second sign-in: %A" other

    Assert.Equal(before, githubRequests device.World)
    Assert.Equal(200, second.Arca "GET" $"/repos/{probeRepository}" "")
    Assert.Equal(403, second.Arca "GET" $"/repos/{chronaRepository}" "")
    Assert.Equal(403, first.Arca "PUT" $"/repos/{probeRepository}/contents/x.json" "{}")
    Assert.True(device.World.GitHub.Files.IsEmpty)

[<Fact>]
[<Trait("Verifies", "FID-CEN-017")>]
let ``the client refreshes its token, once, when it nears expiry`` () =
    let device = Device()
    let tab = Tab(device, chrona, chronaRedirect)
    tab.SignIn octocat |> ignore
    let text (token: Result<AccessToken, TokenUnavailable>) = match token with Ok token -> Secret.reveal token | Error reason -> failwithf "%A" reason
    let posts () = tab.Browser.Posted |> Seq.filter (fun (_, body) -> body.Contains "grant_type=refresh_token") |> Seq.length
    let first = text (tab.Token())
    device.World <- advance (TimeSpan.FromMinutes 4.) device.World
    Assert.Equal(first, text (tab.Token()))
    Assert.Equal(0, posts ())
    device.World <- advance (TimeSpan.FromSeconds 45.) device.World
    let renewed = text (tab.Token())
    Assert.NotEqual<string>(first, renewed)
    Assert.Equal(renewed, text (tab.Token()))
    Assert.Equal(1, posts ())
    Assert.Equal(200, tab.Arca "GET" $"/repos/{chronaRepository}" "")
    // A restored tab continues the same session.
    let again = Tab(device, chrona, chronaRedirect)
    for pair in tab.Browser.Tab do again.Browser.Tab[pair.Key] <- pair.Value
    Assert.Equal("signed_in", SessionState.code (run (again.Fides.Restore())))

[<Fact>]
[<Trait("Verifies", "FID-CEN-017")>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``signing out in one application signs the person out of the other`` () =
    let device = Device()
    let first = Tab(device, chrona, chronaRedirect)
    let second = Tab(device, probe, probeRedirect)
    first.SignIn octocat |> ignore
    second.SignIn octocat |> ignore

    Assert.Equal(RevokedAtProvider, run (first.Fides.SignOut()))
    Assert.Equal("signed_out", SessionState.code (first.Fides.State()))
    Assert.Equal(0, first.Browser.Tab.Count)
    let landed = first.Follow octocat
    Assert.StartsWith(chronaRedirect, landed)
    Assert.False(device.Cookies.ContainsKey Web.SessionCookie)

    // The other application's unexpired token stops at once, and its next
    // refresh tells it the session is over.
    Assert.Equal(401, second.Arca "GET" $"/repos/{probeRepository}" "")
    run (second.Fides.ReportUnauthorized())
    Assert.Equal("expired", SessionState.code (second.Fides.State()))
    Assert.Equal(Error TokenUnavailable.Expired, second.Token())

[<Fact>]
[<Trait("Verifies", "FID-CEN-017")>]
let ``the client refuses a callback that is not its own`` () =
    let device = Device()
    let tab = Tab(device, chrona, chronaRedirect)
    run (tab.Fides.SignIn SessionScoped) |> ignore
    let landed = tab.Follow octocat
    let query = queryOf landed

    // Another issuer's response, a wrong state, or no pending sign-in.
    let attempt (pairs: Map<string, string>) =
        let other = Tab(device, chrona, chronaRedirect)
        for pair in tab.Browser.Tab do other.Browser.Tab[pair.Key] <- pair.Value
        run (other.Fides.CompleteCallback(Map.toList pairs))

    Assert.Equal(StateInvalid, attempt (query.Add("iss", "https://evil.example")))
    Assert.Equal(StateInvalid, attempt (query.Remove "iss"))
    Assert.Equal(StateInvalid, attempt (query.Add("state", "other")))
    Assert.Equal(StateInvalid, run (Tab(device, chrona, chronaRedirect).Fides.CompleteCallback(Map.toList query)))
    Assert.Equal(ProviderDenied, attempt ((query.Remove "code").Add("error", "access_denied")))

[<Fact>]
[<Trait("Verifies", "FID-CEN-017")>]
let ``an ID token for another application, issuer or sign-in is not an identity`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let now = world.GitHub.Now
    let config: CentralConfiguration = { Authority = issuer; ClientId = chrona; RedirectUri = chronaRedirect }
    Assert.True((CentralClient.identityOf config (Some "app-nonce") now tokens.Id).IsSome)
    Assert.True((CentralClient.identityOf config (Some "another-nonce") now tokens.Id).IsNone)
    Assert.True((CentralClient.identityOf { config with ClientId = probe } (Some "app-nonce") now tokens.Id).IsNone)
    Assert.True((CentralClient.identityOf { config with Authority = "https://fides.staging.test" } (Some "app-nonce") now tokens.Id).IsNone)
    Assert.True((CentralClient.identityOf config (Some "app-nonce") (now.AddMinutes 6.) tokens.Id).IsNone)
    Assert.True((CentralClient.identityOf config None now "not.a.token").IsNone)
