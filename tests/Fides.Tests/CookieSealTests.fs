/// The sealed refresh cookie as a unit (WI-0064, FID-SES-008, protocol
/// section 7.3): the seal and unseal round trip, every way a value can fail
/// to open, the key overlap, the attributes of the `Set-Cookie` value and the
/// same-site rule. No exchange and no provider here.
module Fides.Tests.CookieSealTests

open System
open Xunit
open Fides
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios

let private keyA = "sealing-key-A-0123456789-0123456789-aaaa"
let private keyB = "sealing-key-B-0123456789-0123456789-bbbb"
let private keyC = "sealing-key-C-0123456789-0123456789-cccc"

let private keys (current: string) (previous: string option) : CookieSeal.SealingKeys =
    { Current = Secret.create current; Previous = previous |> Option.map Secret.create }

let private chronaId = ApplicationId "chrona-test"
let private otherId = ApplicationId "chrona-admin"
let private nonce (seed: byte) = Array.init CookieSeal.NonceLength (fun i -> byte i + seed)

let private contents: CookieSeal.Contents =
    { Application = chronaId
      RefreshToken = "fgb2.tagtagtag.tagtagtag.ghr_sim_secret_0001"
      ExpiresAt = epoch.AddDays 180.
      Persistent = false }

let private sealedUnder (held: CookieSeal.SealingKeys) = CookieSeal.sealWith (nonce 1uy) held contents

let private opens (held: CookieSeal.SealingKeys) (value: string) =
    CookieSeal.unseal held chronaId epoch value

let private reason (result: Result<CookieSeal.Contents, CookieSeal.Refusal>) =
    match result with
    | Error reason -> reason
    | Ok _ -> failwith "expected the value not to open"

// ---------------------------------------------------------------------------
// The round trip.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a sealed value opens to exactly what was sealed`` () =
    let value = sealedUnder (keys keyA None)
    Assert.Equal(Ok contents, opens (keys keyA None) value)
    let persistent = { contents with Persistent = true }
    Assert.Equal(Ok persistent, CookieSeal.unseal (keys keyA None) chronaId epoch (CookieSeal.sealWith (nonce 2uy) (keys keyA None) persistent))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the sealed value reveals neither the refresh token nor any part of it`` () =
    let value = sealedUnder (keys keyA None)
    Assert.StartsWith("fsc1.", value)

    for revealed in [ contents.RefreshToken; "ghr_sim_secret"; "fgb2"; "tagtag"; "chrona-test"; keyA ] do
        Assert.DoesNotContain(revealed, value)

    // Base64url alphabet and dots only, so it is a legal cookie value.
    Assert.Matches("^[A-Za-z0-9_.-]+$", value)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a fresh nonce gives a different value every time, and the same nonce is the caller's mistake`` () =
    let held = keys keyA None
    let values = [ for seed in 0uy .. 49uy -> CookieSeal.sealWith (nonce seed) held contents ]
    Assert.Equal(values.Length, (List.distinct values).Length)
    Assert.Throws<ArgumentException>(fun () -> CookieSeal.sealWith (Array.zeroCreate 8) held contents |> ignore) |> ignore

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the nonce effect draws twelve random bytes that differ between draws`` () =
    let draw () = snd (Effect.runWith (fun s _ -> s, HttpOutcome.Failed TransportFailure.Unreachable) (fun _ _ -> Error()) (fun () -> epoch) () (Effect.random CookieSeal.NonceLength))
    let first, second = draw (), draw ()
    Assert.Equal(CookieSeal.NonceLength, first.Length)
    Assert.False((first = second))

[<Fact>]
let ``a sealing key and its contents never print`` () =
    let held = keys keyA (Some keyB)
    Assert.DoesNotContain(keyA, sprintf "%A %O" held held.Current)
    Assert.DoesNotContain(keyB, sprintf "%A" held)

// ---------------------------------------------------------------------------
// Tampering and misuse.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a value with any changed byte does not open`` () =
    let held = keys keyA None
    let value = sealedUnder held
    let parts = value.Split('.')
    // Every part, flipped at its first and last character.
    for index in 1..3 do
        for position in [ 0; parts[index].Length - 1 ] do
            let flipped = parts[index].ToCharArray()
            flipped[position] <- (if flipped[position] = 'A' then 'B' else 'A')
            let altered = parts |> Array.mapi (fun i p -> if i = index then String(flipped) else p) |> String.concat "."
            Assert.True(Result.isError (opens held altered), $"part {index} position {position}")

    // Truncated, extended, empty, and not sealed at all.
    for broken in [ value.Substring(0, value.Length - 3); value + "A"; ""; "fsc1"; "fsc1..."; "not.a.sealed.value"; "ghr_sim_0001"; value.Replace("fsc1", "fsc2") ] do
        Assert.True(Result.isError (opens held broken), broken)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a value sealed for one application does not open for another, nor under another cookie name`` () =
    let held = keys keyA None
    let value = sealedUnder held
    // The same value presented as the other application's cookie: the associated data differs.
    Assert.Equal(CookieSeal.Failed, reason (CookieSeal.unseal held otherId epoch value))
    // Sealed for B under B's data, then presented for A.
    let forB = CookieSeal.sealWith (nonce 3uy) held { contents with Application = otherId }
    Assert.Equal(CookieSeal.Failed, reason (opens held forB))
    Assert.Equal("__Secure-fides-chrona-test", CookieSeal.cookieName chronaId)
    Assert.False((CookieSeal.cookieName chronaId = CookieSeal.cookieName otherId))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``an expired value does not open, and one second before expiry still does`` () =
    let held = keys keyA None
    let value = sealedUnder held
    Assert.True(Result.isOk (CookieSeal.unseal held chronaId (contents.ExpiresAt.AddSeconds -1.) value))
    Assert.Equal(CookieSeal.Expired, reason (CookieSeal.unseal held chronaId contents.ExpiresAt value))
    Assert.Equal(CookieSeal.Expired, reason (CookieSeal.unseal held chronaId (contents.ExpiresAt.AddDays 1.) value))

// ---------------------------------------------------------------------------
// Keys: parsing and rotation.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``sealing keys are read from the secret's document and anything else is unusable`` () =
    Assert.True(Result.isOk (CookieSeal.parseKeys (bindingKeysDocument keyA None)))
    Assert.True(Result.isOk (CookieSeal.parseKeys (bindingKeysDocument keyB (Some keyA))))

    for unusable in [ ""; "not json"; "{}"; "[]"; bindingKeysDocument "short" None; bindingKeysDocument keyA (Some "short"); fixtureClientSecret ] do
        Assert.True(Result.isError (CookieSeal.parseKeys unusable), unusable)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a key is named by an id that reveals nothing of it, and two keys have two ids`` () =
    let a, b = CookieSeal.keyId (Secret.create keyA), CookieSeal.keyId (Secret.create keyB)
    Assert.False((a = b))
    Assert.DoesNotContain("sealing-key", a)
    Assert.Equal(a, CookieSeal.keyId (Secret.create keyA))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``during the overlap the previous key still opens, new values use the current key, and removing it ends them`` () =
    let issuedUnderA = sealedUnder (keys keyA None)
    let overlap = keys keyB (Some keyA)
    Assert.Equal(Ok contents, opens overlap issuedUnderA)
    // A value sealed during the overlap carries B's id and opens under B alone.
    let sealedDuring = CookieSeal.sealWith (nonce 4uy) overlap contents
    Assert.Contains(CookieSeal.keyId (Secret.create keyB), sealedDuring)
    Assert.Equal(Ok contents, opens (keys keyB None) sealedDuring)
    // Removing the previous key signs out whoever still holds a value sealed under it.
    Assert.Equal(CookieSeal.UnknownKey, reason (opens (keys keyB None) issuedUnderA))
    // A key two rotations old is not accepted either.
    Assert.Equal(CookieSeal.UnknownKey, reason (opens (keys keyC (Some keyB)) issuedUnderA))

// ---------------------------------------------------------------------------
// The Set-Cookie value and the Cookie header.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a session cookie is Secure, HttpOnly, SameSite=Strict, host-only, on /v2 and has no lifetime`` () =
    let header = CookieSeal.setCookie chronaId "VALUE" None
    Assert.Equal("__Secure-fides-chrona-test=VALUE; Path=/v2; Secure; HttpOnly; SameSite=Strict", header)
    Assert.DoesNotContain("Domain", header)
    Assert.DoesNotContain("Max-Age", header)
    Assert.DoesNotContain("Expires", header)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a persistent cookie differs only by its Max-Age`` () =
    Assert.Equal("__Secure-fides-chrona-test=VALUE; Path=/v2; Secure; HttpOnly; SameSite=Strict; Max-Age=15811200", CookieSeal.setCookie chronaId "VALUE" (Some 15811200L))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the deleting cookie has the same name, path and attributes and ends at once`` () =
    let header = CookieSeal.deleteCookie chronaId
    Assert.StartsWith("__Secure-fides-chrona-test=; Path=/v2; Secure; HttpOnly; SameSite=Strict; Max-Age=0", header)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the application's cookie is found among others, and a repeated name is ambiguous`` () =
    let name = CookieSeal.cookieName chronaId
    Assert.Equal(Ok(Some "V"), CookieSeal.fromCookieHeader chronaId $"a=1; {name}=V; b=2")
    Assert.Equal(Ok None, CookieSeal.fromCookieHeader chronaId "a=1; b=2")
    // Another application's cookie, and a name that merely ends with ours, are not ours.
    Assert.Equal(Ok None, CookieSeal.fromCookieHeader chronaId $"{CookieSeal.cookieName otherId}=V; x{name}=W")
    Assert.Equal(Error(), CookieSeal.fromCookieHeader chronaId $"{name}=V; {name}=W")

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a value whose nonce or body has the wrong length is refused, never thrown on`` () =
    let held = keys keyA None
    let parts = (sealedUnder held).Split '.'
    let encoded (length: int) = Pkce.base64Url (Array.zeroCreate<byte> length)

    // The key id is right, so nothing but the length check stands before AES-GCM,
    // which throws on a nonce or tag of another size.
    for nonceLength, bodyLength in [ 11, 64; 13, 64; 0, 64; 12, 15; 12, 0 ] do
        let value = String.Join(".", [| parts[0]; parts[1]; encoded nonceLength; encoded bodyLength |])
        Assert.Equal(CookieSeal.NotSealed, reason (opens held value))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a cookie header part without a value is skipped, never thrown on`` () =
    let name = CookieSeal.cookieName chronaId
    Assert.Equal(Ok(Some "V"), CookieSeal.fromCookieHeader chronaId $"flag; ; =; {name}=V")
    Assert.Equal(Ok None, CookieSeal.fromCookieHeader chronaId name)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the shortest key is exactly 32 characters`` () =
    Assert.True(Result.isOk (CookieSeal.parseKeys (bindingKeysDocument (String('k', 32)) (Some(String('p', 32))))))
    Assert.True(Result.isError (CookieSeal.parseKeys (bindingKeysDocument (String('k', 31)) None)))

/// The value was computed outside Fides, in Python, from section 7.3 of the
/// protocol. It pins what a round trip cannot see, because sealing and opening
/// change together: the associated data, the derivation label and the key id.
/// If it stops opening, every cookie already issued stops opening too.
[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a value sealed by an independent implementation of the format opens, and ours equals it`` () =
    let held = keys "synthetic-sealing-key-0123456789" None

    let expected: CookieSeal.Contents =
        { Application = chronaId
          RefreshToken = "fgb2.tag.tag.synthetic"
          ExpiresAt = DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)
          Persistent = true }

    let elsewhere =
        "fsc1.uPhWPNbq.AQIDBAUGBwgJCgsM.l59LrNSc0ctNw9wgQjcIJ4SCPbOx47mhlM0JuxO1fAjE4Q9ayBaLUvXfK2hZHlnYaa35F0ZxD10hQVeje12am0VHaddeYswiDh33waVXrpI80gHDavE5E7e4wrIR1KEWqj7Bc3i90nAmfEQAqbXEXSgdahQ_DYTPs4Mvyryh"

    Assert.Equal(Ok expected, opens held elsewhere)
    Assert.Equal(elsewhere, CookieSeal.sealWith (nonce 1uy) held expected)

// ---------------------------------------------------------------------------
// Same site.

let private applicationAt (origins: string list) : Application =
    { Id = chronaId
      Provider = ProviderId "github"
      Origins = origins
      RedirectUris = [ "https://x.example/cb" ]
      RequiredRepository = None
      Client = "github"
      IsolationDomain = "github"
      Tenants = [] }

let private cookies (exchange: string) : CookieConfiguration = { SealingKey = SecretReference "ref"; ExchangeOrigin = exchange }

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``an application on the exchange's registrable domain is same-site, anything else is not`` () =
    let same origin = Configuration.sameSite (cookies "https://auth.echelonfoundry.com") (applicationAt [ origin ])
    Assert.True(same "https://app.echelonfoundry.com")
    Assert.True(same "https://echelonfoundry.com")
    Assert.True(same "https://deep.sub.echelonfoundry.com:8443")
    Assert.False(same "https://echelonfoundry.org")
    Assert.False(same "https://echelonfoundry.com.attacker.example")
    Assert.False(same "https://notechelonfoundry.com")
    // Every origin must be on the site, not just one.
    Assert.False(Configuration.sameSite (cookies "https://auth.echelonfoundry.com") (applicationAt [ "https://app.echelonfoundry.com"; "https://other.example" ]))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``hosts on a public suffix are cross-site to one another and cannot use v2`` () =
    let same exchange origin = Configuration.sameSite (cookies exchange) (applicationAt [ origin ])
    Assert.False(same "https://abc.execute-api.us-east-1.amazonaws.com" "https://def.cloudfront.net")
    Assert.False(same "https://one.cloudfront.net" "https://two.cloudfront.net")
    Assert.False(same "https://alice.github.io" "https://bob.github.io")
    Assert.True(same "https://alice.github.io" "https://alice.github.io")
    Assert.False(same "https://auth.one.co.uk" "https://app.two.co.uk")
    Assert.True(same "https://auth.one.co.uk" "https://app.one.co.uk")

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the cookie configuration is both keys or neither, and the exchange is on https`` () =
    let document (members: string) =
        $"""{{"bindingKey":"b",{members}"providers":{{"github":{{"clientId":"Iv23x","clientSecret":"s"}}}},"applications":[{{"id":"chrona-test","provider":"github","origins":["https://chrona.example"],"redirectUris":["https://chrona.example/cb"]}}]}}"""

    let parse members = Configuration.parse Fides.Acceptance.ExchangeFixture.catalog (document members)

    match parse "" with
    | Ok configuration -> Assert.True(configuration.Cookies.IsNone)
    | Error problems -> failwith (String.concat "; " problems)

    match parse """"sealingKey":"ref","exchangeOrigin":"https://auth.chrona.example",""" with
    | Ok configuration -> Assert.Equal(Some "https://auth.chrona.example", configuration.Cookies |> Option.map _.ExchangeOrigin)
    | Error problems -> failwith (String.concat "; " problems)

    for members in
        [ """"sealingKey":"ref","""
          """"exchangeOrigin":"https://auth.chrona.example","""
          """"sealingKey":"ref","exchangeOrigin":"http://auth.chrona.example","""
          """"sealingKey":"ref","exchangeOrigin":"https://auth.chrona.example/path","""
          """"sealingKey":"","exchangeOrigin":"https://auth.chrona.example",""" ] do
        Assert.True(Result.isError (parse members), members)
