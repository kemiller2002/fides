/// WI-0053: sign out everywhere (FID-SES-010, protocol 2.3). The exchange
/// revokes the person's whole grant at GitHub, statelessly, and only for a
/// grant this application issued (GrantBinding). The client clears local
/// state and tells its tabs first, whatever GitHub then answers.
module Fides.Tests.SignOutEverywhereTests

open System
open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios

let private configuration = ExchangeFixture.configuration

let private post (registration: Registration) path body : Service.HostRequest =
    { Method = "POST"; Path = path; Headers = [ "Content-Type", "application/json"; "Origin", registration.Origins.Head ]; Body = body }

let private answer configuration world request =
    let world, (response, audit) = SimulatedHost.run true world (Service.handle configuration request)
    world, response, audit

let private json (pairs: (string * string) list) =
    JsonWrite.render (JsonWrite.Object(pairs |> List.map (fun (k, v) -> k, JsonWrite.String v)))

let private fieldOf name body = field name body |> Option.get

/// The person signs in through `registration`; the tokens it was handed.
let private signIn (registration: Registration) (user: User) (world: World) =
    let world, context = signedInAtGitHub registration user world
    let world, response, _ =
        answer configuration world (post registration TokenPath (tokenBody registration context.Code verifier registration.RedirectUris.Head))
    Assert.Equal(200, response.Status)
    world, response.Body

let private revokeGrantBody (registration: Registration) (signedIn: string) =
    json [ "application", registration.Application; "accessToken", fieldOf "accessToken" signedIn; "refreshToken", fieldOf "refreshToken" signedIn ]

let private revokeGrant (registration: Registration) world body =
    answer configuration world (post registration RevokeGrantPath body)

let private valid (signedIn: string) (world: World) = accessTokenValid (fieldOf "accessToken" signedIn) world

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``the whole grant is revoked at GitHub and the exchange keeps nothing`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let world, response, audit = revokeGrant chrona world (revokeGrantBody chrona body)
    Assert.Equal(204, response.Status)
    Assert.Equal("", response.Body)
    Assert.Equal<string list>([ "revoke_grant"; "grant_revoked" ], [ audit.Operation; audit.Outcome ])
    Assert.Equal(Some "chrona-test", audit.Application)
    Assert.False(valid body world)
    // The next refresh is refused by GitHub itself, not by any list of ours.
    let refresh = json [ "application", "chrona-test"; "refreshToken", fieldOf "refreshToken" body ]
    let _, refused, _ = answer configuration world (post chrona RefreshPath refresh)
    Assert.Equal(encodeRefusal Refusal.RefreshRejected, refused.Body)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``GitHub is asked once, with the client credentials and the person's own token`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let before = world.Requests.Length
    let world, _, _ = revokeGrant chrona world (revokeGrantBody chrona body)
    let call = world.Requests |> List.skip before |> List.exactlyOne
    Assert.Equal("DELETE", call.Method)
    Assert.Equal($"https://api.github.com/applications/{fixtureClientId}/grant", call.Url)
    Assert.Contains(call.Headers, fun (k, v) -> k = "Authorization" && v.StartsWith "Basic ")
    Assert.Contains(fieldOf "accessToken" body, call.Body)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``another person's grant is untouched`` () =
    let world, hubotBody = signIn chrona hubot (initial epoch)
    let world, octocatBody = signIn chrona octocat world
    let world, response, _ = revokeGrant chrona world (revokeGrantBody chrona octocatBody)
    Assert.Equal(204, response.Status)
    Assert.False(valid octocatBody world)
    Assert.True(valid hubotBody world)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``it ends the person's sign-ins in every application sharing the App, which the disclosure says`` () =
    let world, atChrona = signIn chrona octocat (initial epoch)
    let world, atSumma = signIn summa octocat (world |> grantRead "echelon-data/summa" octocat)
    let world, response, _ = revokeGrant chrona world (revokeGrantBody chrona atChrona)
    Assert.Equal(204, response.Status)
    Assert.False(valid atChrona world)
    Assert.False(valid atSumma world)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a grant from another application is refused as grant_not_bound before GitHub is called`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let before = world.Requests.Length
    let world, response, audit = revokeGrant summa world (revokeGrantBody summa body)
    Assert.Equal(403, response.Status)
    Assert.Equal(encodeRefusal GrantNotBound, response.Body)
    Assert.Equal("grant_not_bound", audit.Outcome)
    Assert.Equal(before, world.Requests.Length)
    Assert.True(valid body world)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``an unbound, partial or tampered token pair is refused, even where 1.x tokens are accepted`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let access, refresh = fieldOf "accessToken" body, fieldOf "refreshToken" body
    let raw = refresh.Split('.') |> Array.last
    // The same token with its access tag altered.
    let tampered (token: string) =
        let parts = token.Split('.')
        parts[2] <- "x" + parts[2]
        String.Join(".", parts)

    let accepting = { configuration with UnboundGrants = Accept }

    let attempts =
        [ "no refresh token", json [ "application", "chrona-test"; "accessToken", access ]
          "a 1.x refresh token", json [ "application", "chrona-test"; "accessToken", access; "refreshToken", raw ]
          "a malformed binding", json [ "application", "chrona-test"; "accessToken", access; "refreshToken", "fgb2.only-two" ]
          "another access token", json [ "application", "chrona-test"; "accessToken", "ghu_sim_9999"; "refreshToken", refresh ]
          "a tampered access tag", json [ "application", "chrona-test"; "accessToken", access; "refreshToken", tampered refresh ]
          "a swapped provider token", json [ "application", "chrona-test"; "accessToken", access; "refreshToken", refresh.Replace(raw, "ghr_sim_0007") ] ]

    for configuration in [ configuration; accepting ] do
        for name, attempt in attempts do
            let after, response, _ = answer configuration world (post chrona RevokeGrantPath attempt)
            Assert.True((response.Status = 403 && response.Body = encodeRefusal GrantNotBound), $"{name}: {response.Status} {response.Body}")
            Assert.Equal(world.Requests.Length, after.Requests.Length)

    Assert.True(valid body world)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``a request from an unregistered origin or application is refused before anything else`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let wrongOrigin = { post chrona RevokeGrantPath (revokeGrantBody chrona body) with Headers = [ "Content-Type", "application/json"; "Origin", "https://attacker.example" ] }
    let _, response, _ = answer configuration world wrongOrigin
    Assert.Equal(encodeRefusal OriginNotAllowed, response.Body)
    let unknown = json [ "application", "nobody"; "accessToken", "a"; "refreshToken", "b" ]
    let _, response, _ = revokeGrant chrona world unknown
    Assert.Equal(encodeRefusal UnknownApplication, response.Body)
    let _, response, _ = revokeGrant chrona world "{}"
    Assert.Equal(encodeRefusal MalformedRequest, response.Body)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
[<Trait("Verifies", "FID-EXC-004")>]
let ``a provider outage is provider_unavailable, and nothing is claimed revoked`` () =
    let world, body = signIn chrona octocat (initial epoch)

    for outage in [ ApiDown; NetworkDown ] do
        let after, response, audit = revokeGrant chrona { world with Outage = outage } (revokeGrantBody chrona body)
        Assert.Equal(503, response.Status)
        Assert.Equal(encodeRefusal ProviderUnavailable, response.Body)
        Assert.Equal("provider_unavailable", audit.Outcome)
        Assert.True(valid body after)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``a grant GitHub cannot find is not reported as revoked`` () =
    let world, body = signIn chrona octocat (initial epoch)
    // The access token has expired: GitHub answers 404, which proves nothing
    // about the person's other tokens.
    let later = advance (accessLifetime + TimeSpan.FromMinutes 1.) world
    let _, response, _ = revokeGrant chrona later (revokeGrantBody chrona body)
    Assert.Equal(401, response.Status)
    Assert.Equal(encodeRefusal IdentityRevoked, response.Body)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``rejected client credentials are a configuration fault, not a revocation`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let _, response, _ = revokeGrant chrona { world with ClientSecret = "rotated-elsewhere" } (revokeGrantBody chrona body)
    Assert.Equal(500, response.Status)
    Assert.Equal(encodeRefusal ConfigurationUnavailable, response.Body)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``a provider that cannot revoke a grant is not asked to`` () =
    let github = GitHub.provider GitHub.githubDotCom
    let without = { github with Capabilities = github.Capabilities.Remove GrantRevocation }

    match Configuration.parse (ProviderCatalog.ofList [ without ]) ExchangeFixture.configurationDocument with
    | Error problems -> failwith (String.concat "; " problems)
    | Ok limited ->
        let world, body = signIn chrona octocat (initial epoch)
        let after, response, _ = answer limited world (post chrona RevokeGrantPath (revokeGrantBody chrona body))
        Assert.Equal(encodeRefusal ConfigurationUnavailable, response.Body)
        Assert.Equal(world.Requests.Length, after.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``the secret store being unavailable is a configuration fault`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let _, (response, _) = SimulatedHost.run false world (Service.handle configuration (post chrona RevokeGrantPath (revokeGrantBody chrona body)))
    Assert.Equal(encodeRefusal ConfigurationUnavailable, response.Body)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``only POST reaches the route, and a registered origin may preflight it`` () =
    let world, body = signIn chrona octocat (initial epoch)
    let get = { post chrona RevokeGrantPath (revokeGrantBody chrona body) with Method = "GET" }
    let _, response, _ = answer configuration world get
    Assert.Equal(405, response.Status)
    let preflight = { get with Method = "OPTIONS" }
    let _, response, _ = answer configuration world preflight
    Assert.Equal(204, response.Status)

// The provider's reading of GitHub's answers.

[<Theory>]
[<InlineData(404)>]
[<InlineData(422)>]
[<Trait("Verifies", "FID-SES-010")>]
let ``only a 204 confirms a grant revocation`` (status: int) =
    let read status = GitHub.readGrantRevocation (HttpOutcome.Responded { Status = status; Body = "" })
    Assert.Equal(Ok(), read 204)
    Assert.Equal(Error TokenRejected, read status)
    Assert.Equal(Error ClientCredentialsRejected, read 401)
    Assert.Equal(Error Unavailable, read 503)
    Assert.Equal(Error Unavailable, read 429)
    Assert.Equal(Error Unavailable, GitHub.readGrantRevocation (HttpOutcome.Failed TimedOut))
    Assert.True(match read 200 with Error(ContractViolation _) -> true | _ -> false)

// The client: local state first, then the exchange.

open Fides.Client
open Fides.Tests.FakeBrowser

let private clientSignedIn (retention: Retention) (answers: string -> string -> Async<HttpOutcome>) =
    let browser = Browser(epoch, fun path body -> if path = TokenPath then respond 200 (grantBody epoch 480. 260000. "a") else answers path body)
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn retention) |> ignore
    let pending = Codec.decodePending browser.Tab["fides.chrona-test.pending"] |> Option.get
    run (client.CompleteCallback [ "code", "c"; "state", pending.State ]) |> ignore
    browser, client

let private grantPosts (browser: Browser) = browser.Posted |> Seq.filter (fun (p, _) -> p = RevokeGrantPath) |> List.ofSeq

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``the client revokes the grant, clears every store and tells the other tabs`` () =
    let browser, client = clientSignedIn SessionScoped (fun _ _ -> respond 204 "")
    Assert.True(browser.Tab.ContainsKey "fides.chrona-test.session")
    Assert.Equal(RevokedAtProvider, run (client.SignOutEverywhere()))
    Assert.Empty browser.Tab
    Assert.Empty browser.Device
    Assert.Equal<string list>([ "fides:chrona-test:signed_in"; "fides:chrona-test:signed_out" ], List.ofSeq browser.Broadcasts)
    Assert.Equal("signed_out", SessionState.code (client.State()))
    Assert.Equal(Error TokenUnavailable.NoToken, run (client.TokenProvider()))
    let _, body = Assert.Single(grantPosts browser)
    Assert.Equal(Some "ghu_fake_a", field "accessToken" body)
    Assert.Equal(Some "ghr_fake_a", field "refreshToken" body)
    Assert.Equal(Some "chrona-test", field "application" body)
    // The ordinary sign-out is not called as well.
    Assert.DoesNotContain(browser.Posted, fun (p, _) -> p = RevokePath)

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``a sibling tab told of it ends its own session`` () =
    let browser, client = clientSignedIn SessionScoped (fun _ _ -> respond 204 "")
    let sibling = FidesClient.create configuration catalog browser.Ports
    run (sibling.Restore()) |> ignore
    Assert.Equal("signed_in", SessionState.code (sibling.State()))
    run (client.SignOutEverywhere()) |> ignore
    run (sibling.Receive(FidesClient.message configuration "signed_out"))
    Assert.Equal("signed_out", SessionState.code (sibling.State()))

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
[<Trait("Verifies", "FID-TB-005")>]
let ``during a provider outage local state is cleared and the revocation is reported unconfirmed`` () =
    let browser, client = clientSignedIn SessionScoped (fun _ _ -> respond 503 (encodeRefusal Refusal.ProviderUnavailable))
    Assert.Equal(RevocationFailed "provider_unavailable", run (client.SignOutEverywhere()))
    Assert.Empty browser.Tab
    Assert.Equal("signed_out", SessionState.code (client.State()))
    Assert.Contains("fides:chrona-test:signed_out", browser.Broadcasts)

    let browser, client = clientSignedIn SessionScoped (fun _ _ -> async { return HttpOutcome.Failed TransportFailure.Unreachable })
    Assert.Equal(RevocationFailed "provider_unavailable", run (client.SignOutEverywhere()))
    Assert.Empty browser.Tab

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``a refusal is reported by its code, and local state is still cleared`` () =
    let browser, client = clientSignedIn SessionScoped (fun _ _ -> respond 403 (encodeRefusal Refusal.GrantNotBound))
    Assert.Equal(RevocationFailed "grant_not_bound", run (client.SignOutEverywhere()))
    Assert.Empty browser.Tab
    Assert.Equal("signed_out", SessionState.code (client.State()))

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``with no session nothing is asked of the exchange`` () =
    let browser = Browser(epoch, noExchange)
    let client = FidesClient.create configuration catalog browser.Ports
    Assert.Equal(NothingToRevoke, run (client.SignOutEverywhere()))
    Assert.Empty browser.Posted

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``an expired access token is refreshed first, so GitHub can identify the grant`` () =
    let refreshed = grantBody epoch 480. 260000. "b"

    let browser, client =
        clientSignedIn SessionScoped (fun path _ -> if path = RefreshPath then respond 200 refreshed else respond 204 "")

    browser.Now <- epoch.AddMinutes 600.
    Assert.Equal(RevokedAtProvider, run (client.SignOutEverywhere()))
    Assert.Equal<string list>([ TokenPath; RefreshPath; RevokeGrantPath ], browser.Posted |> Seq.map fst |> List.ofSeq)
    let _, body = Assert.Single(grantPosts browser)
    Assert.Equal(Some "ghu_fake_b", field "accessToken" body)
    Assert.Equal(Some "ghr_fake_b", field "refreshToken" body)
    Assert.Empty browser.Tab

[<Fact>]
[<Trait("Verifies", "FID-SES-010")>]
let ``when no token can be had the session still ends locally and the revocation is unconfirmed`` () =
    let browser, client = clientSignedIn SessionScoped (fun path _ -> if path = RefreshPath then async { return HttpOutcome.Failed TransportFailure.Unreachable } else respond 204 "")
    browser.Now <- epoch.AddMinutes 600.
    Assert.Equal(RevocationFailed "provider_unavailable", run (client.SignOutEverywhere()))
    Assert.Empty browser.Tab
    Assert.Equal("signed_out", SessionState.code (client.State()))
    Assert.Empty(grantPosts browser)
