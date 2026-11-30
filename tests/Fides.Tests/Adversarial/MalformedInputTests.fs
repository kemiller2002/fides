/// FID-TEST-008: malformed-input tests over the callback query and every
/// exchange endpoint. Inputs are generated from a fixed seed set
/// (Generators.seeds) so every build runs the same ones and a failure names the
/// seed that found it. A malformed input is refused with a specific code and
/// reaches neither the provider nor yields a token; the generated valid
/// requests succeed as the positive control.
module Fides.Tests.Adversarial.MalformedInputTests

open System
open Xunit
open Fides
open Fides.Client
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser
open Fides.Tests.Adversarial
open Fides.Tests.Adversarial.Generators
open Fides.Tests.Adversarial.Support

let private exchangeConfiguration = ExchangeFixture.configuration
let private registered = registrations |> List.map _.Application
let private origin = Some "https://chrona.example"
let private fresh = initial epoch

let private answer world request = answerIn exchangeConfiguration world request

/// The five endpoints, with the fields each requires and a valid example.
let private endpoints =
    [ TokenPath, [ "application", "chrona-test"; "code", "sim-code-0001"; "codeVerifier", verifier; "redirectUri", "https://chrona.example/auth/callback" ]
      RefreshPath, [ "application", "chrona-test"; "refreshToken", "refresh" ]
      RevokePath, [ "application", "chrona-test"; "accessToken", "access"; "refreshToken", "refresh" ]
      SwitchPath, [ "application", "chrona-test"; "accessToken", "access"; "organization", "github-org:9919" ]
      RevokeGrantPath, [ "application", "chrona-test"; "accessToken", "access"; "refreshToken", "refresh" ] ]

let private required (fields: (string * string) list) =
    // `refreshToken` is optional on revoke and switch, so it is never what makes a body malformed there.
    fields |> List.map fst |> List.filter (fun name -> name <> "refreshToken" || fields.Length = 2)

// ---------------------------------------------------------------------------
// Positive control: generated valid requests succeed.

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``generated valid sign-ins, refreshes and revocations succeed against the simulator`` () =
    for seed, codeVerifier in corpus 8 validVerifier do
        let world, code = authorize octocat chrona.RedirectUris.Head (challengeOf codeVerifier) fresh
        let world, (signedIn, audit) = answer world (postJson origin TokenPath (tokenBody chrona code codeVerifier chrona.RedirectUris.Head))
        Assert.True((signedIn.Status = 200), $"seed {seed}: {signedIn.Body}")
        Assert.Equal("signed_in", audit.Outcome)
        let access = field "accessToken" signedIn.Body |> Option.get
        let refresh = field "refreshToken" signedIn.Body |> Option.get
        let world, (refreshed, _) = answer world (postJson origin RefreshPath (Protocol.encodeRefreshRequest { Application = "chrona-test"; RefreshToken = refresh; Tenant = None }))
        Assert.True((refreshed.Status = 200), $"seed {seed}: {refreshed.Body}")
        let access2 = field "accessToken" refreshed.Body |> Option.get
        let refresh2 = field "refreshToken" refreshed.Body |> Option.get
        let world, (revoked, _) = answer world (postJson origin RevokePath (Protocol.encodeRevokeRequest { Application = "chrona-test"; AccessToken = access2; RefreshToken = Some refresh2 }))
        Assert.True((revoked.Status = 204), $"seed {seed}: {revoked.Body}")
        Assert.False(accessTokenValid access2 world)
        Assert.NotEmpty access

// ---------------------------------------------------------------------------
// Every endpoint refuses every malformed body, and nothing reaches GitHub.

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-EXC-001")>]
let ``a malformed body to any endpoint is malformed_request, with no provider call and no token`` () =
    for path, valid in endpoints do
        for seed, (mutation, body) in corpus 40 (malformedBody (required valid) valid) do
            let after, outcome = answer fresh (postJson origin path body)
            assertRefused MalformedRequest $"{path} seed {seed} {mutation}" outcome
            assertAuditClean registered (snd outcome)
            Assert.True((providerCalls fresh after = 0), $"{path} seed {seed} {mutation} reached the provider")

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``a body that is not declared JSON, or too large, is refused whatever the endpoint`` () =
    for path, valid in endpoints do
        let body = Generators.render (JObject [ for k, v in valid -> k, JString v ])

        for contentType in [ None; Some ""; Some "text/plain"; Some "application/x-www-form-urlencoded"; Some "multipart/form-data"; Some "text/json"; Some "application/xml" ] do
            let headers = [ "Origin", "https://chrona.example" ] @ (contentType |> Option.map (fun t -> [ "Content-Type", t ]) |> Option.defaultValue [])
            let after, outcome = answer fresh { Method = "POST"; Path = path; Headers = headers; Body = body }
            assertRefused MalformedRequest $"{path} content type {contentType}" outcome
            Assert.Equal(0, providerCalls fresh after)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``the 8 KiB body limit is in bytes, and exactly at the limit is read`` () =
    let padded (character: string) (count: int) =
        Generators.render (JObject [ "application", JString "unknown-application"; "code", JString "c"; "codeVerifier", JString verifier; "redirectUri", JString "r"; "pad", JString(String.replicate count character) ])

    let size (body: string) = Text.Encoding.UTF8.GetByteCount body
    let baseline = size (padded "x" 0)
    let exactly = padded "x" (MaxBodyBytes - baseline)
    Assert.Equal(MaxBodyBytes, size exactly)
    // At the limit the body is read, and refused for what it names, not for its size.
    assertRefused UnknownApplication "at the limit" (snd (answer fresh (postJson origin TokenPath exactly)))
    // One byte over is refused unread.
    let over = padded "x" (MaxBodyBytes - baseline + 1)
    Assert.Equal(MaxBodyBytes + 1, size over)
    let after, outcome = answer fresh (postJson origin TokenPath over)
    assertRefused MalformedRequest "one byte over" outcome
    Assert.Equal(0, providerCalls fresh after)
    // Multi-byte text counts by its bytes: fewer characters than the limit, more bytes.
    let wide = padded "é" (MaxBodyBytes / 2)
    Assert.True(wide.Length < MaxBodyBytes && size wide > MaxBodyBytes)
    assertRefused MalformedRequest "multi-byte" (snd (answer fresh (postJson origin TokenPath wide)))

// ---------------------------------------------------------------------------
// Well-formed bodies with hostile values stop at the first check that names them.

let private tokenWith (application: string) (code: string) (codeVerifier: string) (redirectUri: string) =
    Protocol.encodeTokenRequest { Application = application; Code = code; CodeVerifier = codeVerifier; RedirectUri = redirectUri }

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``a hostile application name is unknown_application and nothing is sent to the provider`` () =
    for seed, name in corpus 30 (nonEmptyText 80) do
        if not (List.contains name registered) then
            let after, outcome = answer fresh (postJson origin TokenPath (tokenWith name "c" verifier "https://chrona.example/auth/callback"))
            assertRefused UnknownApplication $"seed {seed}" outcome
            // The audit record does not carry the name, so it cannot carry an injected line.
            Assert.Equal(None, (snd outcome).Application)
            Assert.Equal(0, providerCalls fresh after)
            // CORS answers only a registered origin, with that origin, never a wildcard.
            for name, value in (fst outcome).Headers do
                if name = "Access-Control-Allow-Origin" then Assert.Equal("https://chrona.example", value)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``a hostile redirect URI is redirect_uri_not_allowed and nothing is sent to the provider`` () =
    for seed, redirect in corpus 30 anyText do
        if redirect <> "https://chrona.example/auth/callback" then
            let body = tokenWith "chrona-test" "c" verifier redirect
            let after, outcome = answer fresh (postJson origin TokenPath body)
            // An empty value is no value, and a body over the limit is refused unread.
            let refusal = if redirect = "" || Text.Encoding.UTF8.GetByteCount body > MaxBodyBytes then MalformedRequest else RedirectUriNotAllowed
            assertRefused refusal $"seed {seed}" outcome

            Assert.Equal(0, providerCalls fresh after)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``a code verifier that is not a PKCE verifier is invalid_code_verifier and nothing is sent to the provider`` () =
    for seed, candidate in corpus 40 invalidVerifier do
        if candidate <> "" then
            let after, outcome = answer fresh (postJson origin TokenPath (tokenWith "chrona-test" "c" candidate "https://chrona.example/auth/callback"))
            assertRefused InvalidCodeVerifier $"seed {seed} ({candidate.Length} chars)" outcome
            Assert.Equal(0, providerCalls fresh after)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``an origin that is not registered is origin_not_allowed with no CORS headers, whatever it holds`` () =
    for seed, hostile in corpus 40 anyText do
        let body = tokenWith "chrona-test" "c" verifier "https://chrona.example/auth/callback"
        let request = { postJson None TokenPath body with Headers = [ "Content-Type", "application/json"; "Origin", hostile ] }
        let after, outcome = answer fresh request
        assertRefused OriginNotAllowed $"seed {seed}" outcome
        Assert.Equal(None, (fst outcome).Headers |> List.tryFind (fun (k, _) -> k.StartsWith "Access-Control"))
        Assert.Equal(0, providerCalls fresh after)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``a code the provider has not issued is code_rejected, sent as one form value and never as extra parameters`` () =
    for seed, hostileCode in corpus 30 (nonEmptyText 300) do
        let world, code = authorize octocat chrona.RedirectUris.Head (challengeOf verifier) fresh
        let after, outcome = answer world (postJson origin TokenPath (tokenWith "chrona-test" hostileCode verifier chrona.RedirectUris.Head))
        assertRefused CodeRejected $"seed {seed}" outcome
        // Exactly one request reached GitHub: the code exchange, with the
        // generated text as the value of `code` and no parameter of its own.
        let sent = after.Requests |> List.skip world.Requests.Length |> List.exactlyOne
        let form = formOf sent.Body
        Assert.Equal<string list>([ "client_id"; "client_secret"; "code"; "code_verifier"; "redirect_uri" ], form |> List.map fst |> List.sort)
        Assert.Equal(hostileCode, form |> List.find (fst >> (=) "code") |> snd)
        // The real code is still unused: nothing the attacker sent spent it.
        Assert.False after.Codes[code].Used

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``a refresh or revocation with a token the exchange never bound is refused before the provider is called`` () =
    for seed, (first, second) in corpus 30 (gen { let! a = nonEmptyText 120 in let! b = nonEmptyText 120 in return a, b }) do
        let refresh = Protocol.encodeRefreshRequest { Application = "chrona-test"; RefreshToken = first; Tenant = None }
        let after, outcome = answer fresh (postJson origin RefreshPath refresh)
        assertRefused RefreshRejected $"refresh seed {seed}" outcome
        Assert.Equal(0, providerCalls fresh after)

        for path in [ RevokePath; RevokeGrantPath ] do
            let revoke = Protocol.encodeRevokeRequest { Application = "chrona-test"; AccessToken = first; RefreshToken = Some second }
            let after, outcome = answer fresh (postJson origin path revoke)
            assertRefused GrantNotBound $"{path} seed {seed}" outcome
            Assert.Equal(0, providerCalls fresh after)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``an unknown path or method is not_found or method_not_allowed, whatever it holds`` () =
    for seed, path in corpus 30 (text 40) do
        if not (endpoints |> List.exists (fun (p, _) -> p = path)) then
            let after, outcome = answer fresh (postJson origin ("/" + path) "{}")
            assertRefused NotFound $"seed {seed}" outcome
            Assert.Equal(0, providerCalls fresh after)

    for path in [ "/v1/token/"; "/v1//token"; "/V1/TOKEN"; "/v1/token?x=1"; "/v1/token#x"; "/v1/token%2f"; "/v1/../v1/token"; "/v1/tokens"; "/" ] do
        assertRefused NotFound path (snd (answer fresh (postJson origin path "{}")))

    for path, valid in endpoints do
        for verb in [ "GET"; "PUT"; "DELETE"; "PATCH"; "HEAD"; "TRACE"; "CONNECT"; "PROPFIND" ] do
            let after, outcome = answer fresh { Method = verb; Path = path; Headers = [ "Origin", "https://chrona.example" ]; Body = Generators.render (JObject [ for k, v in valid -> k, JString v ]) }
            assertRefused MethodNotAllowed $"{verb} {path}" outcome
            Assert.Equal(0, providerCalls fresh after)

// ---------------------------------------------------------------------------
// Organization and tenant fields.

let private tenantWorld = Fides.Acceptance.TenantWorld.github |> join acme octocat |> join globex octocat

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``an organization that is not a provider key is malformed_request, and no repository is asked about`` () =
    let world, context = signedInAtGitHub chrona octocat tenantWorld
    let world, (signedIn, _) = answerIn Fides.Acceptance.TenantWorld.configuration world (postJson origin TokenPath (tokenBody chrona context.Code verifier chrona.RedirectUris.Head))
    let access = field "accessToken" signedIn.Body |> Option.get
    let refresh = field "refreshToken" signedIn.Body

    let accepted = [ "github-org:9919"; "github-org:7788" ]

    // Digits that are not the ASCII digits of an id: another script, full-width, signs and exponents.
    let lookalikes = [ "github-org:٩٩١٩"; "github-org:９９１９"; "github-org:+9919"; "github-org:9919 "; "github-org: 9919"; "github-org:9.919e3"; "github-org:0x26ef" ]

    let hostile = corpus 30 anyText @ (lookalikes |> List.map (fun l -> 0UL, l))

    for seed, candidate in hostile do
        if not (List.contains candidate accepted) then
            let request = Protocol.encodeSwitchRequest { Application = "chrona-test"; AccessToken = access; RefreshToken = refresh; Organization = candidate }
            let after, outcome = answerIn Fides.Acceptance.TenantWorld.configuration world (postJson origin SwitchPath request)

            if candidate = "" then
                assertRefused MalformedRequest $"seed {seed}" outcome
            else
                // A key that parses to an organization the person is not in is a denial; any other text is malformed.
                let refusal = if (fst outcome).Status = 403 then OrganizationAccessDenied else MalformedRequest
                assertRefused refusal $"seed {seed} {candidate}" outcome

            Assert.Empty(Fides.Tests.TenantFixture.repositoryRequests after)

// ---------------------------------------------------------------------------
// Regression: half of a surrogate pair written as an escape (found by the
// generated bodies above). `JsonElement.GetString` throws for it, and the
// readers let the exception through, so the exchange answered 500
// `internal_error` and raised a fault for a request that is simply malformed.

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-EXC-001")>]
let ``a string holding half a surrogate pair is no text at all, not an exception`` () =
    for half in [ "\\ud800"; "\\udc00"; "\\udbff"; "\\udfff"; "a\\ud83dz"; "\\ud800\\ud800" ] do
        let body = $"{{\"name\":\"{half}\",\"names\":[\"{half}\"],\"ok\":\"fine\"}}"
        Assert.Equal(Some None, JsonRead.object (fun root -> Some(JsonRead.string "name" root)) body)
        Assert.Equal(Some None, JsonRead.object (fun root -> Some(JsonRead.strings "names" root)) body)
        Assert.Equal(Some(Some "fine"), JsonRead.object (fun root -> Some(JsonRead.string "ok" root)) body)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-EXC-001")>]
let ``a required field holding half a surrogate pair is malformed_request on every endpoint, never internal_error`` () =
    for path, valid in endpoints do
        for field, _ in valid do
            let members = [ for k, v in valid -> if k = field then $"\"{k}\":\"\\ud800\"" else $"\"{k}\":\"{v}\"" ]
            let body = "{" + String.Join(",", members) + "}"
            let after, outcome = answer fresh (postJson origin path body)

            // `refreshToken` is optional on revoke, revoke-grant and switch: unreadable, it
            // is absent, and the request is refused later, for what it then lacks.
            let refusal =
                match path, field with
                | p, "refreshToken" when p = RevokePath || p = RevokeGrantPath -> GrantNotBound
                | p, "refreshToken" when p = SwitchPath -> OrganizationAccessDenied
                | _ -> MalformedRequest

            assertRefused refusal $"{path} {field}" outcome
            Assert.Equal(0, providerCalls fresh after)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
let ``a request with extra members, even one named by half a surrogate pair, is read as if they were absent`` () =
    let world, code = authorize octocat chrona.RedirectUris.Head (challengeOf verifier) fresh
    let genuine = tokenBody chrona code verifier chrona.RedirectUris.Head
    let extended = "{\"\\ud800\":\"x\",\"role\":\"admin\",\"scope\":\"repo\"," + genuine.TrimStart('{')
    let _, (response, audit) = answer world (postJson origin TokenPath extended)
    Assert.Equal(200, response.Status)
    Assert.Equal("signed_in", audit.Outcome)

// ---------------------------------------------------------------------------
// The callback query, read by the client against the tab's pending sign-in.

let private pendingOf (browser: Browser) =
    Codec.decodePending browser.Tab["fides.chrona-test.pending"] |> Option.get

/// A client with one sign-in started, and the exchange stubbed to refuse any
/// code with `code_rejected`; what it was sent is `browser.Posted`.
let private started () =
    let browser = Browser(epoch, fun _ _ -> respond 400 (encodeRefusal CodeRejected))
    let client = FidesClient.create configuration catalog browser.Ports
    run (client.SignIn MemoryOnly) |> ignore
    browser, client, (pendingOf browser).State

/// A name of a query parameter: the real ones, near misses, and noise.
let private queryName =
    oneOf [ elements [ "state"; "code"; "error"; "error_description"; "STATE"; "State"; "state "; " state"; "stat"; "states"; "state\u0000" ]; nonEmptyText 12 ]

/// A query that does not carry the real state in its first `state` parameter:
/// no state, a wrong one, a near miss of the real one, or the real one only after a wrong one.
let private queryWithoutState (real: string) : Gen<(string * string) list> =
    let nearMisses =
        [ real.ToUpperInvariant(); real.ToLowerInvariant() + "x"; " " + real; real + " "; real.Substring(1); real.Substring(0, real.Length - 1); real + real; real.Replace('A', 'B') ]
        |> List.filter ((<>) real)

    let wrongState = oneOf [ anyText; elements nearMisses ]

    gen {
        let! others = listOf 0 5 (gen { let! name = queryName in let! value = anyText in return name, value } |> map (fun (n, v) -> if n = "state" then "x", v else n, v))
        let! wrong = wrongState
        let! shape = between 0 3

        match shape with
        | 0 -> return others
        | 1 -> return ("state", wrong) :: others
        | 2 -> return ("state", wrong) :: ("state", real) :: others
        | _ -> return others @ [ "state", wrong ]
    }
    |> map (fun query -> if query |> List.tryFind (fst >> (=) "state") |> Option.exists (fun (_, v) -> v = real) then [ "state", "wrong" ] else query)

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-IDN-004")>]
let ``a callback with no pending sign-in is state_invalid whatever it carries, and the exchange is never called`` () =
    for seed, query in corpus 40 (listOf 0 6 (gen { let! n = queryName in let! v = anyText in return n, v })) do
        let browser = Browser(epoch, noExchange)
        let client = FidesClient.create configuration catalog browser.Ports
        Assert.True((CallbackOutcome.code (run (client.CompleteCallback query)) = "state_invalid"), $"seed {seed}")
        Assert.Empty browser.Posted

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-IDN-004")>]
let ``a callback whose first state is not the pending one is state_invalid, calls nothing, and spends the pending sign-in`` () =
    let _, _, real = started ()

    for seed, query in corpus 60 (queryWithoutState real) do
        let browser, client, real = started ()
        let outcome = run (client.CompleteCallback query)
        Assert.True((CallbackOutcome.code outcome = "state_invalid"), $"seed {seed}: {CallbackOutcome.code outcome} for {query}")
        Assert.Empty browser.Posted
        Assert.Equal("signed_out", SessionState.code (client.State()))
        // The genuine callback now finds nothing pending: a callback is never replayable.
        let replay = run (client.CompleteCallback [ "code", "c"; "state", real ])
        Assert.Equal("state_invalid", CallbackOutcome.code replay)
        Assert.Empty browser.Posted

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-IDN-004")>]
let ``a callback with the right state but an error or no code is provider_denied and calls nothing`` () =
    for seed, (errorName, errorValue, extra) in corpus 40 (gen { let! v = anyText in let! n = elements [ "error"; "error"; "code" ] in let! e = listOf 0 3 (gen { let! n = elements [ "error_description"; "error_uri"; "x" ] in let! v = anyText in return n, v }) in return n, v, e }) do
        let browser, client, real = started ()
        // Either an error with or without a code, or neither.
        let query =
            match errorName with
            | "code" -> [ "state", real ] @ extra
            | _ -> [ "state", real; "error", errorValue; "code", "would-be-a-code" ] @ extra

        let outcome = run (client.CompleteCallback query)
        Assert.True((CallbackOutcome.code outcome = "provider_denied"), $"seed {seed}: {CallbackOutcome.code outcome}")
        Assert.Empty browser.Posted
        Assert.Equal("signed_out", SessionState.code (client.State()))

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-IDN-004")>]
let ``a callback that is a minute past its ten minutes is state_expired and calls nothing`` () =
    for offset in [ TimeSpan.FromMinutes 10. + TimeSpan.FromSeconds 1.; TimeSpan.FromHours 1.; TimeSpan.FromDays 400.; TimeSpan.FromSeconds -1. ] do
        let browser, client, real = started ()
        browser.Now <- epoch + offset
        let outcome = run (client.CompleteCallback [ "state", real; "code", "c" ])
        // A clock that moved back is not a pending sign-in either.
        Assert.Equal("state_expired", CallbackOutcome.code outcome)
        Assert.Empty browser.Posted

[<Fact>]
[<Trait("Verifies", "FID-TEST-008")>]
[<Trait("Verifies", "FID-IDN-004")>]
let ``a hostile code with the right state is posted as one value and the refusal ends the sign-in with no session`` () =
    for seed, hostileCode in corpus 40 (nonEmptyText 200) do
        let browser, client, real = started ()
        let outcome = run (client.CompleteCallback [ "state", real; "code", hostileCode ])
        Assert.True((CallbackOutcome.code outcome = "code_rejected"), $"seed {seed}: {CallbackOutcome.code outcome}")
        let path, body = Seq.exactlyOne browser.Posted
        Assert.Equal(TokenPath, path)
        let request = decodeTokenRequest body |> Option.get
        Assert.Equal(hostileCode, request.Code)
        Assert.Equal("chrona-test", request.Application)
        Assert.Equal("signed_out", SessionState.code (client.State()))
        Assert.Empty browser.Device
