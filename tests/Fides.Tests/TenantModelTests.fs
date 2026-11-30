/// WI-0037: the tenant model's pure parts. The tenant configuration
/// (FID-DATA-004), GitHub's membership answer (FID-ORG-002), the tenant
/// context that cannot be built from request text (FID-DATA-003) and the
/// protocol's tenancy.
module Fides.Tests.TenantModelTests

open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.TenantWorld
open Fides.Tests.TenantFixture

// ---------------------------------------------------------------------------
// FID-DATA-004: the operator's tenant configuration.

let private withTenants (tenants: string) =
    configurationDocument.Replace(
        "\"tenants\":[{\"organization\":9919,\"repositories\":[\"acme/data\",\"acme/admin\"]},{\"organization\":7788,\"repositories\":[\"globex/data\"]}]",
        "\"tenants\":" + tenants
    )

let private problems document =
    match parseConfiguration document with
    | Ok _ -> []
    | Error problems -> problems

[<Fact>]
[<Trait("Verifies", "FID-DATA-004")>]
[<Trait("Verifies", "FID-ORG-001")>]
let ``each tenant is an organization id and its own repository set`` () =
    let chronaApp = configuration.Applications[ApplicationId "chrona-test"]
    Assert.Equal<string list>([ "github-org:9919"; "github-org:7788" ], chronaApp.Tenants |> List.map (fun t -> OrganizationKey.value t.Organization))
    Assert.Equal<string list>([ "acme/data"; "acme/admin" ], chronaApp.Tenants[0].Repositories |> List.map RepositoryName.value)
    Assert.Empty configuration.Applications[ApplicationId "summa-test"].Tenants
    // The id may be written as a string too.
    Assert.Empty(problems (withTenants "[{\"organization\":\"9919\",\"repositories\":[\"acme/data\"]}]"))

[<Fact>]
[<Trait("Verifies", "FID-DATA-004")>]
let ``a tenant is refused when it is named, has a folder or no repository, or shares a repository`` () =
    let refusedWith (tenants: string) (fragment: string) =
        Assert.Contains(problems (withTenants tenants), fun p -> p.Contains fragment)

    refusedWith "[{\"organization\":\"acme\",\"repositories\":[\"acme/data\"]}]" "numeric organization id"
    refusedWith "[{\"organization\":9919,\"repositories\":[]}]" "at least one repository"
    // A folder inside a repository is never a tenant boundary.
    refusedWith "[{\"organization\":9919,\"repositories\":[\"acme/data/tenant-a\"]}]" "never a folder"
    refusedWith "[{\"organization\":9919,\"repositories\":[\"acme\"]}]" "never a folder"
    refusedWith "[{\"organization\":9919,\"repositories\":[\"acme/data\"]},{\"organization\":7788,\"repositories\":[\"acme/data\"]}]" "one repository serves one tenant"
    refusedWith "[{\"organization\":9919,\"repositories\":[\"acme/data\"]},{\"organization\":9919,\"repositories\":[\"acme/other\"]}]" "twice"

// ---------------------------------------------------------------------------
// FID-ORG-002: GitHub's answer.

let private respond status body = HttpOutcome.Responded { Status = status; Body = body }

let private entry state (id: int64) login =
    $"{{\"state\":\"{state}\",\"role\":\"member\",\"organization\":{{\"login\":\"{login}\",\"id\":{id}}}}}"

let private read status body = GitHub.readMemberships (respond status body)

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``only active memberships count, keyed by the numeric id`` () =
    let body = "[" + entry "active" 9919L "acme" + "," + entry "pending" 7788L "globex" + "]"

    match read 200 body with
    | Ok [ membership ] ->
        Assert.Equal(key acme, membership.Organization)
        Assert.Equal("acme", membership.Login)
    | other -> failwith $"unexpected {other}"

    Assert.Equal(Ok [], read 200 "[]")

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``an unreadable entry, a non-array body or an odd status is never read as a membership`` () =
    for body in [ "[{\"state\":\"active\"}]"; "[{\"state\":\"active\",\"organization\":{\"login\":\"x\",\"id\":0}}]"; "[{\"state\":\"active\",\"organization\":{\"login\":\"x\",\"id\":\"9919\"}}]"; "{}"; "not json"; "[1]" ] do
        Assert.True(Result.isError (read 200 body), body)

    Assert.Equal(Error TokenRejected, read 401 "{}")
    Assert.Equal(Error Unavailable, read 403 "{}")
    Assert.Equal(Error Unavailable, read 503 "")
    Assert.Equal(Error Unavailable, GitHub.readMemberships (HttpOutcome.Failed TransportFailure.Unreachable))
    Assert.True(Result.isError (read 302 ""))

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``the request carries the person's token alone and asks for active memberships`` () =
    let provider = GitHub.provider GitHub.githubDotCom
    let request = provider.MembershipsRequest(Secret.create "ghu_user")
    Assert.Equal("GET", request.Method)
    Assert.StartsWith("https://api.github.com/user/memberships/orgs?state=active", request.Url)
    Assert.Contains(("Authorization", "Bearer ghu_user"), request.Headers)
    Assert.Single(request.Headers |> List.filter (fun (k, _) -> k = "Authorization")) |> ignore
    Assert.True(provider.Capabilities.Contains OrganizationMemberships)
    Assert.Contains(provider.Proves, fun p -> p.Contains "organizations")

// ---------------------------------------------------------------------------
// FID-DATA-003: the context is built only from memberships and configuration.

let private principal = Principal.create (ProviderId "github") "583231" |> Option.get
let private chronaApp = configuration.Applications[ApplicationId "chrona-test"]
let private credentials: ClientCredentials = { ClientId = fixtureClientId; ClientSecret = Secret.create fixtureClientSecret }
let private bindingKeys: GrantBinding.BindingKeys = { Current = Secret.create fixtureBindingKey; Previous = None }
let private reported (organizations: Organization list) = organizations |> List.map (fun o -> { Membership.Organization = key o; Login = o.Login })

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a tenant context exists only for an eligible member, with the operator's repositories`` () =
    let eligible = Tenancy.eligible chronaApp (reported [ acme; initech ])
    Assert.Equal<string list>([ "acme" ], eligible |> List.map _.Login)

    match Tenancy.activate chronaApp principal eligible (key acme) with
    | Some context -> Assert.Equal<string list>([ "acme/data"; "acme/admin" ], TenantContext.repositories context |> List.map RepositoryName.value)
    | None -> failwith "a member gets a context"

    // A configured organization the person is not in, an unconfigured one,
    // and a duplicate report that adds nothing.
    Assert.True((Tenancy.activate chronaApp principal eligible (key globex)).IsNone)
    Assert.True((Tenancy.activate chronaApp principal eligible (key initech)).IsNone)
    Assert.Equal(1, (Tenancy.eligible chronaApp (reported [ acme; acme ])).Length)

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a context's proof binds the person, the application and the organization`` () =
    let eligible = Tenancy.eligible chronaApp (reported [ acme; globex ])
    let signed (organization: Organization) = Tenancy.activate chronaApp principal eligible (key organization) |> Option.map (Tenancy.sign bindingKeys credentials chronaApp.Id) |> Option.get
    let acmeActive = signed acme
    let present (a: ActiveTenant) = { Claimed = OrganizationKey.value a.Tenant.Organization; Proof = a.Proof }
    let verify who app presented = Tenancy.verify bindingKeys credentials app who presented
    let other = Principal.create (ProviderId "github") "2" |> Option.get
    Assert.Equal(Some(key acme), verify principal chronaApp.Id (present acmeActive))
    Assert.Equal(None, verify other chronaApp.Id (present acmeActive))
    Assert.Equal(None, verify principal (ApplicationId "summa-test") (present acmeActive))
    Assert.Equal(None, verify principal chronaApp.Id { present acmeActive with Claimed = OrganizationKey.value (key globex) })
    Assert.Equal(None, verify principal chronaApp.Id { present acmeActive with Proof = (signed globex).Proof })
    // Another binding key makes it void; the client secret is not an input.
    let otherKeys: GrantBinding.BindingKeys = { Current = Secret.create "another-binding-key-0123456789-0123456789"; Previous = None }
    Assert.Equal(None, Tenancy.verify otherKeys credentials chronaApp.Id principal (present acmeActive))

let private keyA = "tenant-key-A-0123456789-0123456789-aaaaaa"
let private keyB = "tenant-key-B-0123456789-0123456789-bbbbbb"
let private keyC = "tenant-key-C-0123456789-0123456789-cccccc"

let private held (current: string) (previous: string option) : GrantBinding.BindingKeys =
    { Current = Secret.create current; Previous = previous |> Option.map Secret.create }

let private proofUnder (keys: GrantBinding.BindingKeys) =
    let eligible = Tenancy.eligible chronaApp (reported [ acme; globex ])
    let active = Tenancy.activate chronaApp principal eligible (key acme) |> Option.map (Tenancy.sign keys credentials chronaApp.Id) |> Option.get
    { Claimed = OrganizationKey.value active.Tenant.Organization; Proof = active.Proof }

let private accepts (keys: GrantBinding.BindingKeys) (presented: PresentedTenant) =
    Tenancy.verify keys credentials chronaApp.Id principal presented = Some(key acme)

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
[<Trait("Verifies", "FID-OPS-014")>]
let ``rotating the client secret no longer invalidates a tenant proof`` () =
    let presented = proofUnder (held keyA None)
    let rotated = { credentials with ClientSecret = Secret.create "another-secret" }
    Assert.Equal(Some(key acme), Tenancy.verify (held keyA None) rotated chronaApp.Id principal presented)
    // The proof is the same bytes whatever the client secret was.
    let again = Tenancy.activate chronaApp principal (Tenancy.eligible chronaApp (reported [ acme ])) (key acme) |> Option.map (Tenancy.sign (held keyA None) rotated chronaApp.Id) |> Option.get
    Assert.Equal<string>(presented.Proof, again.Proof)

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
[<Trait("Verifies", "FID-OPS-014")>]
let ``a tenant proof is made with the current key and verifies under current or previous only`` () =
    let underA = proofUnder (held keyA None)
    Assert.True(accepts (held keyA None) underA)
    Assert.False(accepts (held keyB None) underA)
    // Overlap: B signs, A still verifies; a new proof is made with B.
    let overlap = held keyB (Some keyA)
    Assert.True(accepts overlap underA)
    let underB = proofUnder overlap
    Assert.True(accepts (held keyB None) underB)
    Assert.False(accepts (held keyA None) underB)
    // Previous removed: the old proof is refused; two rotations old is too.
    Assert.False(accepts (held keyB None) underA)
    Assert.False(accepts (held keyC (Some keyB)) underA)

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a tampered tenant proof is refused under every accepted key`` () =
    let overlap = held keyB (Some keyA)
    for signedUnder in [ held keyA None; held keyB None ] do
        let presented = proofUnder signedUnder
        Assert.True(accepts overlap presented)
        let flipped = (if presented.Proof.StartsWith "A" then "B" else "A") + presented.Proof.Substring 1
        Assert.False(accepts overlap { presented with Proof = flipped })
        Assert.False(accepts overlap { presented with Proof = presented.Proof.Substring 1 })
        Assert.False(accepts overlap { presented with Proof = "" })
        Assert.False(accepts overlap { presented with Claimed = OrganizationKey.value (key globex) })

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a grant-binding tag is never a tenant proof under the same key`` () =
    // Same key, different purpose: the proof is not any tag GrantBinding makes.
    let keys = held keyA None
    let grant: TokenGrant =
        { AccessToken = Secret.create "ghu_sim_0001"
          AccessTokenExpiresAt = System.DateTimeOffset.UnixEpoch
          RefreshToken = Secret.create "ghr_sim_0001"
          RefreshTokenExpiresAt = System.DateTimeOffset.UnixEpoch }
    let bound = Secret.reveal (GrantBinding.bind keys credentials chronaApp.Id grant).RefreshToken
    for tag in bound.Split('.', 4)[1..2] do
        Assert.False(accepts keys { proofUnder keys with Proof = tag })

[<Fact>]
[<Trait("Verifies", "FID-ORG-007")>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a user-supplied organization is a candidate only when it names a membership, with no request made`` () =
    let view = Tenancy.view (Tenancy.eligible chronaApp (reported [ acme ])) None
    Assert.Equal(Ok(key acme), Tenancy.requested view "github-org:9919")

    for text in [ "github-org:7788"; "github-org:4242"; "acme"; ""; "github-org:9919/../7788"; "GITHUB-ORG:9919" ] do
        Assert.Equal(Error(), Tenancy.requested view text)

    Assert.False(Tenancy.permits view (repository "acme/data"), "no active tenant permits nothing")

// ---------------------------------------------------------------------------
// The protocol's tenancy (2.2.0).

let private view =
    let eligible = Tenancy.eligible chronaApp (reported [ acme; globex ])
    let active = Tenancy.activate chronaApp principal eligible (key acme) |> Option.map (Tenancy.sign bindingKeys credentials chronaApp.Id)
    Tenancy.view eligible active

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``a tenancy round-trips through the protocol codec, with and without an active tenant`` () =
    let wrap (v: TenantView) = "{\"tenancy\":" + encodeTenancy v + "}"
    Assert.Equal(Tenancy view, decodeTenancy (wrap view))
    let none = { view with Active = None }
    Assert.Equal(Tenancy none, decodeTenancy (wrap none))
    Assert.Equal(NoTenancy, decodeTenancy "{}")

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a tenancy whose active organization is not a membership, or is malformed, does not read`` () =
    let good = encodeTenancy view

    let unreadable (tenancy: string) = decodeTenancy ("{\"tenancy\":" + tenancy + "}")
    Assert.Equal(UnreadableTenancy, unreadable (good.Replace("\"active\":{\"organization\":\"github-org:9919\"", "\"active\":{\"organization\":\"github-org:4242\"")))
    Assert.Equal(UnreadableTenancy, unreadable (good.Replace("\"repositories\":[\"acme/data\",\"acme/admin\"]", "\"repositories\":[\"acme/data/folder\"]")))
    Assert.Equal(UnreadableTenancy, unreadable (good.Replace("\"repositories\":[\"acme/data\",\"acme/admin\"]", "\"repositories\":[]")))
    Assert.Equal(UnreadableTenancy, unreadable "[]")
    Assert.Equal(UnreadableTenancy, unreadable "{\"memberships\":[{\"organization\":\"acme\",\"login\":\"acme\"}]}")
    Assert.Equal(UnreadableTenancy, unreadable "{\"memberships\":[],\"active\":\"x\"}")

[<Fact>]
let ``the new refusals and path are part of the contract`` () =
    Assert.Equal("organization_access_denied", code OrganizationAccessDenied)
    Assert.Equal("tenant_context_invalid", code TenantContextInvalid)
    Assert.Equal(403, status OrganizationAccessDenied)
    Assert.Equal(403, status TenantContextInvalid)
    Assert.Equal("/v1/organization", SwitchPath)

[<Fact>]
let ``a refresh request carries the tenant context only when there is one`` () =
    let plain = encodeRefreshRequest { Application = "a"; RefreshToken = "t"; Tenant = None }
    Assert.DoesNotContain("tenantContext", plain)
    Assert.Equal(Some None, decodeRefreshRequest plain |> Option.map _.Tenant)
    let with' = encodeRefreshRequest { Application = "a"; RefreshToken = "t"; Tenant = Some { Claimed = "github-org:1"; Proof = "p" } }
    Assert.Equal(Some(Some { Claimed = "github-org:1"; Proof = "p" }), decodeRefreshRequest with' |> Option.map _.Tenant)

// ---------------------------------------------------------------------------
// The simulator's membership model, which the tests above rely on.

[<Fact>]
let ``the simulator lists a token's person's active memberships, hides pending ones and rejects a bad token`` () =
    // octocat is in acme and invited to globex; hubot is in globex.
    let world = github |> join acme octocat |> invite globex octocat |> join globex hubot
    let world, response = signIn octocat world
    let token = Fides.Acceptance.Scenarios.field "accessToken" response.Body |> Option.get

    let ask (world: World) (bearer: string) =
        handle world { Method = "GET"; Url = "https://api.github.com/user/memberships/orgs?state=active"; Headers = [ "Authorization", "Bearer " + bearer ]; Body = "" }

    match snd (ask world token) with
    | Responded(200, body) ->
        let expected: Membership = { Organization = key acme; Login = "acme" }
        Assert.Equal(Ok [ expected ], GitHub.readMemberships (HttpOutcome.Responded { Status = 200; Body = body }))
    | other -> failwith $"{other}"

    match snd (ask world "nope") with
    | Responded(401, _) -> ()
    | other -> failwith $"{other}"
