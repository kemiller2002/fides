/// WI-0037: the client's side of the tenant model, end to end with the
/// exchange and simulated GitHub. Switching organization asks the exchange,
/// clears what the previous organization left (FID-ORG-003), and a client
/// holds a view of its tenancy, never an authority over it (FID-ORG-007).
module Fides.Tests.TenantClientTests

open System
open System.Collections.Generic
open Xunit
open Fides
open Fides.Client
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser
open Fides.Acceptance.TenantWorld
open Fides.Tests.TenantFixture

type private Scene(world: World) =
    member val GitHub = world with get, set

let private exchangeOver (scene: Scene) (path: string) (body: string) =
    async {
        let request: Service.HostRequest =
            { Method = "POST"
              Path = path
              Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
              Body = body }

        let next, (response: Service.HostResponse, _) = SimulatedHost.run true scene.GitHub (Service.handle TenantWorld.configuration request)
        scene.GitHub <- next
        return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
    }

let private signInAs (user: User) (retention: Retention) (browser: Browser) (scene: Scene) (client: FidesClient) =
    run (client.SignIn retention) |> ignore
    let url = Uri(Seq.last browser.Navigations)
    let query = url.Query.TrimStart('?').Split('&') |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1]) |> Map.ofArray
    let next, code = authorize user query["redirect_uri"] query["code_challenge"] scene.GitHub
    scene.GitHub <- next

    match run (client.CompleteCallback [ "code", code; "state", query["state"] ]) with
    | CompletedSignIn _ -> ()
    | other -> failwith $"sign-in failed: {CallbackOutcome.code other}"

/// A person signed in through the exchange, with a recorder of the active
/// organization the client announced.
let private signedIn (world: World) (retention: Retention) =
    let scene = Scene world
    let browser = Browser(epoch, exchangeOver scene)
    let client = FidesClient.create FakeBrowser.configuration catalog browser.Ports
    let announced = List<string option>()
    client.OnOrganizationChanged(fun key -> announced.Add(key |> Option.map OrganizationKey.value))
    signInAs octocat retention browser scene client
    scene, browser, client, announced

let private both = github |> join acme octocat |> join globex octocat
let private posts (browser: Browser) path = browser.Posted |> Seq.filter (fun (p, _) -> p = path) |> Seq.length
let private active (client: FidesClient) = client.Tenancy() |> Option.bind activeLogin
let private logins (client: FidesClient) = client.Tenancy() |> Option.map organizationsOf |> Option.defaultValue []

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``a signed-in person sees their organizations and, with two, none active`` () =
    let _, _, client, announced = signedIn both MemoryOnly
    Assert.Equal<string list>([ "acme"; "globex" ], logins client)
    Assert.Equal(None, active client)
    Assert.Empty announced

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``switching to a member organization asks the exchange, clears the old one first and activates the new`` () =
    let scene, browser, client, announced = signedIn both MemoryOnly
    let acmeKey = key acme
    let globexKey = key globex

    match run (client.SwitchOrganization acmeKey) with
    | Switched view -> Assert.Equal(Some "acme", activeLogin view)
    | other -> failwith $"{other}"

    Assert.Equal<string option list>([ Some(OrganizationKey.value acmeKey) ], List.ofSeq announced)
    // Moving on to globex: acme is announced gone before globex is announced.
    match run (client.SwitchOrganization globexKey) with
    | Switched view -> Assert.Equal<string list>([ "globex/data" ], view.Active.Value.Tenant.Repositories |> List.map RepositoryName.value)
    | other -> failwith $"{other}"

    Assert.Equal<string option list>(
        [ Some(OrganizationKey.value acmeKey); None; Some(OrganizationKey.value globexKey) ],
        List.ofSeq announced
    )

    Assert.Equal(Some "globex", active client)
    Assert.Equal(2, posts browser Protocol.SwitchPath)
    // The switch carried the session's bound refresh token, so the exchange
    // could tell the access token is this application's.
    let _, body = browser.Posted |> Seq.filter (fun (p, _) -> p = Protocol.SwitchPath) |> Seq.last
    Assert.Contains("\"refreshToken\":\"fgb1.", body)
    Assert.Empty(repositoryRequests scene.GitHub)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a switch to an organization the person is not in is refused with no request, and the previous organization is gone`` () =
    let scene, browser, client, announced = signedIn (github |> join acme octocat) MemoryOnly
    Assert.Equal(Some "acme", active client)
    let before = scene.GitHub.Requests.Length

    Assert.Equal(NotPermitted, run (client.SwitchOrganization(key globex)))
    Assert.Equal(NotPermitted, run (client.SwitchOrganization(key initech)))
    // Not even the exchange was asked, and no repository of anyone's.
    Assert.Equal(0, posts browser Protocol.SwitchPath)
    Assert.Equal(before, scene.GitHub.Requests.Length)
    // acme's context is gone from the view, and the application was told.
    Assert.Equal(None, active client)
    // Signing in announced acme; the refused switch announced it gone.
    Assert.Equal<string option list>([ Some(OrganizationKey.value (key acme)); None ], List.ofSeq announced)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a stale list is no authority: leaving an organization elsewhere makes the exchange deny the switch`` () =
    let scene, browser, client, announced = signedIn both MemoryOnly
    scene.GitHub <- scene.GitHub |> leave globex octocat
    Assert.Contains(logins client, (=) "globex")

    match run (client.SwitchOrganization(key globex)) with
    | SwitchDenied refusal -> Assert.Equal(Protocol.OrganizationAccessDenied, refusal)
    | other -> failwith $"{other}"

    Assert.Equal(1, posts browser Protocol.SwitchPath)
    Assert.Equal(None, active client)
    Assert.Empty(repositoryRequests scene.GitHub)
    Assert.Equal<string option list>([], List.ofSeq announced)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``a refresh after the membership ended revokes the session and tells the application`` () =
    let scene, browser, client, announced = signedIn (github |> join acme octocat) MemoryOnly
    Assert.Equal(Some "acme", active client)
    scene.GitHub <- scene.GitHub |> leave acme octocat |> advance (TimeSpan.FromHours 8.)
    browser.Now <- epoch.AddHours 8.

    Assert.Equal(Error TokenUnavailable.Revoked, run (client.TokenProvider()))
    Assert.Equal("revoked", SessionState.code (client.State()))
    Assert.Equal(None, client.Tenancy())
    Assert.Equal<string option list>([ Some(OrganizationKey.value (key acme)); None ], List.ofSeq announced)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``a refresh that ends only the active membership keeps the session with no active organization`` () =
    let scene, browser, client, announced = signedIn both MemoryOnly
    run (client.SwitchOrganization(key acme)) |> ignore
    scene.GitHub <- scene.GitHub |> leave acme octocat |> advance (TimeSpan.FromHours 8.)
    browser.Now <- epoch.AddHours 8.

    Assert.True(Result.isOk (run (client.TokenProvider())))
    Assert.Equal(None, active client)
    Assert.Equal<string list>([ "globex" ], logins client)
    Assert.Equal(None, List.last (List.ofSeq announced))

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a refresh presents the exchange's own context, and a tampered stored context ends the session`` () =
    let scene, browser, client, _ = signedIn both SessionScoped
    run (client.SwitchOrganization(key acme)) |> ignore
    scene.GitHub <- advance (TimeSpan.FromHours 8.) scene.GitHub
    browser.Now <- epoch.AddHours 8.
    Assert.True(Result.isOk (run (client.TokenProvider())))
    let _, refresh = browser.Posted |> Seq.filter (fun (p, _) -> p = Protocol.RefreshPath) |> Seq.last
    Assert.Contains("\"tenantContext\":{\"organization\":\"github-org:9919\"", refresh)
    Assert.Equal(Some "acme", active client)

    // Someone edits the stored session to claim globex while keeping acme's proof.
    let stored = browser.Tab["fides.chrona-test.session"]
    let forged = stored.Replace("\"active\":{\"organization\":\"github-org:9919\"", "\"active\":{\"organization\":\"github-org:7788\"")
    Assert.NotEqual<string>(stored, forged)
    browser.Tab["fides.chrona-test.session"] <- forged
    let restarted = FidesClient.create FakeBrowser.configuration catalog browser.Ports
    run (restarted.Restore()) |> ignore
    scene.GitHub <- advance (TimeSpan.FromHours 8.) scene.GitHub
    browser.Now <- epoch.AddHours 16.

    Assert.Equal(Error TokenUnavailable.Revoked, run (restarted.TokenProvider()))
    Assert.Equal(None, restarted.Tenancy())

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a stored tenancy that does not read is no session`` () =
    let _, browser, _, _ = signedIn both SessionScoped
    let stored = browser.Tab["fides.chrona-test.session"]
    browser.Tab["fides.chrona-test.session"] <- stored.Replace("\"memberships\":[", "\"memberships\":[{\"organization\":\"acme\",\"login\":\"x\"},")
    let restarted = FidesClient.create FakeBrowser.configuration catalog browser.Ports
    Assert.Equal("signed_out", SessionState.code (run (restarted.Restore())))

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``a sibling tab adopts the new organization from the store, never a token, and sign-out clears it`` () =
    let consent = PersistenceConsent.givenAfter "keep me signed in" |> Result.toOption |> Option.get
    let scene, browser, client, _ = signedIn both (Persistent consent)
    let sibling = FidesClient.create FakeBrowser.configuration catalog browser.Ports
    let siblingAnnounced = List<string option>()
    sibling.OnOrganizationChanged(fun key -> siblingAnnounced.Add(key |> Option.map OrganizationKey.value))
    run (sibling.Restore()) |> ignore
    Assert.Equal(None, active sibling)

    run (client.SwitchOrganization(key globex)) |> ignore
    Assert.Contains(FidesClient.message FakeBrowser.configuration "organization", browser.Broadcasts)
    run (sibling.Receive(FidesClient.message FakeBrowser.configuration "organization"))
    Assert.Equal(Some "globex", active sibling)
    Assert.Equal<string option list>([ Some(OrganizationKey.value (key globex)) ], List.ofSeq siblingAnnounced)

    run (client.SignOut()) |> ignore
    Assert.Equal(None, client.Tenancy())
    Assert.Equal(None, active client)
