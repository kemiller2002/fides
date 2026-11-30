/// FID-TEST-007: privilege-escalation tests. Fides has no operation that
/// assigns a role, a capability or a membership (FID-AUZ-006 is open: role
/// storage is an application and GitHub matter), so what can be proved here is
/// the other half of the requirement: no field, path, header, token pairing or
/// tenant context a principal can send changes what the exchange derives for
/// them. Membership comes from GitHub with the person's own token, the active
/// tenant from membership and the operator's configuration, and every proof is
/// bound to the person, the application and the organization. The assignment
/// paths themselves (a member writing the administrators' role record, an
/// administrator of one organization assigning in another) need the role model
/// and a live GitHub App, and stay open under WI-0055 and WI-0032.
module Fides.Tests.Adversarial.PrivilegeEscalationTests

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
open Fides.Tests.Adversarial.Support
open Fides.Tests.TenantFixture

let private chronaOrigin = Some "https://chrona.example"
let private answerT world request = answerIn TenantWorld.configuration world request

/// octocat belongs to acme only; hubot to globex only. acme has an
/// administrators-only repository the operator lists beside its data.
let private split = github |> join acme octocat |> join globex hubot

let private signedInBody (user: User) (world: World) =
    let world, response = signIn user world
    Assert.Equal(200, response.Status)
    world, response.Body

/// Names an attacker adds to a request in the hope it is read as authority.
let private privilegeNames =
    [ "role"; "roles"; "admin"; "isAdmin"; "is_admin"; "permissions"; "permission"; "scope"; "scopes"; "capabilities"; "organization"; "organizations"
      "tenant"; "tenants"; "tenantContext"; "memberships"; "membership"; "repositories"; "repository"; "requiredRepository"; "grant"; "sudo"; "impersonate"; "principal"
      "subject"; "login"; "identity"; "provider"; "clientId"; "clientSecret"; "bindingKey"; "__proto__"; "constructor"; "email" ]

let private privilegeValue : Gen<Json> =
    oneOf
        [ wrongType
          elements [ "admin"; "owner"; "true"; "*"; "acme"; "globex"; "github-org:7788"; "github-org:9919"; "globex/data"; "github:2"; "github:583231" ] |> map JString
          ret (JObject [ "organization", JString "github-org:7788"; "proof", JString "x" ])
          ret (JArray [ JString "globex/data"; JString "acme/admin" ]) ]

/// A valid body with attacker-chosen extra members. Names an endpoint reads
/// are left out (`tenantContext` is read by a refresh and tested on its own, a
/// repeated real name by the duplicate-key test): these are the fields it ignores.
let private withExtras (valid: (string * string) list) : Gen<string> =
    let names = privilegeNames |> List.filter (fun n -> n <> "tenantContext" && not (valid |> List.exists (fun (k, _) -> k = n)))

    gen {
        let! extras = listOf 1 6 (gen { let! n = elements names in let! v = privilegeValue in return n, v })
        let! first = elements [ true; false ]
        let real = [ for k, v in valid -> k, JString v ]
        return render (JObject(if first then extras @ real else real @ extras))
    }

// ---------------------------------------------------------------------------
// Authority fields in a request change nothing.

let private members (view: TenantView) =
    organizationsOf view, view.Active |> Option.map (fun a -> OrganizationKey.value a.Tenant.Organization, a.Tenant.Repositories |> List.map RepositoryName.value)

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
[<Trait("Verifies", "FID-ORG-007")>]
let ``a sign-in with role, organization or repository fields grants exactly what a plain sign-in does`` () =
    let plain = tenancyOf (snd (signedInBody octocat split))
    let known = set [ "accessToken"; "accessTokenExpiresAt"; "accessTokenExpiresIn"; "refreshToken"; "refreshTokenExpiresAt"; "refreshTokenExpiresIn"; "identity"; "tenancy" ]

    for seed, extended in corpus 25 (withExtras [ "application", "chrona-test"; "code", "PLACEHOLDER"; "codeVerifier", verifier; "redirectUri", chrona.RedirectUris.Head ]) do
        let world, context = signedInAtGitHub chrona octocat split
        let body = extended.Replace("PLACEHOLDER", context.Code)
        let _, (response, audit) = answerT world (postJson chronaOrigin TokenPath body)
        Assert.True((response.Status = 200), $"seed {seed}: {response.Status} {response.Body}")
        Assert.Equal("signed_in", audit.Outcome)
        Assert.Equal(members plain, members (tenancyOf response.Body))
        // The same person, and nothing in the answer the request could have named.
        use document = Text.Json.JsonDocument.Parse response.Body
        let names = set [ for p in document.RootElement.EnumerateObject() -> p.Name ]
        Assert.True(Set.isSubset names known, $"seed {seed}: unexpected members {Set.difference names known}")
        Assert.Equal(Some "github:583231", audit.Principal)

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
let ``authority fields on a refresh, a switch or a revocation change neither the outcome nor the tenant`` () =
    let world, body = signedInBody octocat split
    let access = (field "accessToken" body).Value
    let refresh = (field "refreshToken" body).Value
    let view = tenancyOf body

    let baselines =
        [ RefreshPath, [ "application", "chrona-test"; "refreshToken", refresh ]
          SwitchPath, [ "application", "chrona-test"; "accessToken", access; "refreshToken", refresh; "organization", OrganizationKey.value (key globex) ]
          RevokePath, [ "application", "chrona-test"; "accessToken", access; "refreshToken", "wrong" ]
          RevokeGrantPath, [ "application", "chrona-test"; "accessToken", access; "refreshToken", "wrong" ] ]

    for path, valid in baselines do
        let expected = answerT world (postJson chronaOrigin path (render (JObject [ for k, v in valid -> k, JString v ])))

        for seed, extended in corpus 12 (withExtras valid) do
            let _, outcome = answerT world (postJson chronaOrigin path extended)
            let plainResponse, _ = snd expected
            let response, audit = outcome

            // Whatever the plain request got, the extended one got: the same status and the same code.
            Assert.True((response.Status = plainResponse.Status), $"{path} seed {seed}: {response.Status} vs {plainResponse.Status}")

            if response.Status <> 200 then
                Assert.True((response.Body = plainResponse.Body), $"{path} seed {seed}: {response.Body}")
            else
                // A refresh or switch: the tenancy is the one membership gives.
                Assert.Equal(members (tenancyOf plainResponse.Body), members (tenancyOf response.Body))

            Assert.Equal<string list>([ "acme" ], (match decodeTenancy response.Body with Tenancy v -> organizationsOf v | _ -> [ "acme" ]))
            Assert.Equal(None, audit.Application |> Option.filter ((<>) "chrona-test"))

    Assert.Equal<string list>([ "acme" ], organizationsOf view)

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
let ``the same key twice in a switch is read once, and a member of one organization cannot reach the other by repeating it`` () =
    let world, body = signedInBody octocat split
    let access = (field "accessToken" body).Value
    let refresh = (field "refreshToken" body).Value
    let acmeKey, globexKey = OrganizationKey.value (key acme), OrganizationKey.value (key globex)

    for order in [ [ acmeKey; globexKey ]; [ globexKey; acmeKey ] ] do
        let members = [ "application", "\"chrona-test\""; "accessToken", $"\"{access}\""; "refreshToken", $"\"{refresh}\"" ] @ [ for o in order -> "organization", $"\"{o}\"" ]
        let text = "{" + String.Join(",", members |> List.map (fun (k, v) -> $"\"{k}\":{v}")) + "}"
        let after, (response, audit) = answerT world (postJson chronaOrigin SwitchPath text)
        // Whichever the exchange read, it read one value: either the organization the person is in, or a denial.
        let granted = response.Status = 200
        Assert.True((granted && (tenancyOf response.Body |> activeLogin) = Some "acme") || (not granted && response.Body = encodeRefusal OrganizationAccessDenied), response.Body)
        Assert.Equal(granted, audit.Outcome = "switched")
        Assert.Empty(repositoryRequests after)

// ---------------------------------------------------------------------------
// The tenant context: no forgery, transplant or mutation yields another tenant.

let private flip (proof: string) (index: int) =
    let replacement = if proof[index] = 'A' then 'B' else 'A'
    proof.Substring(0, index) + string replacement + proof.Substring(index + 1)

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
[<Trait("Verifies", "FID-DATA-003")>]
let ``every claim and proof except the person's own genuine pair is tenant_context_invalid`` () =
    let both = split |> join acme hubot |> join globex octocat
    let world, mine = signedInBody octocat both
    let world, switched = answerT world (switchTo (OrganizationKey.value (key acme)) mine) |> fun (w, (r, _)) -> w, r
    let genuine = (presented (tenancyOf switched.Body)).Value
    let world, theirs = signedInBody hubot world
    let _, hubotSwitched = answerT world (switchTo (OrganizationKey.value (key acme)) theirs) |> fun (w, (r, _)) -> w, r
    let foreign = (presented (tenancyOf hubotSwitched.Body)).Value

    let claims = [ genuine.Claimed; OrganizationKey.value (key globex); OrganizationKey.value (key initech); "github-org:1"; "acme"; "" ]
    let proofs = [ genuine.Proof; foreign.Proof; ""; "AAAA"; String('A', 43); genuine.Proof + "A"; genuine.Proof.Substring 1 ]
    let mutated = [ for i in 0 .. genuine.Proof.Length - 1 -> flip genuine.Proof i ]
    let generated = corpus 20 (nonEmptyText 80) |> List.map snd

    let attempts =
        [ for claim in claims do
              for proof in proofs @ mutated @ generated -> { Claimed = claim; Proof = proof } ]
        |> List.filter (fun context -> context <> genuine)

    Assert.True(attempts.Length > 400)

    for context in attempts do
        let after, outcome = answerT world (refreshWith (Some context) mine)

        // A flipped last character can leave the encoded bytes equal (unused base64 bits); anything else must be refused.
        let equivalent = context.Claimed = genuine.Claimed && context.Proof.Length = genuine.Proof.Length && context.Proof.Substring(0, genuine.Proof.Length - 1) = genuine.Proof.Substring(0, genuine.Proof.Length - 1)

        if not equivalent then
            assertRefused TenantContextInvalid $"claim {context.Claimed} proof {context.Proof}" outcome
            Assert.Empty(repositoryRequests after)

    // The pair itself is accepted, so the refusals are about the pair and not the setup.
    let _, (accepted, _) = answerT world (refreshWith (Some genuine) mine)
    Assert.Equal(200, accepted.Status)

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
let ``a member cannot elect an organization they are not in, at sign-in, by a switch, or by a refresh`` () =
    let world, body = signedInBody octocat split
    // A switch to globex (hubot's) and to initech (no tenant): denied.
    for target in [ globex; initech ] do
        assertRefused OrganizationAccessDenied "switch" (snd (answerT world (switchTo (OrganizationKey.value (key target)) body)))

    // A person in no configured organization signs in to nothing.
    let nobody = github |> join initech octocat
    let _, response = signIn octocat nobody
    assertRefused OrganizationAccessDenied "sign-in" (response, { Operation = "token"; Application = Some "chrona-test"; Outcome = code OrganizationAccessDenied; Principal = None })

    // Membership is a provider fact: a pending invitation is not one.
    let invited = github |> invite acme octocat
    let _, pending = signIn octocat invited
    Assert.Equal(403, pending.Status)
    Assert.Equal(encodeRefusal OrganizationAccessDenied, pending.Body)

// ---------------------------------------------------------------------------
// There is no path that assigns anything.

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
let ``no path assigns a role, capability, membership or organization: every one but the five is not_found`` () =
    let world, body = signedInBody octocat split
    let access = (field "accessToken" body).Value

    let paths =
        [ "/v1/role"; "/v1/roles"; "/v1/roles/assign"; "/v1/admin"; "/v1/grant"; "/v1/grants"; "/v1/membership"; "/v1/memberships"; "/v1/members"
          "/v1/organization/members"; "/v1/organizations"; "/v1/tenant"; "/v1/tenants"; "/v1/permissions"; "/v1/invite"; "/v1/invitations"; "/v1/config"
          "/v1/configuration"; "/v1/applications"; "/v1/keys"; "/v1/introspect"; "/v1/token/admin"; "/admin"; "/roles"; "/v2/token"; "/v1/organization/" ]
        @ (corpus 20 (nonEmptyText 12) |> List.map (fun (_, t) -> "/v1/" + t))

    for path in paths do
        let request = Protocol.encodeSwitchRequest { Application = "chrona-test"; AccessToken = access; RefreshToken = None; Organization = OrganizationKey.value (key globex) }

        for verb in [ "POST"; "PUT"; "PATCH"; "DELETE" ] do
            let after, outcome = answerT world { postJson chronaOrigin path request with Method = verb }
            assertRefused NotFound $"{verb} {path}" outcome
            Assert.Equal(world.Requests.Length, after.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
let ``an override header or another application's origin does not change what a request is or whose it is`` () =
    let world, context = signedInAtGitHub chrona octocat split
    let genuine = tokenBody chrona context.Code verifier chrona.RedirectUris.Head

    // A method override or forwarding header is not read: the request stays the POST it is.
    for name, value in [ "X-HTTP-Method-Override", "GET"; "X-HTTP-Method", "DELETE"; "X-Forwarded-For", "127.0.0.1"; "X-Original-URL", "/v1/admin"; "X-Forwarded-Host", "summa.example" ] do
        let request = { postJson chronaOrigin TokenPath genuine with Headers = [ name, value ] @ (postJson chronaOrigin TokenPath genuine).Headers }
        let _, (response, audit) = answerT world request
        Assert.True((response.Status = 200 && audit.Outcome = "signed_in"), $"{name}: {response.Status}")

    // One application's body from another application's origin is not its caller.
    let summaBody = tokenBody summa context.Code verifier summa.RedirectUris.Head
    let after, outcome = answerT world (postJson chronaOrigin TokenPath summaBody)
    assertRefused OriginNotAllowed "summa body from chrona's origin" outcome
    Assert.Equal(world.Requests.Length, after.Requests.Length)
    let after, outcome = answerT world (postJson (Some "https://summa.example") TokenPath genuine)
    assertRefused OriginNotAllowed "chrona body from summa's origin" outcome
    Assert.Equal(world.Requests.Length, after.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-TEST-007")>]
[<Trait("Verifies", "FID-AUZ-008")>]
let ``a required-repository application cannot be signed in to by naming the repository in the request`` () =
    // hubot cannot read echelon-data/summa. Claiming the repository, an organization or a role does not change that.
    let world, context = signedInAtGitHub summa hubot (initial epoch)
    let genuine = tokenBody summa context.Code verifier summa.RedirectUris.Head
    let extended = "{\"requiredRepository\":\"\",\"repository\":\"hubot/own\",\"role\":\"admin\"," + genuine.TrimStart('{')
    let after, outcome = answerIn ExchangeFixture.configuration world (postJson (Some "https://summa.example") TokenPath extended)
    assertRefused Refusal.RepositoryAccessDenied "summa" outcome
    // The token GitHub issued for the attempt is revoked, not returned.
    Assert.All(after.AccessTokens, fun kv -> Assert.True kv.Value.Revoked)
