/// The client, the exchange core and simulated GitHub together: the whole
/// sign-in, refresh and sign-out a Chrona user would go through.
module Fides.Tests.ClientEndToEndTests

open System
open Xunit
open Fides
open Fides.Client
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser

type private World() =
    member val GitHub = initial epoch with get, set

/// The exchange core behind HTTP, as the browser reaches it, running against
/// the simulated GitHub in `world`.
let private exchangeOver (world: World) (path: string) (body: string) =
    async {
        let request: Service.HostRequest =
            { Method = "POST"
              Path = path
              Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
              Body = body }

        let next, (response: Service.HostResponse, _) = SimulatedHost.run true world.GitHub (Service.handle ExchangeFixture.configuration request)
        world.GitHub <- next
        return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
    }

/// A person signed in through simulated GitHub, with the browser's clock
/// `skew` away from GitHub's and the exchange's.
let private signedInThroughGitHub (skew: TimeSpan) (retention: Retention) =
    let world = World()
    let browser = Browser(epoch + skew, exchangeOver world)
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn retention) |> ignore
    let authorizeUrl = Uri(Seq.exactlyOne browser.Navigations)
    let query = authorizeUrl.Query.TrimStart('?').Split('&') |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1]) |> Map.ofArray
    let next, code = authorize octocat query["redirect_uri"] query["code_challenge"] world.GitHub
    world.GitHub <- next

    match run (client.CompleteCallback [ "code", code; "state", query["state"] ]) with
    | CompletedSignIn _ -> ()
    | other -> failwith $"sign-in failed: {other}"

    world, browser, client

/// Moves GitHub's clock and the browser's together.
let private elapse (by: TimeSpan) (world: World) (browser: Browser) =
    world.GitHub <- advance by world.GitHub
    browser.Now <- browser.Now + by

let private refreshes (browser: Browser) =
    browser.Posted |> Seq.filter (fun (p, _) -> p = Protocol.RefreshPath) |> Seq.length

let private token (client: FidesClient) =
    run (client.TokenProvider()) |> Result.defaultWith (fun e -> failwith $"expected a token, got {e}")

[<Fact>]
[<Trait("Verifies", "FID-REL-006")>]
let ``with the browser ten minutes slow, Arca never gets a token GitHub has expired`` () =
    let world, browser, client = signedInThroughGitHub (TimeSpan.FromMinutes -10.) MemoryOnly
    let first = token client
    // GitHub's eight hours are up; the browser's clock reads 7 h 50.
    elapse (TimeSpan.FromHours 8.) world browser
    Assert.False(accessTokenValid (Secret.reveal first) world.GitHub)
    let second = token client
    Assert.NotEqual(first, second)
    Assert.True(accessTokenValid (Secret.reveal second) world.GitHub)

[<Fact>]
[<Trait("Verifies", "FID-REL-006")>]
let ``with the browser ten minutes fast, the token is refreshed at its real lifetime, not early`` () =
    let world, browser, client = signedInThroughGitHub (TimeSpan.FromMinutes 10.) MemoryOnly
    let first = token client
    // 7 h 54 later on both clocks: six minutes of real life left, more than the margin.
    elapse (TimeSpan.FromMinutes 474.) world browser
    Assert.Equal(first, token client)
    Assert.True(accessTokenValid (Secret.reveal first) world.GitHub)
    Assert.Equal(0, refreshes browser)
    elapse (TimeSpan.FromMinutes 1.) world browser
    let second = token client
    Assert.NotEqual(first, second)
    Assert.Equal(1, refreshes browser)

[<Fact>]
[<Trait("Verifies", "FID-SES-005")>]
let ``a 401 refreshes through the exchange, and only a grant GitHub refuses revokes the session`` () =
    let world, browser, client = signedInThroughGitHub TimeSpan.Zero SessionScoped
    let first = token client
    run (client.ReportUnauthorized())
    Assert.Equal("signed_in", SessionState.code (client.State()))
    let second = token client
    Assert.NotEqual(first, second)
    Assert.True(accessTokenValid (Secret.reveal second) world.GitHub)
    // The person revokes the App's authorization at GitHub.
    world.GitHub <-
        { world.GitHub with
            AccessTokens = world.GitHub.AccessTokens |> Map.map (fun _ r -> { r with Revoked = true })
            RefreshTokens = world.GitHub.RefreshTokens |> Map.map (fun _ r -> { r with Retired = true }) }

    run (client.ReportUnauthorized())
    Assert.Equal("revoked", SessionState.code (client.State()))
    Assert.Empty browser.Tab
    Assert.Equal("fides:chrona-test:revoked", Seq.last browser.Broadcasts)
    Assert.Equal(Error TokenUnavailable.Revoked, run (client.TokenProvider()))

[<Fact>]
[<Trait("Verifies", "FID-REL-010")>]
[<Trait("Verifies", "FID-SES-005")>]
let ``through a GitHub outage the session is kept, no token is handed out, and recovery refreshes`` () =
    let world, browser, client = signedInThroughGitHub TimeSpan.Zero SessionScoped
    let first = token client
    world.GitHub <- { world.GitHub with Outage = TokenEndpointDown }
    run (client.ReportUnauthorized())
    Assert.Equal("provider_unavailable", SessionState.code (client.State()))
    Assert.Equal(Error(TokenUnavailable.ProviderFailed "provider_unavailable"), run (client.TokenProvider()))
    elapse (TimeSpan.FromHours 9.) world browser
    Assert.Equal(Error(TokenUnavailable.ProviderFailed "provider_unavailable"), run (client.TokenProvider()))
    Assert.True(browser.Tab.ContainsKey "fides.chrona-test.session")
    world.GitHub <- { world.GitHub with Outage = NoOutage }
    let second = token client
    Assert.NotEqual(first, second)
    Assert.True(accessTokenValid (Secret.reveal second) world.GitHub)
    Assert.Equal("signed_in", SessionState.code (client.State()))

[<Fact>]
[<Trait("Verifies", "FID-IDN-009")>]
let ``a GitHub outage during a signed-in person's re-sign-in keeps the session, and a retry with a fresh state completes`` () =
    let world, browser, client = signedInThroughGitHub TimeSpan.Zero SessionScoped
    let first = token client

    let attempt () =
        run (client.SignIn SessionScoped) |> ignore
        let url = Uri(Seq.last browser.Navigations)
        let query = url.Query.TrimStart('?').Split('&') |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1]) |> Map.ofArray
        let next, code = authorize octocat query["redirect_uri"] query["code_challenge"] world.GitHub
        world.GitHub <- next
        query["state"], run (client.CompleteCallback [ "code", code; "state", query["state"] ])

    world.GitHub <- { world.GitHub with Outage = TokenEndpointDown }
    let failedState, failed = attempt ()
    Assert.Equal("provider_unavailable", CallbackOutcome.code failed)
    Assert.Equal("signed_in", SessionState.code (client.State()))
    Assert.Equal(first, token client)
    world.GitHub <- { world.GitHub with Outage = NoOutage }
    let retryState, retried = attempt ()
    Assert.NotEqual<string>(failedState, retryState)
    Assert.Equal("signed_in", CallbackOutcome.code retried)
    Assert.True(accessTokenValid (Secret.reveal (token client)) world.GitHub)

[<Fact>]
[<Trait("Verifies", "FID-CLI-001")>]
[<Trait("Verifies", "FID-PRV-003")>]
let ``a person signs in, Arca gets a token, it refreshes after eight hours, and sign-out revokes it at GitHub`` () =
    let world = World()

    // The exchange core behind HTTP, as the browser would reach it.
    let exchange (path: string) (body: string) =
        async {
            let request: Service.HostRequest =
                { Method = "POST"
                  Path = path
                  Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
                  Body = body }

            let next, (response: Service.HostResponse, _) = SimulatedHost.run true world.GitHub (Service.handle ExchangeFixture.configuration request)
            world.GitHub <- next
            return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
        }

    let browser = Browser(epoch, exchange)
    let client = FidesClient.create configuration catalog browser.Ports

    // 1. Sign in: the person approves at GitHub, which redirects back.
    run (client.SignIn MemoryOnly) |> ignore
    let authorizeUrl = Uri(Seq.exactlyOne browser.Navigations)
    let query = authorizeUrl.Query.TrimStart('?').Split('&') |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1]) |> Map.ofArray
    let next, code = authorize octocat query["redirect_uri"] query["code_challenge"] world.GitHub
    world.GitHub <- next
    let outcome = run (client.CompleteCallback [ "code", code; "state", query["state"] ])

    match outcome with
    | CompletedSignIn identity ->
        Assert.Equal("octocat", identity.Login)
        Assert.Equal("583231", identity.Subject)
    | other -> failwith $"sign-in failed: {other}"

    // 2. Arca asks for a token: the one GitHub issued.
    let first = run (client.TokenProvider()) |> Result.defaultWith (fun e -> failwith $"{e}")
    Assert.True(accessTokenValid (Secret.reveal first) world.GitHub)

    // 3. Eight hours later the token is refreshed through the exchange.
    world.GitHub <- advance (TimeSpan.FromHours 8.) world.GitHub
    browser.Now <- epoch.AddHours 8.
    let second = run (client.TokenProvider()) |> Result.defaultWith (fun e -> failwith $"{e}")
    Assert.NotEqual(first, second)
    Assert.True(accessTokenValid (Secret.reveal second) world.GitHub)

    // 4. Sign-out revokes the grant at GitHub.
    Assert.Equal(RevokedAtProvider, run (client.SignOut()))
    Assert.False(accessTokenValid (Secret.reveal second) world.GitHub)
    Assert.Equal(Error TokenUnavailable.NoToken, run (client.TokenProvider()))
