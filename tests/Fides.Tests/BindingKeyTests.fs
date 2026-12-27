/// WI-0051: grant bindings are signed with an operator-held binding key, not
/// with a key derived from the provider client secret (DF-FIDES-2026-0017,
/// FID-AUZ-009). Rotating the client secret leaves every binding valid; the
/// binding key itself rotates with an overlap in which the previous key still
/// verifies.
module Fides.Tests.BindingKeyTests

open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios

let private keyA = "binding-key-A-0123456789-0123456789-aaaa"
let private keyB = "binding-key-B-0123456789-0123456789-bbbb"
let private keyC = "binding-key-C-0123456789-0123456789-cccc"

let private keys (current: string) (previous: string option) : GrantBinding.BindingKeys =
    { Current = Secret.create current; Previous = previous |> Option.map Secret.create }

let private credentials secret : ClientCredentials =
    { ClientId = fixtureClientId; ClientSecret = Secret.create<SecretKind.ClientSecret> secret }

let private chronaId = ApplicationId "chrona-test"

let private grant: TokenGrant =
    { AccessToken = Secret.create "ghu_sim_0001"
      AccessTokenExpiresAt = epoch.AddHours 8.
      RefreshToken = Secret.create "ghr_sim_0001"
      RefreshTokenExpiresAt = epoch.AddDays 180. }

let private bindWith (current: string) =
    Secret.reveal (GrantBinding.bind (keys current None) (credentials "client-secret-1") chronaId grant).RefreshToken

let private refreshableUnder (held: GrantBinding.BindingKeys) (token: string) =
    GrantBinding.refreshable Refuse held (credentials "client-secret-1") chronaId token |> Option.isSome

// ---------------------------------------------------------------------------
// The keys and how they are read.

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a binding is signed with the current key and verifies under it`` () =
    let token = bindWith keyA
    Assert.StartsWith("fgb2.", token)
    Assert.True(refreshableUnder (keys keyA None) token)
    Assert.False(refreshableUnder (keys keyB None) token)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``during the overlap the previous key still verifies, and a new binding is made with the current key`` () =
    let issuedUnderA = bindWith keyA
    let overlap = keys keyB (Some keyA)
    Assert.True(refreshableUnder overlap issuedUnderA)
    // A refresh re-binds under B, which the overlap and B alone both verify.
    let rebound = Secret.reveal (GrantBinding.bind overlap (credentials "client-secret-1") chronaId grant).RefreshToken
    Assert.True(refreshableUnder (keys keyB None) rebound)
    Assert.False(refreshableUnder (keys keyA None) rebound)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``once the previous key is removed a binding made under it is refused`` () =
    let issuedUnderA = bindWith keyA
    Assert.True(refreshableUnder (keys keyB (Some keyA)) issuedUnderA)
    Assert.False(refreshableUnder (keys keyB None) issuedUnderA)
    // A key two rotations old is not accepted either.
    Assert.False(refreshableUnder (keys keyC (Some keyB)) issuedUnderA)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a tampered binding is refused under every accepted key`` () =
    let held = keys keyB (Some keyA)
    let token = bindWith keyA
    let parts = token.Split('.', 4)
    // A flipped tag, a swapped provider token, and a token bound for revocation only.
    let flipped = String.concat "." [ parts[0]; (if parts[1].StartsWith "A" then "B" else "A") + parts[1].Substring 1; parts[2]; parts[3] ]
    Assert.False(refreshableUnder held flipped)
    Assert.False(refreshableUnder held (token.Replace("ghr_sim_0001", "ghr_sim_0002")))
    Assert.False(GrantBinding.revocable Refuse held (credentials "client-secret-1") chronaId "ghu_sim_0009" (Some token))
    Assert.False(GrantBinding.owns held (credentials "client-secret-1") chronaId "ghu_sim_0009" token)
    Assert.True(GrantBinding.owns held (credentials "client-secret-1") chronaId "ghu_sim_0001" token)
    // The previous generation (client-secret derived) is refused, never read as a bare provider token.
    Assert.False(GrantBinding.refreshable Accept held (credentials "client-secret-1") chronaId ("fgb1." + parts[1] + "." + parts[2] + "." + parts[3]) |> Option.isSome)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a tag made for refreshing is not a tag for revoking, even over the same token`` () =
    let same = { grant with AccessToken = Secret.create "same-token"; RefreshToken = Secret.create "same-token" }
    let bound = Secret.reveal (GrantBinding.bind (keys keyA None) (credentials "client-secret-1") chronaId same).RefreshToken

    match GrantBinding.read bound with
    | GrantBinding.Bound(refreshTag, accessTag, _) -> Assert.NotEqual<string>(refreshTag, accessTag)
    | other -> failwith $"expected a bound token, got {other}"

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a provider refresh token that contains dots survives binding whole`` () =
    let dotted = { grant with RefreshToken = Secret.create "header.payload.signature" }
    let held = keys keyA None
    let bound = Secret.reveal (GrantBinding.bind held (credentials "client-secret-1") chronaId dotted).RefreshToken
    Assert.Equal(Some(Secret.create "header.payload.signature"), GrantBinding.refreshable Refuse held (credentials "client-secret-1") chronaId bound)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a bound token with an empty part is malformed and one-character parts are not`` () =
    for broken in [ "fgb2..a.r"; "fgb2.t..r"; "fgb2.t.a." ] do
        Assert.Equal(GrantBinding.Malformed, GrantBinding.read broken)

    Assert.Equal(GrantBinding.Bound("t", "a", "r"), GrantBinding.read "fgb2.t.a.r")

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``the shortest binding key is exactly 32 characters`` () =
    Assert.True(Result.isOk (GrantBinding.parseKeys (bindingKeysDocument (String.replicate 32 "k") None)))
    Assert.True(Result.isError (GrantBinding.parseKeys (bindingKeysDocument (String.replicate 31 "k") None)))

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``rotating the client secret does not invalidate a binding`` () =
    let held = keys keyA None
    let token = Secret.reveal (GrantBinding.bind held (credentials "client-secret-1") chronaId grant).RefreshToken
    Assert.True((GrantBinding.refreshable Refuse held (credentials "client-secret-2-rotated") chronaId token).IsSome)
    Assert.True(GrantBinding.owns held (credentials "client-secret-2-rotated") chronaId "ghu_sim_0001" token)
    Assert.True(GrantBinding.revocable Refuse held (credentials "client-secret-2-rotated") chronaId "ghu_sim_0001" (Some token))

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``the key document is read strictly and its keys never print`` () =
    let parse = GrantBinding.parseKeys
    Assert.True(Result.isOk (parse (bindingKeysDocument keyA None)))
    Assert.True(Result.isOk (parse (bindingKeysDocument keyB (Some keyA))))
    // Missing, too short, not JSON, the wrong shape: all unusable.
    for unusable in [ ""; "not json"; "{}"; "[]"; bindingKeysDocument "short" None; bindingKeysDocument keyA (Some "short"); fixtureClientSecret ] do
        Assert.True(Result.isError (parse unusable), unusable)
    match parse (bindingKeysDocument keyB (Some keyA)) with
    | Ok parsed ->
        Assert.DoesNotContain(keyB, sprintf "%A %O" parsed parsed.Current)
        Assert.DoesNotContain(keyA, sprintf "%A" parsed)
    | Error() -> Assert.Fail "expected keys"

// ---------------------------------------------------------------------------
// Through the exchange, with a secret store the test controls.

let private fieldOf name body = field name body |> Option.get

let private post path body : Service.HostRequest =
    { Method = "POST"
      Path = path
      Headers = [ "Content-Type", "application/json"; "Origin", chrona.Origins.Head ]
      Body = body }

let private storeHolding (binding: string) (reference: string) =
    if reference = fixtureBindingKeyReference then Ok binding else Ok fixtureClientSecret

let private call store world request =
    let world, (response, _) =
        SimulatedHost.runStore store world (Service.handle ExchangeFixture.configuration request)

    world, response

let private signInWith store =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let world, response = call store world (post TokenPath (tokenBody chrona context.Code verifier chrona.RedirectUris.Head))
    Assert.Equal(200, response.Status)
    world, fieldOf "refreshToken" response.Body


let private refresh store world token =
    call store world (post RefreshPath (JsonWrite.render (JsonWrite.Object [ "application", JsonWrite.String "chrona-test"; "refreshToken", JsonWrite.String token ])))

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
[<Trait("Verifies", "FID-OPS-014")>]
let ``a session survives a binding-key rotation through the overlap and ends only when the old key is dropped`` () =
    let world, token = signInWith (storeHolding (bindingKeysDocument keyA None))
    Assert.StartsWith("fgb2.", token)
    // Overlap: B signs, A still verifies.
    let overlap = storeHolding (bindingKeysDocument keyB (Some keyA))
    let world, refreshed = refresh overlap world token
    Assert.Equal(200, refreshed.Status)
    let rebound = fieldOf "refreshToken" refreshed.Body
    Assert.NotEqual<string>(token, rebound)
    // Previous key removed: the old token is refused, the re-bound one lives on.
    let afterOverlap = storeHolding (bindingKeysDocument keyB None)
    let _, old = refresh afterOverlap world token
    Assert.Equal(401, old.Status)
    Assert.Equal(Some "refresh_rejected", field "error" old.Body)
    let _, kept = refresh afterOverlap world rebound
    Assert.Equal(200, kept.Status)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
[<Trait("Verifies", "FID-OPS-014")>]
let ``a changed client secret in the store leaves existing sessions signed in`` () =
    let world, token = signInWith (storeHolding (bindingKeysDocument keyA None))
    // GitHub's App gets a new client secret and the store holds it; the binding keys are untouched.
    let rotatedSecret = "rotated-client-secret-not-real-0001"
    let rotated reference = if reference = fixtureBindingKeyReference then Ok(bindingKeysDocument keyA None) else Ok rotatedSecret
    let _, refreshed = refresh rotated { world with ClientSecret = rotatedSecret } token
    Assert.Equal(200, refreshed.Status)

[<Fact>]
[<Trait("Verifies", "FID-OPS-003")>]
let ``an unavailable or unusable binding-key secret is configuration_unavailable and discloses nothing`` () =
    let world, token = signInWith (storeHolding (bindingKeysDocument keyA None))
    let assertUnavailable store =
        let _, response = refresh store world token
        Assert.Equal(500, response.Status)
        Assert.Equal(Some "configuration_unavailable", field "error" response.Body)
        for secret in [ keyA; fixtureClientSecret ] do
            Assert.DoesNotContain(secret, response.Body)
    assertUnavailable (fun reference -> if reference = fixtureBindingKeyReference then Error() else Ok fixtureClientSecret)
    assertUnavailable (storeHolding "not json")
    assertUnavailable (storeHolding (bindingKeysDocument "short" None))

[<Fact>]
[<Trait("Verifies", "FID-AUZ-009")>]
let ``a configuration without a binding key is refused`` () =
    let document = """{"providers":{"github":{"clientId":"Iv23x","clientSecret":"ref"}},"applications":[]}"""

    match Configuration.parse ExchangeFixture.catalog document with
    | Ok _ -> Assert.Fail "a configuration without bindingKey must be refused"
    | Error problems -> Assert.Contains(problems, fun p -> p.Contains "bindingKey")
