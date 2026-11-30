/// Wire `/v2`, the sealed refresh cookie, through the exchange against the
/// simulated provider (WI-0064, FID-SES-008, protocol section 7): no response
/// body carries a refresh token, every refresh sets a new cookie, a cookie
/// opens only for its own application and only under a key the operator
/// still holds, the CSRF and origin guards, and `/v1` as it was.
module Fides.Tests.SealedCookieExchangeTests

open System
open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.CookieJar

/// A second application on the exchange's site, so a cookie of one can be
/// presented for the other.
let private admin: Registration =
    { Application = "chrona-admin"
      Origins = [ "https://admin.chrona.example" ]
      RedirectUris = [ "https://admin.chrona.example/auth/callback" ]
      RequiredRepository = None
      Tenants = [] }

let private cookieDocument = ExchangeFixture.documentWith [ "sealingKey", JsonWrite.String fixtureSealingKeyReference; "exchangeOrigin", JsonWrite.String ExchangeFixture.cookieExchangeOrigin ] [ chrona; admin; summa ]

let private configuration =
    match Configuration.parse ExchangeFixture.catalog cookieDocument with
    | Ok configuration -> configuration
    | Error problems -> failwith (String.concat "; " problems)

let private sealingDocument = bindingKeysDocument fixtureSealingKey None

/// A secret store holding `sealing` under the sealing reference (or failing to
/// answer when it is `None`).
let private storeHolding (sealing: string option) (reference: string) =
    if reference = fixtureBindingKeyReference then Ok(bindingKeysDocument fixtureBindingKey None)
    elif reference = fixtureSealingKeyReference then (match sealing with | Some document -> Ok document | None -> Error())
    else Ok fixtureClientSecret

let private storeA = storeHolding (Some sealingDocument)

let private callWith (store: string -> Result<string, unit>) (config: Configuration) (world: World) (request: Service.HostRequest) =
    let world, (response, audit) = SimulatedHost.runStore store world (Service.handle config request)
    world, response, audit

let private call world request = callWith storeA configuration world request

let private json = [ "Content-Type", "application/json" ]

let private post (path: string) (origin: string option) (extra: (string * string) list) (body: string) : Service.HostRequest =
    { Method = "POST"
      Path = path
      Headers = json @ (origin |> Option.map (fun o -> [ "Origin", o ]) |> Option.defaultValue []) @ extra
      Body = body }

let private originOf (registration: Registration) = Some registration.Origins.Head
let private cookieNameOf (registration: Registration) = CookieSeal.cookieName (ApplicationId registration.Application)

let private header (name: string) (response: Service.HostResponse) =
    response.Headers |> List.tryFind (fun (k, _) -> String.Equals(k, name, StringComparison.OrdinalIgnoreCase)) |> Option.map snd

let private cookieOf (response: Service.HostResponse) =
    match setCookies response.Headers with
    | [ one ] -> parse one |> Option.get
    | other -> failwith $"expected one Set-Cookie, got {other.Length}"

let private errorOf (response: Service.HostResponse) = field "error" response.Body

/// A sign-in at `registration` with the given retention. Returns the world,
/// the response and the jar holding what the browser would keep.
let private signInWith (store: string -> Result<string, unit>) (retention: CookieRetention) (registration: Registration) (world: World) =
    let world, context = signedInAtGitHub registration octocat world

    let body =
        encodeTokenRequestV2
            retention
            { Application = registration.Application; Code = context.Code; CodeVerifier = verifier; RedirectUri = registration.RedirectUris.Head }

    let world, response, _ = callWith store configuration world (post V2.TokenPath (originOf registration) [] body)
    let jar = Jar()
    jar.Receive response.Headers
    world, response, jar

let private signIn retention registration world = signInWith storeA retention registration world

let private refreshBody (registration: Registration) =
    encodeRefreshRequestCookie { Application = registration.Application; RefreshToken = ""; Tenant = None }

let private refreshAs (registration: Registration) (cookieHeader: (string * string) list) (store: string -> Result<string, unit>) (world: World) =
    callWith store configuration world (post V2.RefreshPath (originOf registration) cookieHeader (refreshBody registration))

let private cookieHeader (registration: Registration) (jar: Jar) = jar.HeaderFor V2.RefreshPath |> fun h -> if registration.Application = "" then [] else h

let private revokeBody (registration: Registration) (accessToken: string) =
    encodeRevokeRequest { Application = registration.Application; AccessToken = accessToken; RefreshToken = None }

// ---------------------------------------------------------------------------
// /v2/token.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 sign-in sets one sealed HttpOnly cookie and returns no refresh token`` () =
    let _, response, jar = signIn CookieRetention.Session chrona (initial epoch)
    Assert.Equal(200, response.Status)
    let cookie = cookieOf response
    Assert.Equal(cookieNameOf chrona, cookie.Name)
    Assert.True cookie.HttpOnly
    Assert.True cookie.Secure
    Assert.Equal(Some "Strict", cookie.SameSite)
    Assert.Equal("/v2", cookie.Path)
    Assert.Equal(None, cookie.Domain)
    Assert.Equal(None, cookie.MaxAge)
    // Page script sees no cookie at all.
    Assert.Empty jar.ScriptVisible
    Assert.Single jar.Cookies |> ignore
    // The body keeps the access token and the end of the session, not the token.
    Assert.True((field "accessToken" response.Body).IsSome)
    Assert.True((field "refreshToken" response.Body).IsNone)
    Assert.True((field "refreshTokenExpiresAt" response.Body).IsSome)
    Assert.Contains("\"refreshTokenExpiresIn\":15811200", response.Body)

    for secret in [ "\"refreshToken\":"; "ghr_sim"; "fgb2" ] do
        Assert.DoesNotContain(secret, response.Body)
        Assert.DoesNotContain(secret, cookie.Value)

    Assert.Equal(Some "no-store", header "Cache-Control" response)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a persistent v2 sign-in gives the cookie the refresh token's remaining lifetime`` () =
    let _, response, _ = signIn CookieRetention.Persistent chrona (initial epoch)
    Assert.Equal(Some 15811200L, (cookieOf response).MaxAge)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 sign-in without a retention is a session cookie`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let body = tokenBody chrona context.Code verifier chrona.RedirectUris.Head
    let _, response, _ = call world (post V2.TokenPath (originOf chrona) [] body)
    Assert.Equal(200, response.Status)
    Assert.Equal(None, (cookieOf response).MaxAge)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``an unknown retention is malformed`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let body = (tokenBody chrona context.Code verifier chrona.RedirectUris.Head).TrimEnd('}') + ",\"retention\":\"forever\"}"
    let after, response, _ = call world (post V2.TokenPath (originOf chrona) [] body)
    Assert.Equal(400, response.Status)
    Assert.Equal(Some "malformed_request", errorOf response)
    Assert.Equal(world.Requests.Length, after.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``every seal draws a fresh nonce, so two sign-ins never share a cookie value or a nonce`` () =
    let _, first, _ = signIn CookieRetention.Session chrona (initial epoch)
    let _, second, _ = signIn CookieRetention.Session chrona (initial epoch)
    let parts (response: Service.HostResponse) = (cookieOf response).Value.Split('.')
    Assert.False(((parts first)[2] = (parts second)[2]))
    Assert.False(((cookieOf first).Value = (cookieOf second).Value))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a memory-retained v2 sign-in sets no cookie and returns the refresh token as in v1`` () =
    let _, response, jar = signIn CookieRetention.Memory chrona (initial epoch)
    Assert.Equal(200, response.Status)
    Assert.Empty(setCookies response.Headers)
    Assert.Empty jar.Cookies
    Assert.StartsWith("fgb2.", (field "refreshToken" response.Body).Value)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a memory-retained session refreshes through v2 from the body, with no cookie either way`` () =
    let world, response, _ = signIn CookieRetention.Memory chrona (initial epoch)
    let token = (field "refreshToken" response.Body).Value
    let world = advance (TimeSpan.FromHours 1.) world
    let body = encodeRefreshRequest { Application = "chrona-test"; RefreshToken = token; Tenant = None }
    let _, refreshed, _ = call world (post V2.RefreshPath (originOf chrona) [] body)
    Assert.Equal(200, refreshed.Status)
    Assert.Empty(setCookies refreshed.Headers)
    Assert.StartsWith("fgb2.", (field "refreshToken" refreshed.Body).Value)
    // A token that is not this application's is refused as in v1.
    let _, forged, _ = call world (post V2.RefreshPath (originOf chrona) [] (encodeRefreshRequest { Application = "chrona-test"; RefreshToken = "ghr_sim_forged"; Tenant = None }))
    Assert.Equal(Some "refresh_rejected", errorOf forged)

// ---------------------------------------------------------------------------
// /v2/refresh.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``every v2 refresh sets a new cookie and returns no refresh token, and the old cookie is single use`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let first = jar.Cookies.Head.Value
    let oldHeader = cookieHeader chrona jar
    let world = advance (TimeSpan.FromHours 1.) world
    let world, refreshed, _ = refreshAs chrona oldHeader storeA world
    Assert.Equal(200, refreshed.Status)
    let rotated = cookieOf refreshed
    Assert.False((rotated.Value = first))
    Assert.True rotated.HttpOnly
    Assert.Equal(None, rotated.MaxAge)
    Assert.True((field "refreshToken" refreshed.Body).IsNone)
    Assert.True((field "accessToken" refreshed.Body).IsSome)
    jar.Receive refreshed.Headers
    // The browser now holds the new cookie only; presenting the old one again
    // is a replay of a used refresh token, which the provider refuses.
    let _, replay, _ = refreshAs chrona oldHeader storeA world
    Assert.Equal(401, replay.Status)
    Assert.Equal(Some "refresh_rejected", errorOf replay)
    let _, again, _ = refreshAs chrona (cookieHeader chrona jar) storeA world
    Assert.Equal(200, again.Status)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a persistent cookie stays persistent across refreshes and a session cookie stays a session cookie`` () =
    let world, _, jar = signIn CookieRetention.Persistent chrona (initial epoch)
    let world = advance (TimeSpan.FromDays 1.) world
    let _, refreshed, _ = refreshAs chrona (cookieHeader chrona jar) storeA world
    Assert.Equal(200, refreshed.Status)
    // The provider's refresh token lasts six months from each refresh.
    Assert.Equal(Some 15811200L, (cookieOf refreshed).MaxAge)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``no cookie is cookie_missing and a cookie that does not open is cookie_invalid, without calling the provider`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let value = jar.Cookies.Head.Value
    let name = cookieNameOf chrona
    let flipped = value.Substring(0, value.Length - 2) + (if value.EndsWith "AA" then "BB" else "AA")

    let attempts =
        [ [], "cookie_missing"
          [ "Cookie", "unrelated=1" ], "cookie_missing"
          [ "Cookie", $"{name}=garbage" ], "cookie_invalid"
          [ "Cookie", $"{name}=" ], "cookie_invalid"
          [ "Cookie", $"{name}={flipped}" ], "cookie_invalid"
          [ "Cookie", $"{name}={value}; {name}={value}" ], "cookie_invalid"
          [ "Cookie", $"{name}=ghr_sim_0001" ], "cookie_invalid" ]

    for headers, expected in attempts do
        let after, response, audit = refreshAs chrona headers storeA world
        Assert.Equal(401, response.Status)
        Assert.Equal(Some expected, errorOf response)
        Assert.Equal(Some "no-store", header "Cache-Control" response)
        Assert.Equal(expected, audit.Outcome)
        Assert.Equal(world.Requests.Length, after.Requests.Length)
        Assert.Empty(setCookies response.Headers)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a cookie sealed for one application is refused for another, whatever it is called`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let value = jar.Cookies.Head.Value
    let before = world.Requests.Length
    // Presented as the admin application's own cookie: the associated data differs.
    let world, renamed, _ = refreshAs admin [ "Cookie", $"{cookieNameOf admin}={value}" ] storeA world
    Assert.Equal(Some "cookie_invalid", errorOf renamed)
    // Presented under its own name while the request names the admin application: not the admin's cookie.
    let world, missing, _ = refreshAs admin [ "Cookie", $"{cookieNameOf chrona}={value}" ] storeA world
    Assert.Equal(Some "cookie_missing", errorOf missing)
    Assert.Equal(before, world.Requests.Length)
    // The admin application's own cookie opens for it and not for chrona.
    let world, _, adminJar = signIn CookieRetention.Session admin world
    let world, forChrona, _ = refreshAs chrona [ "Cookie", $"{cookieNameOf chrona}={adminJar.Cookies.Head.Value}" ] storeA world
    Assert.Equal(Some "cookie_invalid", errorOf forChrona)
    let _, own, _ = refreshAs admin (adminJar.HeaderFor V2.RefreshPath) storeA world
    Assert.Equal(200, own.Status)
    Assert.Equal(cookieNameOf admin, (cookieOf own).Name)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a cookie past its own expiry does not open`` () =
    let world, _, jar = signIn CookieRetention.Persistent chrona (initial epoch)
    let world = advance (refreshLifetime + TimeSpan.FromSeconds 1.) world
    let _, response, _ = refreshAs chrona (cookieHeader chrona jar) storeA world
    Assert.Equal(Some "cookie_invalid", errorOf response)

// ---------------------------------------------------------------------------
// Key rotation.

let private keyA = "sealing-key-A-0123456789-0123456789-aaaa"
let private keyB = "sealing-key-B-0123456789-0123456789-bbbb"

let private under (current: string) (previous: string option) =
    storeHolding (Some(bindingKeysDocument current previous))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the sealing key rotates with an overlap: the previous key opens, the current key seals, and removing the previous key ends its cookies`` () =
    let world, _, jar = signInWith (under keyA None) CookieRetention.Session chrona (initial epoch)
    let issuedUnderA = jar.Cookies.Head.Value
    Assert.Contains(CookieSeal.keyId (Secret.create keyA), issuedUnderA)
    let world = advance (TimeSpan.FromHours 1.) world
    // During the overlap B seals and A still opens.
    let world, overlapped, _ = refreshAs chrona (jar.HeaderFor V2.RefreshPath) (under keyB (Some keyA)) world
    Assert.Equal(200, overlapped.Status)
    let rotated = (cookieOf overlapped).Value
    Assert.Contains(CookieSeal.keyId (Secret.create keyB), rotated)
    jar.Receive overlapped.Headers
    // After the overlap the new cookie opens under B alone.
    let world, afterOverlap, _ = refreshAs chrona (jar.HeaderFor V2.RefreshPath) (under keyB None) world
    Assert.Equal(200, afterOverlap.Status)
    // A cookie still sealed under A when A is removed no longer opens.
    let world, _, straggler = signInWith (under keyA None) CookieRetention.Session chrona world
    let before = world.Requests.Length
    let world, ended, _ = refreshAs chrona (straggler.HeaderFor V2.RefreshPath) (under keyB None) world
    Assert.Equal(401, ended.Status)
    Assert.Equal(Some "cookie_invalid", errorOf ended)
    Assert.Equal(before, world.Requests.Length)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``unusable or unreadable sealing keys refuse a sign-in as configuration_unavailable before the code is spent`` () =
    for store in [ storeHolding (Some(bindingKeysDocument "short" None)); storeHolding (Some "not json"); storeHolding (Some fixtureClientSecret); storeHolding None ] do
        let world, context = signedInAtGitHub chrona octocat (initial epoch)
        let body = encodeTokenRequestV2 CookieRetention.Session { Application = "chrona-test"; Code = context.Code; CodeVerifier = verifier; RedirectUri = chrona.RedirectUris.Head }
        let after, response, _ = callWith store configuration world (post V2.TokenPath (originOf chrona) [] body)
        Assert.Equal(500, response.Status)
        Assert.Equal(Some "configuration_unavailable", errorOf response)
        Assert.Empty(setCookies response.Headers)
        // The provider was never asked, so the code is still good.
        Assert.Equal(world.Requests.Length, after.Requests.Length)
        let _, retried, _ = call after (post V2.TokenPath (originOf chrona) [] body)
        Assert.Equal(200, retried.Status)

    // A refresh with unusable keys is refused the same way.
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let _, response, _ = refreshAs chrona (jar.HeaderFor V2.RefreshPath) (storeHolding None) world
    Assert.Equal(Some "configuration_unavailable", errorOf response)

// ---------------------------------------------------------------------------
// Sign-out.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``v2 revoke reads the cookie, deletes it whatever the answer, and ends the grant`` () =
    let world, signedIn, jar = signIn CookieRetention.Session chrona (initial epoch)
    let access = (field "accessToken" signedIn.Body).Value
    let world, revoked, _ = callWith storeA configuration world (post V2.RevokePath (originOf chrona) (jar.HeaderFor V2.RevokePath) (revokeBody chrona access))
    Assert.Equal(204, revoked.Status)
    let deleting = cookieOf revoked
    Assert.Equal(cookieNameOf chrona, deleting.Name)
    Assert.Equal(Some 0L, deleting.MaxAge)
    Assert.Equal("/v2", deleting.Path)
    jar.Receive revoked.Headers
    Assert.Empty jar.Cookies
    Assert.False(accessTokenValid access world)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 revoke without a usable cookie still deletes the cookie, and an access token not bound to the application is refused`` () =
    let world, signedIn, _ = signIn CookieRetention.Session chrona (initial epoch)
    let access = (field "accessToken" signedIn.Body).Value

    for headers in [ []; [ "Cookie", $"{cookieNameOf chrona}=garbage" ] ] do
        let after, response, _ = callWith storeA configuration world (post V2.RevokePath (originOf chrona) headers (revokeBody chrona access))
        Assert.Equal(403, response.Status)
        Assert.Equal(Some "grant_not_bound", errorOf response)
        Assert.Equal(Some 0L, (cookieOf response).MaxAge)
        Assert.True(accessTokenValid access after)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``v2 revoke-grant ends the whole grant through the cookie and deletes it`` () =
    let world, signedIn, jar = signIn CookieRetention.Session chrona (initial epoch)
    let access = (field "accessToken" signedIn.Body).Value
    let world, response, _ = callWith storeA configuration world (post V2.RevokeGrantPath (originOf chrona) (jar.HeaderFor V2.RevokeGrantPath) (revokeBody chrona access))
    Assert.Equal(204, response.Status)
    Assert.Equal(Some 0L, (cookieOf response).MaxAge)
    let _, refreshed, _ = refreshAs chrona (jar.HeaderFor V2.RefreshPath) storeA world
    Assert.Equal(Some "refresh_rejected", errorOf refreshed)

// ---------------------------------------------------------------------------
// CSRF, origin and content type.

let private tokenRequestFor (world: World) =
    let world, context = signedInAtGitHub chrona octocat world
    world, encodeTokenRequestV2 CookieRetention.Session { Application = "chrona-test"; Code = context.Code; CodeVerifier = verifier; RedirectUri = chrona.RedirectUris.Head }

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``v2 refuses a request whose origin is missing, unregistered or another application's, before touching the provider`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let before = world.Requests.Length

    for origin in [ None; Some "https://attacker.example"; Some "null"; Some "https://admin.chrona.example"; Some "https://chrona.example/"; Some "http://chrona.example" ] do
        let after, response, audit = callWith storeA configuration world (post V2.RefreshPath origin (jar.HeaderFor V2.RefreshPath) (refreshBody chrona))
        Assert.Equal(403, response.Status)
        Assert.Equal(Some "origin_not_allowed", errorOf response)
        Assert.Equal("origin_not_allowed", audit.Outcome)
        Assert.Equal(before, after.Requests.Length)
        Assert.Empty(setCookies response.Headers)
        Assert.True((header "Access-Control-Allow-Credentials" response).IsNone || origin = Some "https://admin.chrona.example")

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``v2 refuses a cross-site fetch by its Sec-Fetch-Site and accepts the same-site and same-origin ones`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let before = world.Requests.Length

    let crossSite = refreshAs chrona (jar.HeaderFor V2.RefreshPath @ [ "Sec-Fetch-Site", "cross-site" ]) storeA world
    let _, refused, _ = crossSite
    Assert.Equal(403, refused.Status)
    Assert.Equal(Some "origin_not_allowed", errorOf refused)
    let after, _, _ = crossSite
    Assert.Equal(before, after.Requests.Length)

    for site in [ "same-site"; "same-origin"; "none" ] do
        let _, allowed, _ = refreshAs chrona (jar.HeaderFor V2.RefreshPath @ [ "Sec-Fetch-Site", site ]) storeA world
        // Each attempt starts from the world before any refresh, so the token is unspent.
        Assert.Equal(200, allowed.Status)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``v2 accepts only a JSON body, never a form or plain-text one a cross-site form could send`` () =
    let world, body = tokenRequestFor (initial epoch)

    for contentType in [ "application/x-www-form-urlencoded"; "text/plain"; "multipart/form-data; boundary=x"; "" ] do
        let request = { post V2.TokenPath (originOf chrona) [] body with Headers = [ "Origin", chrona.Origins.Head; "Content-Type", contentType ] }
        let after, response, _ = callWith storeA configuration world request
        Assert.Equal(400, response.Status)
        Assert.Equal(Some "malformed_request", errorOf response)
        Assert.Equal(world.Requests.Length, after.Requests.Length)

    let noType = { post V2.TokenPath (originOf chrona) [] body with Headers = [ "Origin", chrona.Origins.Head ] }
    let _, response, _ = callWith storeA configuration world noType
    Assert.Equal(400, response.Status)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``there is no GET endpoint, and no verb but POST and OPTIONS reads the cookie`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)

    for verb in [ "GET"; "HEAD"; "PUT"; "PATCH"; "DELETE" ] do
        for path in V2.Paths do
            let request = { post path (originOf chrona) (jar.HeaderFor path) (refreshBody chrona) with Method = verb }
            let after, response, _ = callWith storeA configuration world request
            Assert.Equal(405, response.Status)
            Assert.Equal(world.Requests.Length, after.Requests.Length)
            Assert.Empty(setCookies response.Headers)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``CORS for v2 allows credentials for the one exact registered origin and never otherwise`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let _, refreshed, _ = refreshAs chrona (jar.HeaderFor V2.RefreshPath) storeA world
    Assert.Equal(Some "https://chrona.example", header "Access-Control-Allow-Origin" refreshed)
    Assert.Equal(Some "true", header "Access-Control-Allow-Credentials" refreshed)
    Assert.Equal(Some "Origin", header "Vary" refreshed)

    for path in V2.Paths do
        let preflight origin : Service.HostRequest = { Method = "OPTIONS"; Path = path; Headers = origin |> Option.map (fun o -> [ "Origin", o ]) |> Option.defaultValue []; Body = "" }
        let _, allowed, _ = callWith storeA configuration world (preflight (Some "https://admin.chrona.example"))
        Assert.Equal(204, allowed.Status)
        Assert.Equal(Some "https://admin.chrona.example", header "Access-Control-Allow-Origin" allowed)
        Assert.Equal(Some "true", header "Access-Control-Allow-Credentials" allowed)

        for origin in [ None; Some "https://attacker.example"; Some "*" ] do
            let _, denied, _ = callWith storeA configuration world (preflight origin)
            Assert.Equal(403, denied.Status)
            Assert.True((header "Access-Control-Allow-Origin" denied).IsNone)
            Assert.True((header "Access-Control-Allow-Credentials" denied).IsNone)

// ---------------------------------------------------------------------------
// Same site, and a deployment without a key.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``an application off the exchange's site is not served on v2 and still is on v1`` () =
    let world, context = signedInAtGitHub summa octocat (initial epoch)
    let world = world |> grantRead "echelon-data/summa" octocat

    let v2Body = encodeTokenRequestV2 CookieRetention.Session { Application = "summa-test"; Code = context.Code; CodeVerifier = verifier; RedirectUri = summa.RedirectUris.Head }
    let after, response, _ = call world (post V2.TokenPath (originOf summa) [] v2Body)
    Assert.Equal(404, response.Status)
    Assert.Equal(Some "not_found", errorOf response)
    Assert.Empty(setCookies response.Headers)
    Assert.Equal(world.Requests.Length, after.Requests.Length)

    let _, v1, _ = call world (post TokenPath (originOf summa) [] (tokenBody summa context.Code verifier summa.RedirectUris.Head))
    Assert.Equal(200, v1.Status)
    Assert.StartsWith("fgb2.", (field "refreshToken" v1.Body).Value)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a deployment without a sealing key serves nothing on v2, whatever the verb`` () =
    let world, body = tokenRequestFor (initial epoch)

    for verb in [ "POST"; "GET"; "OPTIONS"; "PUT" ] do
        for path in V2.Paths do
            let request = { post path (originOf chrona) [] body with Method = verb }
            let after, response, _ = callWith storeA ExchangeFixture.configuration world request
            Assert.Equal(404, response.Status)
            Assert.Equal(Some "not_found", errorOf response)
            Assert.Equal(world.Requests.Length, after.Requests.Length)

// ---------------------------------------------------------------------------
// /v1 alongside.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``v1 works exactly as before on an exchange that also serves v2`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let world, signedIn, _ = call world (post TokenPath (originOf chrona) [] (tokenBody chrona context.Code verifier chrona.RedirectUris.Head))
    Assert.Equal(200, signedIn.Status)
    let refresh = (field "refreshToken" signedIn.Body).Value
    Assert.StartsWith("fgb2.", refresh)
    Assert.Empty(setCookies signedIn.Headers)
    Assert.True((header "Access-Control-Allow-Credentials" signedIn).IsNone)
    Assert.Equal(Some "https://chrona.example", header "Access-Control-Allow-Origin" signedIn)

    let world = advance (TimeSpan.FromHours 1.) world
    let _, refreshed, _ = call world (post RefreshPath (originOf chrona) [] (encodeRefreshRequest { Application = "chrona-test"; RefreshToken = refresh; Tenant = None }))
    Assert.Equal(200, refreshed.Status)
    Assert.StartsWith("fgb2.", (field "refreshToken" refreshed.Body).Value)
    Assert.Empty(setCookies refreshed.Headers)

    // A v1 refresh ignores any cookie, and a v1 preflight allows no credentials.
    let preflight: Service.HostRequest = { Method = "OPTIONS"; Path = RefreshPath; Headers = [ "Origin", "https://chrona.example" ]; Body = "" }
    let _, answered, _ = call world preflight
    Assert.Equal(204, answered.Status)
    Assert.True((header "Access-Control-Allow-Credentials" answered).IsNone)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a cookie is not accepted as a refresh token on v1`` () =
    let world, _, jar = signIn CookieRetention.Session chrona (initial epoch)
    let value = jar.Cookies.Head.Value
    let body = encodeRefreshRequest { Application = "chrona-test"; RefreshToken = value; Tenant = None }
    let _, response, _ = call world (post RefreshPath (originOf chrona) (jar.HeaderFor V2.RefreshPath) body)
    Assert.Equal(401, response.Status)
    Assert.Equal(Some "refresh_rejected", errorOf response)
