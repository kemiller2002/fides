/// The central authority as an OpenID Connect provider: one upstream
/// callback, registered clients, PKCE, and what it refuses.
module Fides.Tests.Central.CentralOidcTests

open System
open Xunit
open Fides
open Fides.Authority
open Fides.Acceptance.GitHubSimulator
open Fides.Tests.Central.CentralHarness

[<Fact>]
[<Trait("Verifies", "FID-CEN-003")>]
let ``discovery names the endpoints, S256 only and no client secret`` () =
    let _, _, response = get start noCookies "/.well-known/openid-configuration"
    Assert.Equal(200, response.Status)
    Assert.Equal(issuer, field "issuer" response.Body)
    Assert.Equal(issuer + "/oauth2/authorize", field "authorization_endpoint" response.Body)
    Assert.Equal(issuer + "/oauth2/jwks", field "jwks_uri" response.Body)
    Assert.Contains("\"code_challenge_methods_supported\":[\"S256\"]", response.Body)
    Assert.Contains("\"token_endpoint_auth_methods_supported\":[\"none\"]", response.Body)
    Assert.Contains("\"response_types_supported\":[\"code\"]", response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-004")>]
let ``the published keys verify the tokens and hold nothing private`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let _, _, jwks = get world noCookies "/oauth2/jwks"
    Assert.Equal(200, jwks.Status)
    Assert.DoesNotContain("\"d\"", jwks.Body)
    Assert.DoesNotContain("\"p\"", jwks.Body)

    // An independent verification with the published key set alone.
    let keys = Microsoft.IdentityModel.Tokens.JsonWebKeySet(jwks.Body).GetSigningKeys()

    let parameters =
        Microsoft.IdentityModel.Tokens.TokenValidationParameters(
            ValidIssuer = issuer,
            ValidAudience = chrona,
            IssuerSigningKeys = keys,
            ValidAlgorithms = [ "RS256" ],
            LifetimeValidator = Microsoft.IdentityModel.Tokens.LifetimeValidator(fun _ _ _ _ -> true)
        )

    let result = Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler().ValidateTokenAsync(tokens.Id, parameters).Result
    Assert.True(result.IsValid, string result.Exception)
    Assert.Equal("github:583231", string result.Claims["sub"])
    Assert.Equal("app-nonce", string result.Claims["nonce"])
    Assert.Equal("octocat", string result.Claims["preferred_username"])

[<Fact>]
[<Trait("Verifies", "FID-CEN-001")>]
[<Trait("Verifies", "FID-CEN-007")>]
let ``sign-in uses the one upstream callback and gives the application no GitHub credential`` () =
    resetTranscript ()
    let world, browser, response = get start noCookies (authorizePath chrona chronaRedirect [])
    let upstream = queryOf (location response)
    Assert.StartsWith("https://github.com/login/oauth/authorize?", location response)
    Assert.Equal(issuer + "/oauth2/callback", upstream["redirect_uri"])
    Assert.Equal(fixtureClientId, upstream["client_id"])
    // The application's own state and redirect never reach GitHub.
    Assert.NotEqual<string>("app-state", upstream["state"])

    let world, callback = approveAtGitHub octocat world (location response)
    let world, _, response = get world browser callback
    let back = queryOf (location response)
    Assert.StartsWith(chronaRedirect + "?", location response)
    Assert.Equal("app-state", back["state"])
    Assert.Equal(issuer, back["iss"])

    let world, response = redeem chrona chronaRedirect back["code"] world
    Assert.Equal(200, response.Status)
    let tokens = tokensOf response
    Assert.Contains($"\"aud\":\"{issuer}/arca\"", payload tokens.Access)
    Assert.Contains("\"client_id\":\"chrona\"", payload tokens.Access)

    // Nothing the authority answered or logged holds a GitHub token, the
    // App's client secret, a signing key or the sealing key.
    let all = disclosed ()
    Assert.DoesNotContain("ghu_", all)
    Assert.DoesNotContain("ghr_", all)
    Assert.DoesNotContain(fixtureClientSecret, all)
    Assert.DoesNotContain(fixtureSealingKey, all)
    Assert.DoesNotContain("PRIVATE KEY", all)
    // GitHub's tokens are in the store, sealed: the store alone opens nothing.
    Assert.DoesNotContain("ghu_", sprintf "%A" world.Store)
    Assert.DoesNotContain("ghr_", sprintf "%A" world.Store)
    Assert.DoesNotContain(tokens.Refresh, sprintf "%A" world.Store)

[<Fact>]
[<Trait("Verifies", "FID-CEN-001")>]
[<Trait("Verifies", "FID-CEN-005")>]
let ``more than ten applications sign in through the same callback with one GitHub sign-in`` () =
    let world, browser, first = signIn octocat chrona chronaRedirect start noCookies
    Assert.NotEqual<string>("", first.Access)
    let afterFirst = githubRequests world

    let world, _ =
        ((probe, probeRedirect) :: extraClients)
        |> List.fold
            (fun (world, browser) (client, redirect) ->
                let world, browser, tokens = signIn hubot client redirect world browser
                // The session's person, not whoever would approve at GitHub now.
                Assert.Contains("\"sub\":\"github:583231\"", payload tokens.Id)
                Assert.Contains($"\"aud\":\"{client}\"", payload tokens.Id)
                world, browser)
            (world, browser)

    // Thirteen more applications: GitHub was not asked again, and only one
    // redirect URI was ever sent to it.
    Assert.Equal(afterFirst, githubRequests world)

    let redirects =
        world.GitHub.Requests
        |> List.filter (fun request -> request.Url.EndsWith "/login/oauth/access_token")
        |> List.map (fun request -> (Web.pairs request.Body).Value["redirect_uri"])
        |> List.distinct

    Assert.Equal<string list>([ issuer + "/oauth2/callback" ], redirects)

[<Theory>]
[<Trait("Verifies", "FID-CEN-002")>]
[<InlineData("unregistered", "https://chrona.test/")>]
[<InlineData("chrona", "https://chrona.test/other")>]
[<InlineData("chrona", "https://chrona.test")>]
[<InlineData("chrona", "https://evil.example/")>]
[<InlineData("chrona", "https://probe.example/callback")>]
let ``an unregistered client or redirect is refused without sending the browser anywhere`` (client: string, redirect: string) =
    let world, browser, response = get start noCookies (authorizePath client redirect [])
    Assert.Equal(400, response.Status)
    Assert.Equal("", location response)
    Assert.DoesNotContain(redirect, response.Body)
    Assert.True(browser.IsEmpty)
    Assert.Equal(0, githubRequests world)
    Assert.True(world.Store.IsEmpty)

[<Theory>]
[<Trait("Verifies", "FID-CEN-003")>]
[<InlineData("response_type", "token", "unsupported_response_type")>]
[<InlineData("response_type", "code id_token", "unsupported_response_type")>]
[<InlineData("code_challenge_method", "plain", "invalid_request")>]
[<InlineData("code_challenge", "", "invalid_request")>]
[<InlineData("scope", "openid repo", "invalid_scope")>]
[<InlineData("scope", "profile", "invalid_scope")>]
[<InlineData("prompt", "consent", "invalid_request")>]
let ``a downgraded or malformed authorization request is refused back to the application`` (name: string, value: string, expected: string) =
    let path = authorizePath chrona chronaRedirect [] |> fun path -> path + "&" // replaced below
    let pairs = (queryOf path).Add(name, value) |> Map.toList
    let world, _, response = get start noCookies ("/oauth2/authorize?" + form pairs)
    let back = queryOf (location response)
    Assert.StartsWith(chronaRedirect, location response)
    Assert.Equal(expected, back["error"])
    Assert.False(back.ContainsKey "code")
    Assert.True(world.Store.IsEmpty)

[<Fact>]
[<Trait("Verifies", "FID-CEN-003")>]
let ``a parameter given twice is refused`` () =
    let _, _, response = get start noCookies (authorizePath chrona chronaRedirect [ "redirect_uri", "https://evil.example/" ])
    Assert.Equal(400, response.Status)
    Assert.Equal("", location response)

[<Fact>]
[<Trait("Verifies", "FID-CEN-003")>]
let ``a code is redeemed only with its verifier, its client and its redirect, and only once`` () =
    let world, browser, code = obtainCode octocat chrona chronaRedirect start noCookies

    let attempt (pairs: (string * string) list) (world: World) =
        let world, response = post world "/oauth2/token" ([ "grant_type", "authorization_code" ] @ pairs)
        Assert.Equal(400, response.Status)
        Assert.Equal("invalid_grant", field "error" response.Body)
        world

    // Each wrong attempt spends the code, so each needs a fresh one.
    let fresh world = obtainCode octocat chrona chronaRedirect world browser
    let world = attempt [ "client_id", chrona; "redirect_uri", chronaRedirect; "code", code; "code_verifier", String('x', 43) ] world
    let world, _, code = fresh world
    let world = attempt [ "client_id", probe; "redirect_uri", probeRedirect; "code", code; "code_verifier", verifier ] world
    let world, _, code = fresh world
    let world = attempt [ "client_id", chrona; "redirect_uri", "https://chrona.test/x"; "code", code; "code_verifier", verifier ] world

    // The right redemption works once; a replay is refused and ends what
    // the first redemption obtained.
    let world, _, code = fresh world
    let world, response = redeem chrona chronaRedirect code world
    Assert.Equal(200, response.Status)
    let tokens = tokensOf response
    let world = attempt [ "client_id", chrona; "redirect_uri", chronaRedirect; "code", code; "code_verifier", verifier ] world
    let _, response = refresh chrona tokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-003")>]
let ``a code expires after a minute`` () =
    let world, _, code = obtainCode octocat chrona chronaRedirect start noCookies
    let _, response = redeem chrona chronaRedirect code (advance (TimeSpan.FromSeconds 61.) world)
    Assert.Equal("invalid_grant", field "error" response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-003")>]
let ``the token endpoint refuses an unknown client, a wrong grant type and another application's origin`` () =
    let world, _, code = obtainCode octocat chrona chronaRedirect start noCookies
    let _, response = post world "/oauth2/token" [ "grant_type", "authorization_code"; "client_id", "nobody"; "code", code ]
    Assert.Equal("invalid_client", field "error" response.Body)
    let _, response = post world "/oauth2/token" [ "grant_type", "password"; "client_id", chrona ]
    Assert.Equal("unsupported_grant_type", field "error" response.Body)

    let pairs = [ "grant_type", "authorization_code"; "client_id", chrona; "redirect_uri", chronaRedirect; "code", code; "code_verifier", verifier ]
    let headers = [ "Content-Type", "application/x-www-form-urlencoded"; "Origin", "https://probe.example" ]
    let world, _, response = call world noCookies "POST" "/oauth2/token" headers (form pairs)
    Assert.Equal(401, response.Status)
    // Refused before the code was touched: the rightful application still redeems it.
    let _, response = redeem chrona chronaRedirect code world
    Assert.Equal(200, response.Status)

[<Fact>]
[<Trait("Verifies", "FID-CEN-004")>]
let ``a token that is forged, altered, unsigned, of the wrong kind or from another environment is refused`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let _, good = gateway world "GET" "/user" tokens.Access [] ""
    Assert.Equal(200, good.Status)

    let refused (token: string) =
        let after, response = gateway world "GET" "/user" token [] ""
        Assert.Equal(401, response.Status)
        Assert.Equal(githubRequests world, githubRequests after)

    let parts = tokens.Access.Split '.'
    let encode (text: string) = Pkce.base64Url (Text.Encoding.UTF8.GetBytes text)
    let claims = payload tokens.Access

    // Altered claims under the original signature.
    refused (String.Join(".", [| parts[0]; encode (claims.Replace("\"client_id\":\"chrona\"", "\"client_id\":\"probe\"")); parts[2] |]))
    // No signature at all.
    refused (String.Join(".", [| encode """{"alg":"none","typ":"at+jwt"}"""; parts[1]; "" |]))
    // An ID token is not an access token.
    refused tokens.Id
    // The same claims signed by a key this environment does not trust.
    let foreign = (Jose.load foreignPem |> Result.toOption).Value

    refused (
        Jose.sign [ foreign ] Jose.AccessTokenType world.GitHub.Now (TimeSpan.FromMinutes 5.)
            { Issuer = issuer; Audience = issuer + "/arca"; Subject = "github:583231"; Other = [ Jose.claim "client_id" chrona; Jose.claim "sid" "x" ] }
    )
    // Our key, but another issuer or audience.
    let ours = (Jose.load signingPem |> Result.toOption).Value
    let sid = field "sid" claims

    let signed issuer' audience =
        Jose.sign [ ours ] Jose.AccessTokenType world.GitHub.Now (TimeSpan.FromMinutes 5.)
            { Issuer = issuer'; Audience = audience; Subject = "github:583231"; Other = [ Jose.claim "client_id" chrona; Jose.claim "sid" sid ] }

    refused (signed "https://fides.staging.test" (issuer + "/arca"))
    refused (signed issuer chrona)
    // Expired.
    let after, response = gateway (advance (TimeSpan.FromMinutes 6.) world) "GET" "/user" tokens.Access [] ""
    Assert.Equal(401, response.Status)
    Assert.Equal(githubRequests world, githubRequests after)

[<Fact>]
[<Trait("Verifies", "FID-CEN-002")>]
let ``a registration is refused when it is not exact or shares an origin`` () =
    let with' (clients: string) =
        $"""{{"issuer":"{issuer}","upstream":{{"clientId":"x","clientSecret":"r"}},"signingKeys":["k"],"sealingKey":"s","clients":[{clients}]}}"""

    let problems document = match Registry.parse document with Error problems -> problems | Ok _ -> []
    Assert.NotEmpty(problems (with' """{"clientId":"a","redirectUris":["http://a.example/"]}"""))
    Assert.NotEmpty(problems (with' """{"clientId":"a","redirectUris":["https://a.example/#x"]}"""))
    Assert.NotEmpty(problems (with' """{"clientId":"a","redirectUris":[]}"""))
    Assert.NotEmpty(problems (with' """{"clientId":"a","redirectUris":["https://a.example/"]},{"clientId":"b","redirectUris":["https://a.example/b"]}"""))
    Assert.NotEmpty(problems (with' """{"clientId":"a","redirectUris":["https://a.example/"]},{"clientId":"a","redirectUris":["https://b.example/"]}"""))
    Assert.NotEmpty(problems (with' """{"clientId":"a","redirectUris":["https://a.example/"],"resources":[{"repository":"acme/x","actions":["admin"]}]}"""))
    Assert.Empty(problems (with' """{"clientId":"a","redirectUris":["https://a.example/"],"resources":[{"repository":"acme/x","actions":["read"]}]}"""))
