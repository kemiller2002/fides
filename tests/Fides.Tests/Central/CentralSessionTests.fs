/// Central sessions: single sign-on, fixation and forgery defences,
/// refresh, expiry, revocation and logout.
module Fides.Tests.Central.CentralSessionTests

open System
open Xunit
open Fides
open Fides.Authority
open Fides.Acceptance.GitHubSimulator
open Fides.Tests.Central.CentralHarness

let private loginRequired (world: World) (browser: Browser) =
    let _, _, response = get world browser (authorizePath probe probeRedirect [ "prompt", "none" ])
    (queryOf (location response)).TryFind "error" = Some "login_required"

[<Fact>]
[<Trait("Verifies", "FID-CEN-005")>]
let ``a second application on another domain signs in without GitHub, and only with the session cookie`` () =
    let world, browser, _ = signIn octocat chrona chronaRedirect start noCookies
    let cookie = browser[Web.SessionCookie]
    Assert.Equal(43, cookie.Length)
    let before = githubRequests world

    let world, _, response = get world browser (authorizePath probe probeRedirect [ "prompt", "none" ])
    Assert.StartsWith(probeRedirect + "?", location response)
    Assert.True((queryOf (location response)).ContainsKey "code")
    Assert.Equal(before, githubRequests world)

    // No cookie, or a guessed one: no session.
    Assert.True(loginRequired world noCookies)
    Assert.True(loginRequired world (Map.ofList [ Web.SessionCookie, String('A', 43) ]))
    // The store key is the cookie's digest: the store's contents are not a cookie.
    let key = world.Store |> Map.toList |> List.map fst |> List.find (fun key -> key.StartsWith "session:")
    Assert.True(loginRequired world (Map.ofList [ Web.SessionCookie, key.Substring 8 ]))

[<Fact>]
[<Trait("Verifies", "FID-CEN-005")>]
let ``the session cookie is host-only, HttpOnly, Secure and Lax`` () =
    let world, browser, response = get start noCookies (authorizePath chrona chronaRedirect [])
    let world, callback = approveAtGitHub octocat world (location response)
    let _, _, response = get world browser callback
    let cookie = response.Headers |> List.filter (fun (name, value) -> name = "Set-Cookie" && value.StartsWith Web.SessionCookie) |> List.exactlyOne |> snd
    Assert.StartsWith("__Host-fides-session=", cookie)
    Assert.Contains("; Path=/;", cookie)
    Assert.Contains("; Secure", cookie)
    Assert.Contains("; HttpOnly", cookie)
    Assert.Contains("; SameSite=Lax", cookie)
    Assert.DoesNotContain("Domain=", cookie)

[<Fact>]
[<Trait("Verifies", "FID-CEN-006")>]
let ``a callback works only in the browser that started the sign-in, and only once`` () =
    // The attacker starts a sign-in and approves it as themselves.
    let world, attacker, response = get start noCookies (authorizePath chrona chronaRedirect [])
    let world, callback = approveAtGitHub hubot world (location response)
    let sessions (world: World) = world.Store |> Map.filter (fun key _ -> key.StartsWith "session:") |> Map.count

    // The victim is sent the attacker's callback address: refused, no
    // session, no cookie, and the address is spent.
    let world, victim, response = get world noCookies callback
    Assert.Equal(400, response.Status)
    Assert.Equal("", location response)
    Assert.True(victim.IsEmpty)
    Assert.Equal(0, sessions world)
    let world, _, response = get world attacker callback
    Assert.Equal(400, response.Status)
    Assert.Equal(0, sessions world)

    // A made-up or malformed state is refused without calling GitHub.
    let before = githubRequests world
    let world, _, response = get world attacker ("/oauth2/callback?code=x&state=" + String('s', 43))
    Assert.Equal(400, response.Status)
    let world, _, response = get world attacker "/oauth2/callback?code=x&state=short"
    Assert.Equal(400, response.Status)
    Assert.Equal(before, githubRequests world)

[<Fact>]
[<Trait("Verifies", "FID-CEN-006")>]
let ``a session identifier that existed before sign-in is never adopted`` () =
    // An attacker signs in and plants their session cookie in the victim's browser.
    let world, attacker, _ = signIn hubot chrona chronaRedirect start noCookies
    let planted = attacker[Web.SessionCookie]
    let victim: Browser = Map.ofList [ Web.SessionCookie, planted ]

    // The victim signs in afresh: the cookie is replaced and the planted session is ended.
    let world, victim, response = get world victim (authorizePath chrona chronaRedirect [ "prompt", "login" ])
    let world, callback = approveAtGitHub octocat world (location response)
    let world, victim, _ = get world victim callback
    Assert.NotEqual<string>(planted, victim[Web.SessionCookie])
    Assert.True(loginRequired world attacker)
    let world, _, tokens = signIn octocat probe probeRedirect world victim
    Assert.Contains("\"sub\":\"github:583231\"", payload tokens.Id)

[<Fact>]
[<Trait("Verifies", "FID-CEN-009")>]
let ``a refresh token rotates, belongs to one application, and its reuse ends the family`` () =
    let world, _, first = signIn octocat chrona chronaRedirect start noCookies

    // Another application cannot use it; trying spends it and ends the family.
    let world2, response = refresh probe first.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
    let _, response = refresh chrona first.Refresh world2
    Assert.Equal("invalid_grant", field "error" response.Body)

    // Rotation: the new token works, the old one does not, and using the
    // old one again ends the family, so the new one stops too.
    let world, response = refresh chrona first.Refresh world
    Assert.Equal(200, response.Status)
    let second = tokensOf response
    Assert.NotEqual<string>(first.Refresh, second.Refresh)
    let world, response = refresh chrona first.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
    let _, response = refresh chrona second.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-009")>]
let ``a session ends when idle or at its absolute limit, and its credentials with it`` () =
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies

    // Kept alive by use for seven hours, it still ends at eight.
    let world, tokens =
        [ 1..7 ]
        |> List.fold
            (fun (world, tokens: Tokens) _ ->
                let world, response = refresh chrona tokens.Refresh (advance (TimeSpan.FromMinutes 59.) world)
                Assert.Equal(200, response.Status)
                world, tokensOf response)
            (world, tokens)

    Assert.False(loginRequired world browser)
    let ended = advance (TimeSpan.FromMinutes 68.) world
    Assert.True(loginRequired ended browser)
    let _, response = refresh chrona tokens.Refresh ended
    Assert.Equal("invalid_grant", field "error" response.Body)

    // Idle for more than an hour: ended, though the absolute limit is far off.
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies
    let idle = advance (TimeSpan.FromMinutes 61.) world
    Assert.True(loginRequired idle browser)
    let _, response = refresh chrona tokens.Refresh idle
    Assert.Equal("invalid_grant", field "error" response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-009")>]
let ``max_age and prompt=login send the person back to GitHub`` () =
    let world, browser, _ = signIn octocat chrona chronaRedirect start noCookies
    let world = advance (TimeSpan.FromMinutes 10.) world
    let _, _, response = get world browser (authorizePath probe probeRedirect [ "max_age", "300" ])
    Assert.StartsWith("https://github.com/", location response)
    let _, _, response = get world browser (authorizePath probe probeRedirect [ "max_age", "3600" ])
    Assert.StartsWith(probeRedirect, location response)
    let _, _, response = get world browser (authorizePath probe probeRedirect [ "prompt", "login" ])
    Assert.StartsWith("https://github.com/", location response)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``logout ends the session for every application at once`` () =
    let world, browser, chronaTokens = signIn octocat chrona chronaRedirect start noCookies
    let world, browser, probeTokens = signIn octocat probe probeRedirect world browser

    let logout (pairs: (string * string) list) = "/oauth2/logout?" + form pairs

    // Without the ID token, with a forged one, or to an unregistered
    // address, nothing happens: another site cannot sign the person out.
    let foreign = (Jose.load foreignPem |> Result.toOption).Value
    let forged = Jose.sign [ foreign ] Jose.IdTokenType world.GitHub.Now (TimeSpan.FromMinutes 5.) { Issuer = issuer; Audience = chrona; Subject = "github:583231"; Other = [ Jose.claim "sid" "x" ] }

    for attempt in
        [ logout []
          logout [ "id_token_hint", forged ]
          logout [ "id_token_hint", chronaTokens.Access ]
          logout [ "id_token_hint", chronaTokens.Id; "post_logout_redirect_uri", "https://evil.example/" ]
          logout [ "id_token_hint", chronaTokens.Id; "post_logout_redirect_uri", probeRedirect ] ] do
        let after, _, response = get world browser attempt
        Assert.Equal(400, response.Status)
        Assert.False(loginRequired after browser)

    // An expired hint still signs out: it proves who asks.
    let world = advance (TimeSpan.FromMinutes 10.) world
    let world, browser, response = get world browser (logout [ "id_token_hint", chronaTokens.Id; "post_logout_redirect_uri", chronaRedirect; "state", "bye" ])
    Assert.StartsWith(chronaRedirect + "?state=bye", location response)
    Assert.False(browser.ContainsKey Web.SessionCookie)

    // At once: no single sign-on, no refresh for either application, and
    // fresh access tokens stop at the gateway though they have not expired.
    Assert.True(loginRequired world browser)
    let _, response = refresh chrona chronaTokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
    let _, response = refresh probe probeTokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``an unexpired access token stops working the moment its session ends`` () =
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(200, response.Status)
    let world, _, _ = get world browser ("/oauth2/logout?" + form [ "id_token_hint", tokens.Id ])
    let before = githubRequests world
    let world, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(401, response.Status)
    Assert.Equal(before, githubRequests world)
    let _, _, response = call world noCookies "GET" "/oauth2/userinfo" [ "Authorization", "Bearer " + tokens.Access ] ""
    Assert.Equal(401, response.Status)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``a request in flight when the person signs out does not bring the session back`` () =
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies
    let sessions (world: World) = world.Store |> Map.filter (fun key _ -> key.StartsWith "session:") |> Map.count
    // Over a minute since the session was last seen, so the next request
    // records its use. It has read the session and is about to write it.
    let world = advance (TimeSpan.FromMinutes 2.) world
    let bearer = [ "Authorization", "Bearer " + tokens.Access ]
    let reads (op: StoreOp) = match op with | StoreGet _ -> true | _ -> false
    let world, inFlight = suspended (fun _ op -> not (reads op)) world "GET" "/oauth2/userinfo" bearer ""
    Assert.True(waiting inFlight)

    // The person signs out before it does.
    let world, _, response = get world browser ("/oauth2/logout?" + form [ "id_token_hint", tokens.Id ])
    Assert.Equal(200, response.Status)
    Assert.Equal(0, sessions world)

    // The request finishes. The session stays ended: no access token, no
    // refresh token and no cookie that was issued under it works.
    let world, _ = resume world inFlight
    Assert.Equal(0, sessions world)
    let _, _, response = call world noCookies "GET" "/oauth2/userinfo" bearer ""
    Assert.Equal(401, response.Status)
    let _, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(401, response.Status)
    let _, response = refresh chrona tokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
    Assert.True(loginRequired world browser)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``local sign-out ends one application's credentials and leaves the session`` () =
    let world, browser, chronaTokens = signIn octocat chrona chronaRedirect start noCookies
    let world, browser, probeTokens = signIn octocat probe probeRedirect world browser

    // Another application cannot revoke it.
    let world, response = post world "/oauth2/revoke" [ "client_id", probe; "token", chronaTokens.Refresh ]
    Assert.Equal(200, response.Status)
    let world, _, chronaTokens = signIn octocat chrona chronaRedirect world browser

    let world, response = post world "/oauth2/revoke" [ "client_id", chrona; "token", chronaTokens.Refresh ]
    Assert.Equal(200, response.Status)
    let world, response = refresh chrona chronaTokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
    let world, response = refresh probe probeTokens.Refresh world
    Assert.Equal(200, response.Status)
    Assert.False(loginRequired world browser)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``revoking upstream consent withdraws the App's authorization at GitHub`` () =
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world, _, response = get world browser ("/oauth2/logout?" + form [ "id_token_hint", tokens.Id; "post_logout_redirect_uri", chronaRedirect; "fides_revoke", "upstream" ])
    Assert.Contains("fides_logout=upstream_revoked", location response)
    Assert.True(world.GitHub.AccessTokens |> Map.forall (fun _ record -> record.Revoked))

[<Fact>]
[<Trait("Verifies", "FID-CEN-013")>]
let ``an authorization withdrawn at GitHub is refused by GitHub on the next operation`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world = { world with GitHub = withdrawAuthorization octocat world.GitHub }
    let _, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(401, response.Status)

[<Fact>]
[<Trait("Verifies", "FID-CEN-015")>]
let ``when the store or GitHub is down, nothing protected proceeds`` () =
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies
    let down = { world with StoreDown = true }
    let _, response = refresh chrona tokens.Refresh down
    Assert.Equal(503, response.Status)
    let _, response = gateway down "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(503, response.Status)
    let _, _, response = get down browser (authorizePath probe probeRedirect [])
    Assert.Equal("temporarily_unavailable", (queryOf (location response))["error"])
    Assert.False((queryOf (location response)).ContainsKey "code")

    let outage = { world with GitHub = { world.GitHub with Outage = NetworkDown } }
    let _, response = gateway outage "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(502, response.Status)
    // A sign-in that cannot reach GitHub creates no session.
    let fresh, browser2, response = get outage noCookies (authorizePath chrona chronaRedirect [])
    let fresh, callback = approveAtGitHub octocat fresh (location response)
    let fresh, browser2, response = get fresh browser2 callback
    Assert.Equal("temporarily_unavailable", (queryOf (location response))["error"])
    Assert.False(browser2.ContainsKey Web.SessionCookie)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
[<Trait("Verifies", "FID-CEN-015")>]
let ``a logout the store could not carry out says so, clears the cookie and works when it is tried again`` () =
    let world, browser, chronaTokens = signIn octocat chrona chronaRedirect start noCookies
    let world, browser, probeTokens = signIn octocat probe probeRedirect world browser
    let read (world: World) repository (tokens: Tokens) = (gateway world "GET" $"/repos/{repository}" tokens.Access [] "" |> snd).Status
    let address = "/oauth2/logout?" + form [ "id_token_hint", chronaTokens.Id; "post_logout_redirect_uri", chronaRedirect; "fides_revoke", "upstream" ]
    let deletes (op: StoreOp) = match op with | StoreDelete _ -> true | _ -> false

    for fails in [ deletes; (fun _ -> true) ] do
        let world, after, response = callFailing fails world browser "GET" address [] ""
        Assert.Equal(503, response.Status)
        Assert.Equal("", location response)
        Assert.DoesNotContain("You are signed out", response.Body)
        // The application has forgotten the session, so the page itself
        // offers the retry: a link to its own address, which it does not repeat.
        Assert.Contains("<a href=\"\">", response.Body)
        Assert.DoesNotContain(chronaTokens.Id, response.Body)
        // This browser can no longer sign in silently.
        Assert.False(after.ContainsKey Web.SessionCookie)
        Assert.Equal("store_unavailable", world.Audit.Head)
        // Nothing was withdrawn at GitHub for a sign-out that did not happen.
        Assert.True(world.GitHub.AccessTokens |> Map.forall (fun _ record -> not record.Revoked))

        // The same address, once the store is back, with no cookie.
        let world, _, response = get world after address
        Assert.Contains("fides_logout=upstream_revoked", location response)
        Assert.Equal(401, read world chronaRepository chronaTokens)
        Assert.Equal(401, read world probeRepository probeTokens)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
[<Trait("Verifies", "FID-CEN-015")>]
let ``a revocation the store could not carry out is not answered as done`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let revocation = [ "client_id", chrona; "token", tokens.Refresh ]
    let world, response = postFailing (fun _ -> true) world "/oauth2/revoke" revocation
    Assert.Equal(503, response.Status)
    Assert.Equal("temporarily_unavailable", field "error" response.Body)
    let world, response = post world "/oauth2/revoke" revocation
    Assert.Equal(200, response.Status)
    let _, response = refresh chrona tokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-009")>]
[<Trait("Verifies", "FID-CEN-015")>]
let ``a refresh whose family could not be read leaves the token good for a retry`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let readingFamily (op: StoreOp) = match op with | StoreGet key -> key.StartsWith "family:" | _ -> false
    let world, response = postFailing readingFamily world "/oauth2/token" [ "grant_type", "refresh_token"; "client_id", chrona; "refresh_token", tokens.Refresh ]
    Assert.Equal(503, response.Status)
    let _, response = refresh chrona tokens.Refresh world
    Assert.Equal(200, response.Status)

[<Fact>]
[<Trait("Verifies", "FID-CEN-009")>]
[<Trait("Verifies", "FID-CEN-015")>]
let ``a refresh the store could not finish leaves the token good for a retry, and its later reuse still ends the family`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let creating (op: StoreOp) = match op with | StoreCreate(key, _, _) -> key.StartsWith "refresh:" && key <> "refresh:" + Records.digest tokens.Refresh | _ -> false
    let world, response = postFailing creating world "/oauth2/token" [ "grant_type", "refresh_token"; "client_id", chrona; "refresh_token", tokens.Refresh ]
    Assert.Equal(503, response.Status)

    let world, response = refresh chrona tokens.Refresh world
    Assert.Equal(200, response.Status)
    let renewed = tokensOf response

    // The retry spent it: another use is reuse, and ends the family.
    let world, response = refresh chrona tokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
    Assert.Equal("refresh_reused", world.Audit.Head)
    let _, response = refresh chrona renewed.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
