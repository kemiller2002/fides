/// Logout when the application's sign-in is not the browser's own session:
/// the same person's other session ends with it, and another person's ends
/// only when whoever holds the browser says so (FID-CEN-023).
module Fides.Tests.Central.CentralSignOutTests

open System
open System.Text.RegularExpressions
open Xunit
open Fides
open Fides.Authority
open Fides.Acceptance.GitHubSimulator
open Fides.Tests.Central.CentralHarness

let private formType = "Content-Type", "application/x-www-form-urlencoded"
let private logoutPath = "/oauth2/logout?"
let private confirmPath = "/oauth2/logout/confirm"

let private keyOf (browser: Browser) = "session:" + Records.digest browser[Web.SessionCookie]
let private live (key: string) (world: World) = world.Store.ContainsKey key
let private deletes (op: StoreOp) = match op with | StoreDelete _ -> true | _ -> false
let private revokedFor (user: User) (world: World) = world.GitHub.AccessTokens |> Map.exists (fun _ token -> token.User = user.Id && token.Revoked)

/// The one-time value the page's form carries.
let private ticketIn (response: Service.HostResponse) =
    let found = Regex.Match(response.Body, "name=\"ticket\" value=\"([^\"]*)\"")
    Assert.True(found.Success, "no question was asked: " + response.Body)
    found.Groups[1].Value

let private answerWith fails (headers: (string * string) list) (ticket: string) (choice: string) world browser =
    callFailing fails world browser "POST" confirmPath (formType :: headers) (form [ "ticket", ticket; "answer", choice ])

let private answer ticket choice world browser = answerWith (fun _ -> false) [] ticket choice world browser

/// octocat signs in to Chrona in one browser and hubot in another. The
/// address is octocat's sign-out from Chrona.
type private Shared =
    { World: World
      /// hubot's browser.
      Browser: Browser
      Octocat: Tokens
      Hubot: Tokens
      OctocatKey: string
      HubotKey: string }

let private shared () =
    let world, first, octocats = signIn octocat chrona chronaRedirect start noCookies
    let world, second, hubots = signIn hubot probe probeRedirect world noCookies
    { World = world; Browser = second; Octocat = octocats; Hubot = hubots; OctocatKey = keyOf first; HubotKey = keyOf second }

let private signOutOf (tokens: Tokens) (extra: (string * string) list) = logoutPath + form ([ "id_token_hint", tokens.Id ] @ extra)
let private returning = [ "post_logout_redirect_uri", chronaRedirect; "state", "bye & <b>" ]

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``another person's session is not ended until they say so, and the page names only them`` () =
    let s = shared ()
    let world, browser, response = get s.World s.Browser (signOutOf s.Octocat returning)

    // The person who signed out is signed out. The browser's person is asked.
    Assert.Equal(200, response.Status)
    Assert.False(live s.OctocatKey world)
    Assert.True(live s.HubotKey world)
    Assert.Equal<Browser>(s.Browser, browser)
    Assert.DoesNotContain(response.Headers, fun (name, _) -> name = "Set-Cookie" || name = "Location")
    Assert.Contains("hubot", response.Body)
    Assert.Equal("confirmation_asked", world.Audit.Head)

    // Nothing of the other person, of the request or of the session is on the page.
    for hidden in [ "octocat"; "Octocat"; "583231"; s.Octocat.Id; "bye"; chronaRedirect; browser[Web.SessionCookie]; s.HubotKey.Substring 8 ] do
        Assert.DoesNotContain(hidden, response.Body)

    // The headers are those of the authority's other pages.
    let _, _, other = get world noCookies "/oauth2/authorize?client_id=nope"
    Assert.Equal<(string * string) list>(other.Headers, response.Headers)

    // Yes: hubot's session ends and the browser goes back where it was going.
    let ticket = ticketIn response
    Assert.Equal(43, ticket.Length)
    let world, browser, response = answer ticket "yes" world browser
    Assert.Equal(303, response.Status)
    let query = queryOf (location response)
    Assert.StartsWith(chronaRedirect + "?", location response)
    Assert.Equal("bye & <b>", query["state"])
    Assert.Equal("signed_out", query["fides_logout"])
    Assert.False(live s.HubotKey world)
    Assert.False(browser.ContainsKey Web.SessionCookie)
    let _, response = gateway world "GET" "/user" s.Hubot.Access [] ""
    Assert.Equal(401, response.Status)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``answering no leaves the browser's session as it was and returns to the application`` () =
    let s = shared ()
    let world, browser, page = get s.World s.Browser (signOutOf s.Octocat returning)
    let world, browser, response = answer (ticketIn page) "no" world browser
    Assert.Equal(303, response.Status)
    Assert.StartsWith(chronaRedirect + "?", location response)
    Assert.Equal("bye & <b>", (queryOf (location response))["state"])
    Assert.Equal<Browser>(s.Browser, browser)
    Assert.Equal("session_kept", world.Audit.Head)

    // Still signed in, silently, as hubot.
    let world, _, response = get world browser (authorizePath probe probeRedirect [ "prompt", "none" ])
    Assert.True((queryOf (location response)).ContainsKey "code")

    // With no address to return to, a page says which it was.
    for choice, said in [ "no", "was left as it was"; "yes", "You are signed out" ] do
        let world, browser, page = get world browser (signOutOf s.Octocat [])
        let _, _, response = answer (ticketIn page) choice world browser
        Assert.Equal(200, response.Status)
        Assert.Contains(said, response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``an answer counts once, for a while, in the session that was asked`` () =
    let s = shared ()
    let world, browser, page = get s.World s.Browser (signOutOf s.Octocat returning)
    let ticket = ticketIn page

    let refused (after: World, _: Browser, response: Service.HostResponse) =
        Assert.Equal(400, response.Status)
        Assert.Equal("", location response)
        Assert.DoesNotContain("evil", response.Body)
        Assert.True(live s.HubotKey after)

    // Used: a yes after the no does nothing.
    let answered, _, _ = answer ticket "no" world browser
    refused (answer ticket "yes" answered browser)
    // Too late.
    let late = advance (configuration.Lifetimes.PendingSignIn + TimeSpan.FromSeconds 1.) world
    refused (answer ticket "yes" late browser)
    // Guessed, empty, or an answer that is neither.
    refused (answer (String('A', 43)) "yes" world browser)
    refused (answer "\"><b>evil" "yes" world browser)
    refused (answer "" "yes" world browser)
    refused (answer ticket "" world browser)
    refused (answer ticket "evil" world browser)
    // Without the session's cookie, or in a third person's session.
    refused (answer ticket "yes" world noCookies)
    let other, theirs, _ = signIn octocat probe probeRedirect world noCookies
    let after, _, _ as outcome = answer ticket "yes" other theirs
    refused outcome
    Assert.True(live (keyOf theirs) after)
    // By GET, or as anything but a form.
    let after, _, response = get world browser (confirmPath + "?" + form [ "ticket", ticket; "answer", "yes" ])
    Assert.Equal(404, response.Status)
    Assert.True(live s.HubotKey after)
    refused (call world browser "POST" confirmPath [ "Content-Type", "text/plain" ] (form [ "ticket", ticket; "answer", "yes" ]))

[<Theory>]
[<InlineData("Origin", "https://evil.example")>]
[<InlineData("Origin", "https://chrona.test")>]
[<InlineData("Sec-Fetch-Site", "cross-site")>]
[<InlineData("Sec-Fetch-Site", "same-site")>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``an answer sent from another site ends nothing, even with the cookie and the ticket`` (name: string) (value: string) =
    let s = shared ()
    let world, browser, page = get s.World s.Browser (signOutOf s.Octocat returning)
    let after, _, response = answerWith (fun _ -> false) [ name, value ] (ticketIn page) "yes" world browser
    Assert.Equal(400, response.Status)
    Assert.True(live s.HubotKey after)

    // The page's own form is accepted. Browsers send it with the origin
    // `null`, because the page's referrer policy is `no-referrer`.
    for own in [ issuer; "null" ] do
        let after, _, response = answerWith (fun _ -> false) [ "Origin", own; "Sec-Fetch-Site", "same-origin" ] (ticketIn page) "yes" world browser
        Assert.Equal(303, response.Status)
        Assert.False(live s.HubotKey after)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``the return address is checked before the question and again after it`` () =
    let s = shared ()
    // Unregistered: refused outright, and nobody is signed out.
    let after, _, response = get s.World s.Browser (signOutOf s.Octocat [ "post_logout_redirect_uri", "https://evil.example/" ])
    Assert.Equal(400, response.Status)
    Assert.True(live s.OctocatKey after && live s.HubotKey after)

    // Withdrawn from the registration while the question was open: not used.
    let world, browser, page = get s.World s.Browser (signOutOf s.Octocat returning)
    let without = { configuration with Clients = configuration.Clients |> Map.map (fun _ client -> { client with PostLogoutRedirectUris = [] }) }
    let request: Service.HostRequest =
        { Method = "POST"
          Path = confirmPath
          Headers = [ formType; "Cookie", $"{Web.SessionCookie}={browser[Web.SessionCookie]}" ]
          Body = form [ "ticket", ticketIn page; "answer", "yes" ] }
    let after, (response, _) = run world (Authority.handle without request)
    Assert.Equal(200, response.Status)
    Assert.Equal("", location response)
    Assert.False(live s.HubotKey after)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``names on the page are text, never markup`` () =
    let s = shared ()
    let value, expires = s.World.Store[s.HubotKey]
    let hostile = { (Records.decodeSession value).Value with Login = "<img src=x>\"'&" }
    let world = { s.World with Store = s.World.Store.Add(s.HubotKey, (Records.encodeSession hostile, expires)) }
    let named = { configuration with Clients = configuration.Clients |> Map.map (fun _ client -> { client with Name = "<script>x</script>" }) }
    let request: Service.HostRequest =
        { Method = "GET"; Path = signOutOf s.Octocat returning; Headers = [ "Cookie", $"{Web.SessionCookie}={s.Browser[Web.SessionCookie]}" ]; Body = "" }
    let _, (response, _) = run world (Authority.handle named request)
    ticketIn response |> ignore
    Assert.DoesNotContain("<img", response.Body)
    Assert.DoesNotContain("<script", response.Body)
    Assert.Contains("&lt;img src=x&gt;&quot;&#39;&amp;", response.Body)
    Assert.Contains("&lt;script&gt;", response.Body)

    // The page that follows a no, when there is no address to return to.
    let world, browser, page = get world s.Browser (signOutOf s.Octocat [])
    let _, _, response = answer (ticketIn page) "no" world browser
    Assert.Contains("You were not signed out", response.Body)
    Assert.DoesNotContain("<img", response.Body)
    Assert.Contains("&lt;img src=x&gt;&quot;&#39;&amp;", response.Body)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``withdrawing GitHub's authorization reaches the person who asked, never the browser's`` () =
    let s = shared ()
    let world, browser, page = get s.World s.Browser (signOutOf s.Octocat (("fides_revoke", "upstream") :: returning))
    let world, _, response = answer (ticketIn page) "yes" world browser
    Assert.Equal("upstream_revoked", (queryOf (location response))["fides_logout"])
    Assert.True(revokedFor octocat world)
    Assert.False(revokedFor hubot world)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``the same person's other session in this browser ends with the application's, without a question`` () =
    // octocat signed in to Chrona, then again in this browser with no cookie.
    let world, first, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world, browser, later = signIn octocat probe probeRedirect world noCookies
    let keys = [ keyOf first; keyOf browser ]
    let asking = signOutOf tokens (("fides_revoke", "upstream") :: returning)

    let after, cleared, response = get world browser asking
    Assert.Equal("upstream_revoked", (queryOf (location response))["fides_logout"])
    Assert.False(cleared.ContainsKey Web.SessionCookie)
    for key in keys do Assert.False(live key after)
    let _, response = refresh probe later.Refresh after
    Assert.Equal("invalid_grant", field "error" response.Body)

    // Also when the application's own session had already ended.
    let ended = { world with Store = world.Store.Remove keys.Head }
    let after, _, response = get ended browser asking
    Assert.Equal("upstream_revoked", (queryOf (location response))["fides_logout"])
    Assert.False(live keys[1] after)

    // Not ended is not said to be: the cookie stays, so that trying again
    // from this browser still finds the session.
    for fails in [ deletes; (fun _ -> true) ] do
        let failed, kept, response = callFailing fails world browser "GET" asking [] ""
        Assert.Equal(503, response.Status)
        Assert.Equal<Browser>(browser, kept)
        Assert.False(revokedFor octocat failed)
        let after, _, response = get failed kept asking
        Assert.Equal("upstream_revoked", (queryOf (location response))["fides_logout"])
        for key in keys do Assert.False(live key after)

    // The browser's ended and the application's did not: the cookie is of no
    // more use, and trying again without it finishes.
    let failed, cleared, response = callFailing (fun op -> op = StoreDelete keys.Head) world browser "GET" asking [] ""
    Assert.Equal(503, response.Status)
    Assert.False(cleared.ContainsKey Web.SessionCookie || live keys[1] failed)
    let after, _, response = get failed cleared asking
    Assert.Equal("upstream_revoked", (queryOf (location response))["fides_logout"])
    Assert.False(live keys.Head after)

/// A session's record, changed in the store.
let private rewritten (key: string) (change: Records.Session -> Records.Session) (world: World) =
    let value, expires = world.Store[key]
    { world with Store = world.Store.Add(key, (Records.encodeSession (change (Records.decodeSession value).Value), expires)) }

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``when the browser session's GitHub token cannot withdraw consent, the application's is tried`` () =
    let world, first, tokens = signIn octocat chrona chronaRedirect start noCookies
    let earlier = world.GitHub.AccessTokens |> Map.toList |> List.map fst |> Set.ofList
    let world, browser, _ = signIn octocat probe probeRedirect world noCookies
    let asking = signOutOf tokens (("fides_revoke", "upstream") :: returning)
    // The browser's grant does not open, or GitHub no longer knows its token.
    let unopened = rewritten (keyOf browser) (fun session -> { session with Grant = "broken" })
    let unknown (world: World) = { world with GitHub = { world.GitHub with AccessTokens = world.GitHub.AccessTokens |> Map.filter (fun token _ -> earlier.Contains token) } }

    for spoil in [ unopened; unknown ] do
        let after, _, response = get (spoil world) browser asking
        Assert.Equal("upstream_revoked", (queryOf (location response))["fides_logout"])
        Assert.True(revokedFor octocat after)

    // Neither can: it is not said to be done.
    let neither = world |> unopened |> rewritten (keyOf first) (fun session -> { session with Grant = "broken" })
    let after, _, response = get neither browser asking
    Assert.Equal("upstream_revocation_failed", (queryOf (location response))["fides_logout"])
    Assert.False(revokedFor octocat after)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``a withdrawal asked for when no session is left to make it with is not answered as done`` () =
    let withdrawing (s: Shared) = signOutOf s.Octocat (("fides_revoke", "upstream") :: returning)
    let outcome (response: Service.HostResponse) = (queryOf (location response))["fides_logout"]
    let broken = "upstream_revocation_failed"

    // GitHub is down, and the question cannot be kept: 503. By the time it is
    // asked again the session that failed to withdraw is gone.
    let s = shared ()
    let creating (op: StoreOp) = match op with | StoreCreate _ -> true | _ -> false
    let outage = { s.World with GitHub = { s.World.GitHub with Outage = NetworkDown } }
    let world, browser, response = callFailing creating outage s.Browser "GET" (withdrawing s) [] ""
    Assert.Equal(503, response.Status)
    let world, browser, page = get world browser (withdrawing s)
    let world, _, response = answer (ticketIn page) "no" world browser
    Assert.Equal(broken, outcome response)
    Assert.False(revokedFor octocat world)

    // The ordinary case: the session had simply run out.
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world = advance (configuration.Lifetimes.SessionIdle + TimeSpan.FromMinutes 1.) world
    let after, _, response = get world browser (signOutOf tokens (("fides_revoke", "upstream") :: returning))
    Assert.Equal(broken, outcome response)
    Assert.False(revokedFor octocat after)
    // Without the request to withdraw, it is a plain sign-out.
    let _, _, response = get world browser (signOutOf tokens returning)
    Assert.Equal("signed_out", outcome response)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``who a person is goes by GitHub's identifier, never by login`` () =
    let s = shared ()
    // GitHub logins can be given up and taken by somebody else.
    let taken = rewritten s.HubotKey (fun session -> { session with Login = octocat.Login }) s.World
    let world, _, response = get taken s.Browser (signOutOf s.Octocat returning)
    ticketIn response |> ignore
    Assert.True(live s.HubotKey world)

    // And one person's login can change between two sign-ins.
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world, browser, _ = signIn octocat probe probeRedirect world noCookies
    let renamed = rewritten (keyOf browser) (fun session -> { session with Login = "renamed" }) world
    let after, _, response = get renamed browser (signOutOf tokens returning)
    Assert.StartsWith(chronaRedirect + "?", location response)
    Assert.False(live (keyOf browser) after)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``the question cannot be framed or cached, and the store does not hold its ticket`` () =
    let s = shared ()
    let world, _, page = get s.World s.Browser (signOutOf s.Octocat returning)
    let header name = page.Headers |> List.filter (fst >> (=) name) |> List.map snd |> List.exactlyOne
    Assert.Equal("DENY", header "X-Frame-Options")
    Assert.Contains("frame-ancestors 'none'", header "Content-Security-Policy")
    Assert.Contains("default-src 'none'", header "Content-Security-Policy")
    Assert.Equal("no-store", header "Cache-Control")

    let ticket = ticketIn page
    Assert.True(live ("signout:" + Records.digest ticket) world)
    for KeyValue(key, (value, _)) in world.Store do
        Assert.DoesNotContain(ticket, key + value)

[<Fact>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``a browser session that has run out is nobody's, and no question is asked`` () =
    let s = shared ()
    let world = { s.World with Store = s.World.Store.Remove s.HubotKey }
    let _, browser, response = get world s.Browser (signOutOf s.Octocat returning)
    Assert.StartsWith(chronaRedirect + "?", location response)
    Assert.False(browser.ContainsKey Web.SessionCookie)

[<Fact>]
[<Trait("Verifies", "FID-CEN-015")>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``while the store is down another person's session is neither ended nor said to be`` () =
    let s = shared ()
    let creating (op: StoreOp) = match op with | StoreCreate _ -> true | _ -> false
    let theirs (op: StoreOp) = op = StoreGet s.HubotKey

    // Who the browser belongs to is not known, or the question cannot be kept.
    for fails in [ (fun _ -> true); theirs; creating; deletes ] do
        let world, browser, response = callFailing fails s.World s.Browser "GET" (signOutOf s.Octocat returning) [] ""
        Assert.Equal(503, response.Status)
        Assert.Equal<Browser>(s.Browser, browser)
        Assert.True(live s.HubotKey world)
        // Trying again asks.
        let _, _, response = get world browser (signOutOf s.Octocat returning)
        ticketIn response |> ignore

    // A yes that could not be carried out asks again.
    let world, browser, page = get s.World s.Browser (signOutOf s.Octocat returning)
    let world, browser, response = answerWith deletes [] (ticketIn page) "yes" world browser
    Assert.Equal(503, response.Status)
    Assert.Equal<Browser>(s.Browser, browser)
    Assert.True(live s.HubotKey world)
    let after, _, response = answer (ticketIn response) "yes" world browser
    Assert.Equal(303, response.Status)
    Assert.False(live s.HubotKey after)

    // One that could not even be read says so, and can be sent again.
    let world, browser, page = get s.World s.Browser (signOutOf s.Octocat returning)
    let world, browser, response = answerWith (fun _ -> true) [] (ticketIn page) "yes" world browser
    Assert.Equal(503, response.Status)
    Assert.DoesNotContain("You are signed out", response.Body)
    Assert.Equal(303, (answer (ticketIn page) "yes" world browser |> fun (_, _, response) -> response).Status)

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``without a hint that proves who asks, neither session ends and nothing is asked`` () =
    let s = shared ()
    let foreign = (Jose.load foreignPem |> Result.toOption).Value
    let forged = Jose.sign [ foreign ] Jose.IdTokenType s.World.GitHub.Now (TimeSpan.FromMinutes 5.) { Issuer = issuer; Audience = chrona; Subject = "github:2"; Other = [ Jose.claim "sid" (s.HubotKey.Substring 8) ] }

    for address in [ "/oauth2/logout"; signOutOf { s.Octocat with Id = "" } []; signOutOf { s.Octocat with Id = forged } []; signOutOf { s.Octocat with Id = s.Octocat.Access } [] ] do
        let world, browser, response = get s.World s.Browser address
        Assert.Equal(400, response.Status)
        Assert.Equal<Browser>(s.Browser, browser)
        Assert.True(live s.OctocatKey world && live s.HubotKey world)
        Assert.DoesNotContain("hubot", response.Body)

    // An expired hint still proves who asks, and still only asks about the browser's session.
    let world = advance (TimeSpan.FromMinutes 30.) s.World
    let world, _, response = get world s.Browser (signOutOf s.Octocat returning)
    ticketIn response |> ignore
    Assert.False(live s.OctocatKey world)
    Assert.True(live s.HubotKey world)
