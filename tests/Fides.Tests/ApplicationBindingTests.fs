/// WI-0025: the application-bound exchange. A provider client per application
/// (FID-DATA-006), refresh and revocation bound to the issuing application
/// (FID-AUZ-009), the required repository re-checked on refresh (FID-AUZ-008)
/// and repository checks made with the user's token only (FID-DATA-008).
module Fides.Tests.ApplicationBindingTests

open System
open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios

let private summaClientId = "Iv23summaclientid"

let private application (id: string) (origin: string) (extra: string) =
    "{\"id\":\"" + id + "\",\"provider\":\"github\",\"origins\":[\"" + origin + "\"],\"redirectUris\":[\"" + origin + "/auth/callback\"]" + extra + "}"

let private client (name: string) (provider: string) (clientId: string) =
    "\"" + name + "\":{\"provider\":\"" + provider + "\",\"clientId\":\"" + clientId + "\",\"clientSecret\":\"ref-" + name + "\"}"

let private document (head: string) (clients: string list) (applications: string list) =
    "{\"bindingKey\":\"" + fixtureBindingKeyReference + "\"," + head + "\"clients\":{" + String.concat "," clients + "},\"applications\":[" + String.concat "," applications + "]}"

/// Chrona and Summa, each with its own GitHub App (two provider clients).
let private twoClients (unbound: string) =
    document ("\"unboundGrants\":\"" + unbound + "\",")
        [ client "chrona" "github" fixtureClientId; client "summa" "github" summaClientId ]
        [ application "chrona-test" "https://chrona.example" ",\"client\":\"chrona\""
          application "summa-test" "https://summa.example" ",\"client\":\"summa\",\"requiredRepository\":\"echelon-data/summa\"" ]

let private parse document = Configuration.parse ExchangeFixture.catalog document

let private parsed document =
    match parse document with
    | Ok configuration -> configuration
    | Error problems -> failwith (String.concat "; " problems)

let private problems document =
    match parse document with
    | Ok _ -> []
    | Error problems -> problems

let private post (origin: string) path body : Service.HostRequest =
    { Method = "POST"; Path = path; Headers = [ "Content-Type", "application/json"; "Origin", origin ]; Body = body }

let private answer configuration world request =
    SimulatedHost.run true world (Service.handle configuration request)

let private json (pairs: (string * string) list) =
    JsonWrite.render (JsonWrite.Object(pairs |> List.map (fun (k, v) -> k, JsonWrite.String v)))

let private refreshBody (application: string) (token: string) =
    json [ "application", application; "refreshToken", token ]

let private signIn configuration (registration: Registration) (world: World) =
    let world, context = signedInAtGitHub registration octocat world
    let world, (response, _) =
        answer configuration world (post registration.Origins.Head TokenPath (tokenBody registration context.Code verifier registration.RedirectUris.Head))
    Assert.Equal(200, response.Status)
    world, response.Body

let private fieldOf name body = field name body |> Option.get

let private credentials secret clientId = { ClientId = clientId; ClientSecret = Secret.create<SecretKind.ClientSecret> secret }

let private bindingKeys (current: string) (previous: string option) : GrantBinding.BindingKeys =
    { Current = Secret.create current; Previous = previous |> Option.map Secret.create }

let private grant: TokenGrant =
    { AccessToken = Secret.create "ghu_sim_0001"
      AccessTokenExpiresAt = epoch.AddHours 8.
      RefreshToken = Secret.create "ghr_sim_0001"
      RefreshTokenExpiresAt = epoch.AddDays 180. }

// ---------------------------------------------------------------------------
// FID-DATA-006: a provider client per application or isolation domain.

[<Fact>]
[<Trait("Verifies", "FID-DATA-006")>]
let ``each application is configured with its own provider client, and the legacy form is one shared domain`` () =
    let configuration = parsed (twoClients "refuse")
    let chronaApp = configuration.Applications[ApplicationId "chrona-test"]
    let summaApp = configuration.Applications[ApplicationId "summa-test"]
    Assert.Equal(fixtureClientId, configuration.Clients[chronaApp.Client].ClientId)
    Assert.Equal(summaClientId, configuration.Clients[summaApp.Client].ClientId)
    Assert.NotEqual<string>(chronaApp.IsolationDomain, summaApp.IsolationDomain)
    Assert.Equal(Refuse, configuration.UnboundGrants)
    // The deployed form (one `providers` entry, DF-FIDES-2026-0016): every
    // application uses the provider's client and is one isolation domain.
    let legacy = ExchangeFixture.configuration
    Assert.All(legacy.Applications.Values, fun a -> Assert.Equal("github", a.Client); Assert.Equal("github", a.IsolationDomain))

[<Fact>]
[<Trait("Verifies", "FID-DATA-006")>]
let ``application A's sign-in and refresh use A's client and no other`` () =
    let configuration = parsed (twoClients "refuse")
    let world, body = signIn configuration chrona (initial epoch)
    let world, (refreshed, _) = answer configuration world (post "https://chrona.example" RefreshPath (refreshBody "chrona-test" (fieldOf "refreshToken" body)))
    Assert.Equal(200, refreshed.Status)
    Assert.All(world.Requests |> List.filter (fun r -> r.Url.Contains "/login/oauth/"), fun r -> Assert.Contains($"client_id={fixtureClientId}", r.Body))
    Assert.DoesNotContain(world.Requests, fun r -> r.Body.Contains summaClientId || r.Url.Contains summaClientId)

[<Fact>]
[<Trait("Verifies", "FID-DATA-006")>]
let ``a configuration that maps two isolation domains to one client is refused`` () =
    let shared domainA domainB =
        document "" [ client "github" "github" "Iv23x" ]
            [ application "a" "https://a.example" (",\"isolationDomain\":\"" + domainA + "\"")
              application "b" "https://b.example" (",\"isolationDomain\":\"" + domainB + "\"") ]
    Assert.Empty(problems (shared "echelon" "echelon"))
    Assert.Contains(problems (shared "chrona" "summa"), fun p -> p.Contains "one client serves one isolation domain")
    // The same App under two client names is still one client.
    let aliased =
        document "" [ client "one" "github" "Iv23x"; client "two" "github" "Iv23x" ]
            [ application "a" "https://a.example" ",\"client\":\"one\""
              application "b" "https://b.example" ",\"client\":\"two\"" ]
    Assert.Contains(problems aliased, fun p -> p.Contains "one client serves one isolation domain")

[<Fact>]
[<Trait("Verifies", "FID-DATA-006")>]
let ``an unknown client, a client of another provider and an unknown unbound-grant policy are refused`` () =
    let withClient name =
        document "" [ client "gitlab-app" "gitlab" "x" ] [ application "a" "https://a.example" (",\"client\":\"" + name + "\"") ]
    Assert.Contains(problems (withClient "missing"), fun p -> p.Contains "client 'missing' is not configured")
    Assert.Contains(problems (withClient "gitlab-app"), fun p -> p.Contains "is not a 'github' client")
    Assert.Contains(problems ((twoClients "refuse").Replace("\"refuse\"", "\"sometimes\"")), fun p -> p.Contains "unboundGrants")

// ---------------------------------------------------------------------------
// FID-AUZ-009: refresh and revocation bound to the issuing application.

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a bound grant verifies only for the application and client that issued it`` () =
    let chronaCredentials = credentials "secret-a" fixtureClientId
    let keys = bindingKeys "binding-key-a-0123456789-0123456789" None
    let bound = GrantBinding.bind keys chronaCredentials (ApplicationId "chrona-test") grant
    let token = Secret.reveal bound.RefreshToken
    Assert.StartsWith("fgb2.", token)
    Assert.EndsWith(".ghr_sim_0001", token)
    let refreshable = GrantBinding.refreshable Refuse keys
    Assert.Equal(Some(Secret.create<SecretKind.RefreshToken> "ghr_sim_0001"), refreshable chronaCredentials (ApplicationId "chrona-test") token)
    // Another application on the same shared client, or another client.
    Assert.Equal(None, refreshable chronaCredentials (ApplicationId "summa-test") token)
    Assert.Equal(None, refreshable (credentials "secret-b" summaClientId) (ApplicationId "chrona-test") token)
    // The client secret is not part of the binding (WI-0051): rotating it keeps the grant valid.
    Assert.Equal(Some(Secret.create<SecretKind.RefreshToken> "ghr_sim_0001"), refreshable (credentials "secret-rotated" fixtureClientId) (ApplicationId "chrona-test") token)
    // A tampered or swapped provider token, a malformed or a bare 1.x token.
    Assert.Equal(None, refreshable chronaCredentials (ApplicationId "chrona-test") (token.Replace("ghr_sim_0001", "ghr_sim_0002")))
    Assert.Equal(None, refreshable chronaCredentials (ApplicationId "chrona-test") "fgb2.only-two")
    Assert.Equal(None, refreshable chronaCredentials (ApplicationId "chrona-test") "ghr_sim_0001")
    Assert.True((GrantBinding.refreshable Accept keys chronaCredentials (ApplicationId "chrona-test") "ghr_sim_0001").IsSome)
    // Revocation: the access tag covers exactly the issued access token.
    let revocable = GrantBinding.revocable Refuse keys chronaCredentials
    Assert.True(revocable (ApplicationId "chrona-test") "ghu_sim_0001" (Some token))
    Assert.False(revocable (ApplicationId "chrona-test") "ghu_sim_0009" (Some token))
    Assert.False(revocable (ApplicationId "summa-test") "ghu_sim_0001" (Some token))
    Assert.False(revocable (ApplicationId "chrona-test") "ghu_sim_0001" None)
    Assert.True(GrantBinding.revocable Accept keys chronaCredentials (ApplicationId "chrona-test") "ghu_sim_0001" None)
    Assert.False(GrantBinding.revocable Accept keys chronaCredentials (ApplicationId "chrona-test") "ghu_sim_0001" (Some "fgb2.x"))

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
[<Trait("Verifies", "FID-DATA-006")>]
let ``application A's token is refused through B's client and B's registration, before GitHub is called`` () =
    let configuration = parsed (twoClients "accept")
    let world, body = signIn configuration chrona (initial epoch)
    let before = world.Requests.Length
    let token = fieldOf "refreshToken" body
    let world, (refresh, _) = answer configuration world (post "https://summa.example" RefreshPath (refreshBody "summa-test" token))
    Assert.Equal(encodeRefusal RefreshRejected, refresh.Body)
    let revoke = json [ "application", "summa-test"; "accessToken", fieldOf "accessToken" body; "refreshToken", token ]
    let world, (revoked, _) = answer configuration world (post "https://summa.example" RevokePath revoke)
    Assert.Equal(403, revoked.Status)
    Assert.Equal(encodeRefusal GrantNotBound, revoked.Body)
    Assert.Equal(before, world.Requests.Length)
    Assert.True(accessTokenValid (fieldOf "accessToken" body) world)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``under accept a 1.x refresh token upgrades to a bound one; under refuse it is refused`` () =
    let legacy (body: string) = (fieldOf "refreshToken" body).Split('.') |> Array.last
    let accepting = parsed (twoClients "accept")
    let world, body = signIn accepting chrona (initial epoch)
    let _, (upgraded, _) = answer accepting world (post "https://chrona.example" RefreshPath (refreshBody "chrona-test" (legacy body)))
    Assert.Equal(200, upgraded.Status)
    Assert.StartsWith("fgb2.", fieldOf "refreshToken" upgraded.Body)
    let refusing = parsed (twoClients "refuse")
    let world, body = signIn refusing chrona (initial epoch)
    let before = world.Requests.Length
    let world, (refused, _) = answer refusing world (post "https://chrona.example" RefreshPath (refreshBody "chrona-test" (legacy body)))
    Assert.Equal(encodeRefusal RefreshRejected, refused.Body)
    let unboundRevoke = json [ "application", "chrona-test"; "accessToken", fieldOf "accessToken" body ]
    let world, (revoke, _) = answer refusing world (post "https://chrona.example" RevokePath unboundRevoke)
    Assert.Equal(encodeRefusal GrantNotBound, revoke.Body)
    Assert.Equal(before, world.Requests.Length)

// ---------------------------------------------------------------------------
// FID-AUZ-008: the required repository is re-checked on every refresh.

let private summaSignedIn () =
    let configuration = parsed (twoClients "refuse")
    let summaWorld = { initial epoch with ClientId = summaClientId } |> grantRead "echelon-data/summa" octocat
    let world, body = signIn configuration summa summaWorld
    configuration, world, body

[<Fact>]
[<Trait("Verifies", "FID-AUZ-008")>]
let ``a refresh with repository access keeps the session`` () =
    let configuration, world, body = summaSignedIn ()
    let world, (response, _) = answer configuration world (post "https://summa.example" RefreshPath (refreshBody "summa-test" (fieldOf "refreshToken" body)))
    Assert.Equal(200, response.Status)
    Assert.True(accessTokenValid (fieldOf "accessToken" response.Body) world)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-008")>]
let ``access removed between sign-in and refresh: repository_access_denied and the new token revoked`` () =
    let configuration, world, body = summaSignedIn ()
    let world = { world with Readable = Set.empty }
    let world, (response, _) = answer configuration world (post "https://summa.example" RefreshPath (refreshBody "summa-test" (fieldOf "refreshToken" body)))
    Assert.Equal(403, response.Status)
    Assert.Equal(encodeRefusal Refusal.RepositoryAccessDenied, response.Body)
    Assert.True(world.AccessTokens |> Map.forall (fun _ r -> r.Revoked), "every token of the grant is revoked")
    // The client ends the session on that answer.
    let session: Fides.Client.Session =
        { Grant = grant
          Identity = { Provider = GitHub.id; Subject = "583231"; Login = "octocat"; Name = None; AuthenticatedAt = None }
          Retention = Fides.Client.MemoryOnly; Tenancy = None }
    let outcome = Fides.Client.Tokens.refreshed epoch session (HttpOutcome.Responded { Status = 403; Body = response.Body })
    Assert.Equal(Fides.Client.Tokens.Rejected, outcome)

// ---------------------------------------------------------------------------
// FID-DATA-008: repository checks use the user's token only.

[<Fact>]
[<Trait("Verifies", "FID-DATA-008")>]
let ``the required-repository request carries the user's bearer token and no client credentials`` () =
    let configuration, world, body = summaSignedIn ()
    let world, _ = answer configuration world (post "https://summa.example" RefreshPath (refreshBody "summa-test" (fieldOf "refreshToken" body)))
    let credentialed (r: SimRequest) =
        r.Body.Contains "client_secret" || r.Headers |> List.exists (fun (_, v) -> v.StartsWith "Basic ")
    let repositoryChecks = world.Requests |> List.filter (fun r -> r.Url.Contains "/repos/")
    Assert.Equal(2, repositoryChecks.Length)
    Assert.All(repositoryChecks, fun r ->
        Assert.Contains(r.Headers, fun (k, v) -> k = "Authorization" && v.StartsWith "Bearer ghu_sim_")
        Assert.False(credentialed r))
    // Only the token endpoint (code and refresh) and revocation carry them.
    Assert.All(world.Requests |> List.filter credentialed, fun r ->
        Assert.True(r.Url.EndsWith "/login/oauth/access_token" || r.Url.EndsWith "/token"))
