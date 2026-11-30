/// WI-0037: the tenant model through the exchange and simulated GitHub.
/// Membership is derived from the provider with the person's own token
/// (FID-ORG-002); the active tenant comes from membership and the operator's
/// configuration, never from a request (FID-DATA-003, FID-ORG-007); and every
/// cross-tenant attempt fails closed without any repository being contacted.
module Fides.Tests.TenantExchangeTests

open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Acceptance.TenantWorld
open Fides.Tests.TenantFixture

let private member' (organization: Organization) (user: User) (world: World) = join organization user world

/// octocat belongs to acme only.
let private acmeOnly = github |> member' acme octocat
/// octocat belongs to acme and globex.
let private both = acmeOnly |> member' globex octocat

let private requireOk (response: Service.HostResponse) =
    Assert.Equal(200, response.Status)
    response.Body

let private refused status code (response: Service.HostResponse) =
    Assert.Equal(status, response.Status)
    Assert.Equal(Some code, refusalOf response |> Option.map Protocol.code)
    Assert.DoesNotContain("accessToken", response.Body)

// ---------------------------------------------------------------------------
// FID-ORG-001: the organization key is the immutable id.

[<Fact>]
[<Trait("Verifies", "FID-ORG-001")>]
let ``a renamed organization keeps its key, and a new organization reusing the name gets another`` () =
    let before = tenancyOf (requireOk (snd (signIn octocat acmeOnly)))
    let renamed = acmeOnly |> rename acme "acme-renamed"
    let after = tenancyOf (requireOk (snd (signIn octocat renamed)))
    Assert.Equal<OrganizationKey list>(before.Memberships |> List.map _.Organization, after.Memberships |> List.map _.Organization)
    Assert.Equal<string list>([ "acme-renamed" ], organizationsOf after)
    // Someone registers "acme" again after the rename: a different id, so a
    // different key, and the configured tenant (by id) does not match it.
    let squatter: Organization = { Id = 31337L; Login = "acme" }
    let reused = renamed |> addOrganization squatter |> join squatter hubot
    Assert.NotEqual(key acme, key squatter)
    refused 403 "organization_access_denied" (snd (signIn hubot reused))

[<Fact>]
[<Trait("Verifies", "FID-ORG-001")>]
let ``the key is built from a numeric id only, never from a name`` () =
    let github = ProviderId "github"
    Assert.Equal(Some "github-org:9919", OrganizationKey.create github "9919" |> Option.map OrganizationKey.value)

    for bad in [ ""; "acme"; "0"; "-1"; "09919"; "99 19"; "1e3"; "9919/data"; "9999999999999999999" ] do
        Assert.Equal(None, OrganizationKey.create github bad)

    Assert.Equal(Some(key acme), OrganizationKey.parse "github-org:9919")
    Assert.Equal(None, OrganizationKey.parse "github:9919")
    Assert.Equal(None, OrganizationKey.parse "github-org:acme")

// ---------------------------------------------------------------------------
// FID-ORG-002: membership is derived, held by GitHub, never asserted.

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``a person in two organizations lists both and acts in neither until they choose`` () =
    let world, response = signIn octocat both
    let view = tenancyOf (requireOk response)
    Assert.Equal<string list>([ "acme"; "globex" ], organizationsOf view)
    Assert.Equal(None, view.Active)
    // Derived with the person's own token alone, never the client secret.
    let requests = membershipRequests world
    Assert.Single requests |> ignore
    Assert.Contains(requests.Head.Headers, fun (k, v) -> k = "Authorization" && v.StartsWith "Bearer ghu_sim_")
    Assert.DoesNotContain(requests, fun r -> r.Headers |> List.exists (fun (k, v) -> k = "Authorization" && v.StartsWith "Basic"))

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a provider account with no membership has no organization access, and its token is revoked`` () =
    let world, response = signIn hubot acmeOnly
    refused 403 "organization_access_denied" response
    Assert.All(world.AccessTokens, fun (KeyValue(_, record)) -> Assert.True record.Revoked)
    Assert.Empty(repositoryRequests world)

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``a pending invitation and an organization the operator did not configure are not access`` () =
    let invited = github |> invite acme octocat
    refused 403 "organization_access_denied" (snd (signIn octocat invited))
    let elsewhere = github |> join initech octocat
    refused 403 "organization_access_denied" (snd (signIn octocat elsewhere))

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``membership is never inferred from the account, a client field or an e-mail address`` () =
    // A sign-in request that names an organization and carries an address
    // changes nothing: only GitHub's answer for the token counts.
    let world, context = signedInAtGitHub chrona hubot (github |> join acme octocat)

    let forged =
        JsonWrite.render (
            JsonWrite.Object
                [ "application", JsonWrite.String "chrona-test"
                  "code", JsonWrite.String context.Code
                  "codeVerifier", JsonWrite.String verifier
                  "redirectUri", JsonWrite.String "https://chrona.example/auth/callback"
                  "organization", JsonWrite.String(OrganizationKey.value (key acme))
                  "email", JsonWrite.String "hubot@acme.example" ]
        )

    let _, (response, _) = answer world (post "https://chrona.example" TokenPath forged)
    refused 403 "organization_access_denied" response

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
let ``a single-tenant application derives no tenancy and asks GitHub nothing about organizations`` () =
    let world, context = signedInAtGitHub summa hubot github
    let world, (response, _) =
        answer world (post "https://summa.example" TokenPath (tokenBody summa context.Code verifier "https://summa.example/auth/callback"))
    Assert.Equal(200, response.Status)
    Assert.Equal(NoTenancy, decodeTenancy response.Body)
    Assert.Empty(membershipRequests world)

// ---------------------------------------------------------------------------
// FID-DATA-003 / FID-DATA-004: the tenant and its repositories come from
// membership and the operator's configuration.

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
[<Trait("Verifies", "FID-DATA-004")>]
let ``the only organization is active with the operator's repositories for it and no other tenant's`` () =
    let view = tenancyOf (requireOk (snd (signIn octocat acmeOnly)))
    Assert.Equal(Some "acme", activeLogin view)
    let active = view.Active.Value
    Assert.Equal<string list>([ "acme/data"; "acme/admin" ], active.Tenant.Repositories |> List.map RepositoryName.value)
    Assert.True(Tenancy.permits view (repository "acme/data"))
    Assert.False(Tenancy.permits view (repository "globex/data"))
    Assert.False(Tenancy.permits { view with Active = None } (repository "acme/data"))

// ---------------------------------------------------------------------------
// FID-ORG-003 / FID-ORG-007: switching re-derives from memberships.

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a member switches to their other organization and gets that tenant's repositories only`` () =
    let world, response = signIn octocat both
    let body = requireOk response
    let world, (switched, _) = answer world (switchTo (OrganizationKey.value (key globex)) body)
    let view = tenancyOf (requireOk switched)
    Assert.Equal(Some "globex", activeLogin view)
    Assert.Equal<string list>([ "globex/data" ], view.Active.Value.Tenant.Repositories |> List.map RepositoryName.value)
    // The memberships were derived again for the switch.
    Assert.Equal(2, (membershipRequests world).Length)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
[<Trait("Verifies", "FID-ORG-007")>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a switch to an organization the person does not belong to is denied without contacting any repository`` () =
    let world, response = signIn octocat acmeOnly
    let body = requireOk response
    let before = world.Requests.Length

    for target in [ globex; initech ] do
        let world, (denied, _) = answer world (switchTo (OrganizationKey.value (key target)) body)
        refused 403 "organization_access_denied" denied
        Assert.Empty(repositoryRequests world)
        // The only things asked of GitHub: who the token is, and its own memberships.
        let asked = world.Requests |> List.skip before |> List.map (fun r -> (System.Uri r.Url).AbsolutePath)
        Assert.Equal<string list>([ "/user"; "/user/memberships/orgs" ], asked)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``a switch after the membership ended is denied, because membership is derived each time`` () =
    let world, response = signIn octocat both
    let body = requireOk response
    let left = world |> leave globex octocat
    let _, (denied, _) = answer left (switchTo (OrganizationKey.value (key globex)) body)
    refused 403 "organization_access_denied" denied

[<Fact>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a switch names an organization by key: a name, an unknown form or another provider is malformed`` () =
    let world, response = signIn octocat both
    let body = requireOk response
    let before = world.Requests.Length

    for text in [ "acme"; "github-org:acme"; "github:9919"; "9919"; "gitlab-org:9919" ] do
        let after, (answered, _) = answer world (switchTo text body)
        refused 400 "malformed_request" answered
        Assert.Equal(before, after.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a switch with another application's grant is refused before GitHub is asked anything`` () =
    let world, response = signIn octocat both
    let body = requireOk response
    let stolen = field "accessToken" body |> Option.get
    let request =
        encodeSwitchRequest { Application = "chrona-test"; AccessToken = stolen; RefreshToken = None; Organization = OrganizationKey.value (key acme) }
        |> post "https://chrona.example" SwitchPath

    let after, (answered, _) = answer world request
    refused 403 "grant_not_bound" answered
    Assert.Equal(world.Requests.Length, after.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``an application with no tenants refuses a switch`` () =
    let world, context = signedInAtGitHub summa octocat github
    let world, (signedIn, _) =
        answer world (post "https://summa.example" TokenPath (tokenBody summa context.Code verifier "https://summa.example/auth/callback"))
    let request =
        encodeSwitchRequest
            { Application = "summa-test"
              AccessToken = field "accessToken" signedIn.Body |> Option.get
              RefreshToken = field "refreshToken" signedIn.Body
              Organization = OrganizationKey.value (key acme) }
        |> post "https://summa.example" SwitchPath

    let after, (answered, _) = answer world request
    refused 403 "organization_access_denied" answered
    Assert.Empty(membershipRequests after)

// ---------------------------------------------------------------------------
// Refresh: the context is re-derived, never carried over.

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``a refresh keeps the active organization the exchange issued while the membership holds`` () =
    let world, response = signIn octocat both
    let world, (switched, _) = answer world (switchTo (OrganizationKey.value (key acme)) (requireOk response))
    let view = tenancyOf (requireOk switched)
    let world, (refreshed, _) = answer world (refreshWith (presented view) (requireOk response))
    let after = tenancyOf (requireOk refreshed)
    Assert.Equal(Some "acme", activeLogin after)
    Assert.Equal(view.Active.Value.Proof, after.Active.Value.Proof)

[<Fact>]
[<Trait("Verifies", "FID-ORG-002")>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``a membership revoked before a refresh ends the grant: denied, and the new token is revoked`` () =
    let world, response = signIn octocat acmeOnly
    let view = tenancyOf (requireOk response)
    let removed = world |> leave acme octocat
    let after, (refused', _) = answer removed (refreshWith (presented view) (requireOk response))
    refused 403 "organization_access_denied" refused'
    // Everything GitHub issued for the grant is unusable again.
    Assert.All(after.AccessTokens, fun (KeyValue(_, record)) -> Assert.True record.Revoked)
    Assert.Empty(repositoryRequests after)

[<Fact>]
[<Trait("Verifies", "FID-ORG-003")>]
let ``leaving the active organization at a refresh leaves no active tenant, and nothing carries over`` () =
    let world, response = signIn octocat both
    let world, (switched, _) = answer world (switchTo (OrganizationKey.value (key acme)) (requireOk response))
    let view = tenancyOf (requireOk switched)
    let after, (refreshed, _) = answer (world |> leave acme octocat) (refreshWith (presented view) (requireOk response))
    let now = tenancyOf (requireOk refreshed)
    Assert.Equal<string list>([ "globex" ], organizationsOf now)
    Assert.Equal(None, now.Active)
    Assert.Empty(repositoryRequests after)

// ---------------------------------------------------------------------------
// Tampered and misplaced tenant contexts fail closed.

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a tampered tenant context is refused: another organization, an edited proof or none`` () =
    let world, response = signIn octocat both
    let world, (switched, _) = answer world (switchTo (OrganizationKey.value (key acme)) (requireOk response))
    let genuine = (presented (tenancyOf (requireOk switched))).Value
    let body = requireOk response

    let tampered =
        [ { genuine with Claimed = OrganizationKey.value (key globex) } // acme's proof for globex
          { genuine with Proof = genuine.Proof.Substring(0, genuine.Proof.Length - 1) + (if genuine.Proof.EndsWith "A" then "B" else "A") }
          { genuine with Proof = "" }
          { Claimed = "github-org:1"; Proof = genuine.Proof }
          { Claimed = ""; Proof = "" } ]

    for context in tampered do
        let after, (answered, _) = answer world (refreshWith (Some context) body)
        refused 403 "tenant_context_invalid" answered
        Assert.Empty(repositoryRequests after)

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a tenant context from another person does not verify, even for an organization both belong to`` () =
    let shared = github |> join acme octocat |> join acme hubot |> join globex octocat
    let world, mine = signIn octocat shared
    let world, theirs = signIn hubot world
    let theirView = tenancyOf (requireOk theirs)
    Assert.Equal(Some "acme", activeLogin theirView)
    let _, (answered, _) = answer world (refreshWith (presented theirView) (requireOk mine))
    refused 403 "tenant_context_invalid" answered

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``a present but unreadable tenant context is not ignored`` () =
    let world, response = signIn octocat both
    let token = field "refreshToken" (requireOk response) |> Option.get
    let body =
        JsonWrite.render (
            JsonWrite.Object
                [ "application", JsonWrite.String "chrona-test"
                  "refreshToken", JsonWrite.String token
                  "tenantContext", JsonWrite.String "github-org:9919" ]
        )

    let _, (answered, _) = answer world (post "https://chrona.example" RefreshPath body)
    refused 403 "tenant_context_invalid" answered

// ---------------------------------------------------------------------------
// WI-0062: tenant proofs are made with the binding key (DF-FIDES-2026-0018).

let private tenantKeyA = "tenant-e2e-key-A-0123456789-0123456789-aaa"
let private tenantKeyB = "tenant-e2e-key-B-0123456789-0123456789-bbb"

let private storeWith (keys: string) (clientSecret: string) (reference: string) =
    if reference = fixtureBindingKeyReference then Ok keys else Ok clientSecret

let private answerWith store (world: World) request =
    let world, (response, _) = SimulatedHost.runStore store world (Service.handle configuration request)
    world, response

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
[<Trait("Verifies", "FID-OPS-014")>]
let ``a tenant proof survives a binding-key rotation through the overlap and ends when the old key is dropped`` () =
    let storeA = storeWith (bindingKeysDocument tenantKeyA None) fixtureClientSecret
    let overlap = storeWith (bindingKeysDocument tenantKeyB (Some tenantKeyA)) fixtureClientSecret
    let afterOverlap = storeWith (bindingKeysDocument tenantKeyB None) fixtureClientSecret

    let world, context = signedInAtGitHub chrona octocat acmeOnly
    let world, signedIn = answerWith storeA world (post "https://chrona.example" TokenPath (tokenBody chrona context.Code verifier chrona.RedirectUris.Head))
    let body = requireOk signedIn
    let proofA = (tenancyOf body).Active.Value.Proof

    // Overlap: the proof made under A verifies; the refresh re-proves under B.
    let world, refreshed = answerWith overlap world (refreshWith (presented (tenancyOf body)) body)
    let rebound = requireOk refreshed
    let proofB = (tenancyOf rebound).Active.Value.Proof
    Assert.Equal(Some "acme", activeLogin (tenancyOf rebound))
    Assert.NotEqual<string>(proofA, proofB)

    // Previous removed: the proof made under B lives on, the one made under A is refused.
    // (Both refreshes start from the same world: a provider refresh token is single use.)
    let _, kept = answerWith afterOverlap world (refreshWith (presented (tenancyOf rebound)) rebound)
    Assert.Equal(Some "acme", activeLogin (tenancyOf (requireOk kept)))
    let _, old = answerWith afterOverlap world (refreshWith (presented (tenancyOf body)) rebound)
    refused 403 "tenant_context_invalid" old

[<Fact>]
[<Trait("Verifies", "FID-DATA-003")>]
[<Trait("Verifies", "FID-OPS-014")>]
let ``rotating the client secret leaves the tenant context valid through the exchange`` () =
    let keys = bindingKeysDocument tenantKeyA None
    let world, context = signedInAtGitHub chrona octocat acmeOnly
    let world, signedIn = answerWith (storeWith keys fixtureClientSecret) world (post "https://chrona.example" TokenPath (tokenBody chrona context.Code verifier chrona.RedirectUris.Head))
    let body = requireOk signedIn
    let rotatedSecret = "rotated-client-secret-not-real-0001"
    let _, refreshed = answerWith (storeWith keys rotatedSecret) { world with ClientSecret = rotatedSecret } (refreshWith (presented (tenancyOf body)) body)
    Assert.Equal(Some "acme", activeLogin (tenancyOf (requireOk refreshed)))
