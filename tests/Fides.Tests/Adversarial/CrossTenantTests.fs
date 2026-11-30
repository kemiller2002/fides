/// FID-TEST-006: cross-tenant tests. A principal of one organization cannot
/// read, write, list or learn the existence of another organization's data
/// through any path Fides provides: the exchange (sign-in, refresh, switch,
/// revocation), the client's tenant view, and Arca with a Fides token. GitHub's
/// repository permission is the enforcement point and the simulator is its
/// model: what is proved here is that Fides never widens what GitHub allows and
/// never reveals what it hides. That GitHub itself refuses tenant A's token on
/// tenant B's repository, with two real installations, is the live remainder
/// (WI-0055).
module Fides.Tests.Adversarial.CrossTenantTests

open System
open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Acceptance.TenantWorld
open Fides.Tests.Adversarial
open Fides.Tests.Adversarial.Generators
open Fides.Tests.Adversarial.ArcaHarness
open Fides.Tests.Adversarial.Support
open Fides.Tests.TenantFixture

let private chronaOrigin = Some "https://chrona.example"
let private answerT world request = answerIn TenantWorld.configuration world request

/// acme holds octocat, globex holds hubot; each can read its own repositories
/// at GitHub and nobody else's.
let private split =
    github
    |> join acme octocat
    |> join globex hubot
    |> grantRead "acme/data" octocat
    |> grantRead "acme/admin" octocat
    |> grantRead "globex/data" hubot

let private repositories = Map.ofList [ "acme/data", "{\"tenant\":\"acme\"}"; "acme/admin", "{}"; "globex/data", "{\"tenant\":\"globex\"}" ]

let private contents () =
    repositories |> Map.map (fun _ body -> Map.ofList [ "chrona/records/a.json", body ])

let private seeded () =
    let site = Github(split)
    site.Contents <- contents ()
    site

let private text (value: 'a) = sprintf "%A" value

// ---------------------------------------------------------------------------
// Through Arca: the data path.

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
let ``each tenant's principal reads and writes its own repository through Arca`` () =
    for user, repository, expected in [ octocat, "acme/data", "{\"tenant\":\"acme\"}"; hubot, "globex/data", "{\"tenant\":\"globex\"}" ] do
        let site = seeded ()
        let _, client = signedIn site user
        let storage = storage site (Fides.Arca.TokenBridge.ofClient client) repository

        match storage.Read (namespaceAt repository) (relativePath "records/a.json") |> Async.RunSynchronously with
        | Ok(Arca.ReadOutcome.Found found) -> Assert.Equal(expected, found.Content)
        | other -> failwith $"{user.Login} could not read {repository}: {text other}"

        Assert.True(Result.isOk (storage.Commit(writeOperation (namespaceAt repository)) |> Async.RunSynchronously))

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
[<Trait("Verifies", "FID-DATA-004")>]
let ``a tenant's token reads, writes and lists nothing in another tenant's repository, and the refusal reveals nothing`` () =
    for user, own, other in [ octocat, "acme/data", "globex/data"; hubot, "globex/data", "acme/data"; octocat, "acme/data", "acme/hidden" ] do
        let site = seeded ()
        let _, client = signedIn site user
        let tokens = Fides.Arca.TokenBridge.ofClient client
        let attempt (repository: string) =
            let storage = storage site tokens repository
            let ns = namespaceAt repository
            let mutations = site.Mutations.Length
            let read = storage.Read ns (relativePath "records/a.json") |> Async.RunSynchronously
            let list = storage.List ns (relativePath "records") |> Async.RunSynchronously
            let write = storage.Commit(writeOperation ns) |> Async.RunSynchronously
            read, list, write, site.Mutations.Length - mutations

        let readOther, listOther, writeOther, mutated = attempt other
        let readAbsent, listAbsent, writeAbsent, _ = attempt "acme/never-created"

        Assert.True(Result.isError readOther, $"{user.Login} read {other}: {text readOther}")
        Assert.True(Result.isError listOther, $"{user.Login} listed {other}: {text listOther}")
        Assert.True(Result.isError writeOther, $"{user.Login} wrote {other}: {text writeOther}")
        Assert.Equal(0, mutated)

        match writeOther with
        | Error(Arca.StorageFailure.ProviderFailed(code, false, _)) -> Assert.Equal("AEGIS.GITHUB.REPOSITORY_NOT_FOUND", code)
        | failure -> failwith $"expected repository_not_found, got {text failure}"

        // Another tenant's repository and one that does not exist fail the same
        // way, so the refusal does not tell the principal which it is.
        let name (value: string) = value.Replace(other, "<repo>").Replace("acme/never-created", "<repo>")
        Assert.Equal(name (text (readOther, listOther, writeOther)), name (text (readAbsent, listAbsent, writeAbsent)))

        for secret in [ "tenant"; "globex"; "acme" ] @ site.IssuedTokens do
            Assert.DoesNotContain($"\"{secret}\"", text (readOther, listOther, writeOther))

        // And the principal's own repository is untouched by the attempts.
        Assert.True(Result.isOk (attempt own |> fun (r, _, _, _) -> r))

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
[<Trait("Verifies", "FID-DATA-002")>]
let ``the refusal is GitHub's, not Fides's: the same token is refused by GitHub's repository API directly, with one answer for forbidden and missing`` () =
    let site = seeded ()
    let _, client = signedIn site octocat
    let token = Secret.reveal (Fides.Tests.FakeBrowser.run (client.TokenProvider()) |> Result.defaultWith (fun e -> failwith $"{e}"))

    let get (repository: string) (bearer: string option) =
        let request: SimRequest =
            { Method = "GET"
              Url = $"https://api.github.com/repos/{repository}"
              Headers = bearer |> Option.map (fun t -> [ "Authorization", "Bearer " + t ]) |> Option.defaultValue []
              Body = "" }

        let next, outcome = handle site.World request
        site.World <- next
        outcome

    Assert.Equal(Responded(200, (match get "acme/data" (Some token) with Responded(_, body) -> body | _ -> "")), get "acme/data" (Some token))
    // Another tenant's repository, and one that does not exist: the same 404, the same body.
    let forbidden = get "globex/data" (Some token)
    Assert.Equal(forbidden, get "globex/does-not-exist" (Some token))
    Assert.Equal(Responded(404, "{\"message\":\"Not Found\"}"), forbidden)
    // No token, or one GitHub did not issue: 401, never a hint about the repository.
    Assert.Equal(Responded(401, "{\"message\":\"Bad credentials\"}"), get "globex/data" None)
    Assert.Equal(Responded(401, "{\"message\":\"Bad credentials\"}"), get "globex/data" (Some "ghu_forged"))

// ---------------------------------------------------------------------------
// Through the exchange: nothing of another tenant is disclosed or reachable.

let private signedInBody (user: User) (world: World) =
    let world, response = signIn user world
    Assert.Equal(200, response.Status)
    world, response.Body

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a sign-in discloses only the person's own organizations and repositories`` () =
    let _, acmeBody = signedInBody octocat split
    let _, globexBody = signedInBody hubot split

    for fragment in [ "globex"; "7788"; "globex/data" ] do
        Assert.DoesNotContain(fragment, acmeBody)

    for fragment in [ "acme"; "9919"; "acme/data"; "acme/admin"; "initech"; "4242" ] do
        Assert.DoesNotContain(fragment, globexBody)

    Assert.Equal<string list>([ "acme" ], organizationsOf (tenancyOf acmeBody))
    Assert.Equal<string list>([ "acme/data"; "acme/admin" ], (tenancyOf acmeBody).Active.Value.Tenant.Repositories |> List.map RepositoryName.value)
    Assert.Equal<string list>([ "globex/data" ], (tenancyOf globexBody).Active.Value.Tenant.Repositories |> List.map RepositoryName.value)

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a switch to another tenant, to an unconfigured organization or to one that does not exist is one and the same refusal`` () =
    let world, body = signedInBody octocat split
    let attempts =
        [ "another tenant", OrganizationKey.value (key globex)
          "an existing organization the operator did not configure", OrganizationKey.value (key initech)
          "an organization that does not exist", "github-org:1" ]
        |> List.map (fun (label, target) ->
            let after, (response, audit) = answerT world (switchTo target body)
            assertRefused OrganizationAccessDenied label (response, audit)
            Assert.Empty(repositoryRequests after)
            label, response)

    // Same status, same body, same headers: nothing tells the three apart.
    for label, response in attempts do
        Assert.Equal(snd attempts.Head, response)
        ignore label

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a tenant context of one person or organization does not carry to another person or organization`` () =
    let both = split |> join globex octocat
    let world, mine = signedInBody octocat both
    let world, (switched, _) = answerT world (switchTo (OrganizationKey.value (key acme)) mine)
    let acmeContext = (presented (tenancyOf switched.Body)).Value
    let world, theirs = signedInBody hubot world

    let attempts =
        [ "octocat's acme context at hubot's refresh", refreshWith (Some acmeContext) theirs
          "octocat's acme proof claimed for globex", refreshWith (Some { acmeContext with Claimed = OrganizationKey.value (key globex) }) mine
          "hubot's refresh with no context but a forged one for acme", refreshWith (Some { Claimed = OrganizationKey.value (key acme); Proof = acmeContext.Proof }) theirs ]

    for label, request in attempts do
        let after, outcome = answerT world request
        assertRefused TenantContextInvalid label outcome
        // The refresh was refused, so what GitHub issued for it is revoked and no repository was asked about.
        let issued = after.AccessTokens |> Seq.filter (fun kv -> not (world.AccessTokens.ContainsKey kv.Key)) |> List.ofSeq
        Assert.NotEmpty issued
        Assert.All(issued, fun kv -> Assert.True kv.Value.Revoked)
        Assert.Empty(repositoryRequests after)

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``one person's access token with another person's refresh token is no grant at all`` () =
    let world, mine = signedInBody octocat split
    let world, theirs = signedInBody hubot world
    let before = world.Requests.Length

    let crossed =
        [ field "accessToken" mine, field "refreshToken" theirs
          field "accessToken" theirs, field "refreshToken" mine ]

    for access, refresh in crossed do
        for request in
            [ postJson chronaOrigin SwitchPath (Protocol.encodeSwitchRequest { Application = "chrona-test"; AccessToken = access.Value; RefreshToken = refresh; Organization = OrganizationKey.value (key acme) })
              postJson chronaOrigin RevokePath (Protocol.encodeRevokeRequest { Application = "chrona-test"; AccessToken = access.Value; RefreshToken = refresh })
              postJson chronaOrigin RevokeGrantPath (Protocol.encodeRevokeRequest { Application = "chrona-test"; AccessToken = access.Value; RefreshToken = refresh }) ] do
            let after, outcome = answerT world request
            assertRefused GrantNotBound request.Path outcome
            Assert.Equal(before, after.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
let ``revoking one tenant's grant leaves the other tenant's tokens working`` () =
    let world, mine = signedInBody octocat split
    let world, theirs = signedInBody hubot world

    let revoke =
        Protocol.encodeRevokeRequest { Application = "chrona-test"; AccessToken = (field "accessToken" mine).Value; RefreshToken = field "refreshToken" mine }

    let after, (response, _) = answerT world (postJson chronaOrigin RevokeGrantPath revoke)
    Assert.Equal(204, response.Status)
    Assert.False(accessTokenValid (field "accessToken" mine).Value after)
    Assert.True(accessTokenValid (field "accessToken" theirs).Value after)
    // And the other tenant's refresh token still refreshes.
    let _, (refreshed, _) = answerT after (refreshWith None theirs)
    Assert.Equal(200, refreshed.Status)

// ---------------------------------------------------------------------------
// The client's tenant view: only the active tenant's own repositories.

[<Fact>]
[<Trait("Verifies", "FID-TEST-006")>]
[<Trait("Verifies", "FID-DATA-004")>]
let ``the tenant view permits exactly the active tenant's repositories, whatever repository is asked about`` () =
    let both = split |> join globex octocat |> grantRead "globex/data" octocat
    let world, body = signedInBody octocat both
    let acmeView = tenancyOf (snd (signedInBody octocat (both |> leave globex octocat)))
    let _, (switched, _) = answerT world (switchTo (OrganizationKey.value (key globex)) body)
    let globexView = tenancyOf switched.Body
    Assert.Equal(Some "acme", activeLogin acmeView)
    Assert.Equal(Some "globex", activeLogin globexView)

    let owned (view: TenantView) = view.Active.Value.Tenant.Repositories |> List.map RepositoryName.value |> set
    let lookalikes = [ "ACME/data"; "acme/Data"; "acme/data2"; "acme/dat"; "acme-/data"; "acme/data.git"; "xacme/data"; "acme/admin " ]

    let asked =
        [ "acme/data"; "acme/admin"; "globex/data"; "initech/data" ] @ lookalikes
        @ (corpus 40 (gen { let! o = nonEmptyText 8 in let! n = nonEmptyText 8 in return $"{o}/{n}" }) |> List.map snd)

    for text in asked do
        match RepositoryName.parse text with
        | Error _ -> ()
        | Ok name ->
            for view in [ acmeView; globexView ] do
                Assert.Equal(Set.contains text (owned view), Tenancy.permits view name)

    // No active tenant, no repository.
    let nobody = { acmeView with Active = None }
    Assert.False(Tenancy.permits nobody (repository "acme/data"))
    Assert.False(Tenancy.permits globexView (repository "acme/data"))
    Assert.False(Tenancy.permits acmeView (repository "globex/data"))
