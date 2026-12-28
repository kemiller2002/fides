/// The client on wire `/v2` (WI-0064, FID-SES-008): a session kept in tab or
/// device storage holds no refresh token (the exchange's cookie carries it),
/// a memory-only session stays in memory and does not survive a reload, a
/// stored `/v1` session is discarded rather than migrated, and the cookie
/// jar, not the client's storage, is where the secret lives. The exchange is
/// the real one against simulated GitHub.
module Fides.Tests.CookieClientTests

open System
open Xunit
open Fides
open Fides.Client
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser
open Fides.Tests.CookieJar

type private World() =
    member val GitHub = initial epoch with get, set

/// The cookie-serving exchange as the browser reaches it: the jar's cookies
/// go with a `/v2` request, and a response's `Set-Cookie` goes into the jar.
let private exchangeOver (world: World) (jar: Jar) (path: string) (body: string) =
    async {
        let request: Service.HostRequest =
            { Method = "POST"
              Path = path
              Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ] @ jar.HeaderFor path
              Body = body }

        let next, (response: Service.HostResponse, _) = SimulatedHost.run true world.GitHub (Service.handle ExchangeFixture.cookieConfiguration request)
        world.GitHub <- next
        jar.Receive response.Headers
        return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
    }

let private disclosure =
    match PersistenceConsent.givenAfter "I understand the session lasts six months on this device" with
    | Ok consent -> consent
    | Error() -> failwith "consent"

/// Completes a sign-in on `client` through simulated GitHub.
let private completeSignIn (world: World) (browser: Browser) (client: FidesClient) (retention: Retention) =
    run (client.SignIn retention) |> ignore
    let authorizeUrl = Uri(Seq.last browser.Navigations)
    let query = authorizeUrl.Query.TrimStart('?').Split('&') |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1]) |> Map.ofArray
    let next, code = authorize octocat query["redirect_uri"] query["code_challenge"] world.GitHub
    world.GitHub <- next

    match run (client.CompleteCallback [ "code", code; "state", query["state"] ]) with
    | CompletedSignIn _ -> ()
    | other -> failwith $"sign-in failed: {other}"

let private cookieClient (browser: Browser) = FidesClient.createCookieSession SessionPolicy.unlimited configuration catalog browser.Ports

/// A person signed in over `/v2` with `retention`.
let private signedIn (retention: Retention) =
    let world, jar = World(), Jar()
    let browser = Browser(epoch, exchangeOver world jar)
    let client = cookieClient browser
    completeSignIn world browser client retention
    world, jar, browser, client

let private elapse (by: TimeSpan) (world: World) (browser: Browser) =
    world.GitHub <- advance by world.GitHub
    browser.Now <- browser.Now + by

let private token (client: FidesClient) =
    run (client.TokenProvider()) |> Result.defaultWith (fun e -> failwith $"expected a token, got {e}")

let private everythingStored (browser: Browser) =
    Seq.append browser.Tab.Values browser.Device.Values |> String.concat "\n"

let private bodiesTo (path: string) (browser: Browser) =
    browser.Posted |> Seq.filter (fun (p, _) -> p = path) |> Seq.map snd |> List.ofSeq

// ---------------------------------------------------------------------------

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a session-scoped v2 session keeps the refresh token in the cookie and nowhere the client can read it`` () =
    let _, jar, browser, client = signedIn SessionScoped
    Assert.Equal(SessionState.SignedIn { Provider = ProviderId "github"; Subject = "583231"; Login = "octocat"; Name = Some "The Octocat"; AuthenticatedAt = Some epoch }, client.State())
    let cookie = Assert.Single jar.Cookies
    Assert.True cookie.HttpOnly
    Assert.Empty jar.ScriptVisible
    Assert.Equal(None, cookie.MaxAge)

    // The tab's storage holds the access token and the marker, never the secret.
    let stored = everythingStored browser
    Assert.Contains("\"accessToken\"", stored)

    for secret in [ cookie.Value; "ghr_sim"; "fgb2" ] do
        Assert.DoesNotContain(secret, stored)
        Assert.DoesNotContain(secret, String.concat "\n" (browser.Posted |> Seq.map snd))

    Assert.Contains("cookie.", stored)
    Assert.Contains("\"retention\":\"session\"", Assert.Single(bodiesTo "/v2/token" browser))
    Assert.True(browser.Posted |> Seq.forall (fun (path, _) -> path.StartsWith "/v2/"))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a persistent v2 session puts a lifetime on the cookie and stores no refresh token on the device`` () =
    let _, jar, browser, _ = signedIn (Persistent disclosure)
    let cookie = Assert.Single jar.Cookies
    Assert.Equal(Some 15811200L, cookie.MaxAge)
    Assert.Contains("\"retention\":\"persistent\"", Assert.Single(bodiesTo "/v2/token" browser))
    Assert.NotEmpty browser.Device
    let stored = everythingStored browser

    for secret in [ cookie.Value; "ghr_sim"; "fgb2" ] do
        Assert.DoesNotContain(secret, stored)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 refresh sends no refresh token, rotates the cookie and continues the session`` () =
    let world, jar, browser, client = signedIn SessionScoped
    let first = token client
    let before = jar.Cookies.Head.Value
    elapse (TimeSpan.FromHours 8.) world browser
    let second = token client
    Assert.NotEqual(first, second)
    Assert.True(accessTokenValid (Secret.reveal second) world.GitHub)

    let request = Assert.Single(bodiesTo "/v2/refresh" browser)
    Assert.DoesNotContain("refreshToken\":\"", request)
    Assert.DoesNotContain("ghr_sim", request)
    Assert.DoesNotContain("fgb2", request)
    Assert.False((jar.Cookies.Head.Value = before))
    Assert.Equal(1, jar.Cookies.Length)
    Assert.Equal(SessionState.code (client.State()), "signed_in")

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a reload restores a tab-stored v2 session and refreshes it through the cookie`` () =
    let world, jar, browser, _ = signedIn SessionScoped
    let reloaded = cookieClient browser
    Assert.Equal("signed_in", SessionState.code (run (reloaded.Restore())))
    elapse (TimeSpan.FromHours 8.) world browser
    Assert.True(Result.isOk (run (reloaded.TokenProvider())))
    Assert.Equal(1, (bodiesTo "/v2/refresh" browser).Length)
    Assert.Equal(1, jar.Cookies.Length)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a memory-only session sets no cookie and does not survive a reload`` () =
    let world, jar, browser, client = signedIn MemoryOnly
    Assert.Empty jar.Cookies
    Assert.Contains("\"retention\":\"memory\"", Assert.Single(bodiesTo "/v2/token" browser))
    Assert.Empty browser.Tab
    Assert.Empty browser.Device
    Assert.True(Result.isOk (run (client.TokenProvider())))

    // The refresh token is in memory, as in v1, so it refreshes from the body.
    elapse (TimeSpan.FromHours 8.) world browser
    Assert.True(Result.isOk (run (client.TokenProvider())))
    Assert.Contains("refreshToken\":\"fgb2.", Assert.Single(bodiesTo "/v2/refresh" browser))
    Assert.Empty jar.Cookies

    // A reload is a new client over the same storage and the same cookie jar:
    // nothing resumes it.
    let reloaded = cookieClient browser
    Assert.Equal("signed_out", SessionState.code (run (reloaded.Restore())))
    Assert.Equal(Error TokenUnavailable.NoToken, run (reloaded.TokenProvider()))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a stored v1 session is discarded by a v2 client, not migrated`` () =
    let world, jar = World(), Jar()
    let browser = Browser(epoch, exchangeOver world jar)
    // A v1 client signs in with persistent retention: a real refresh token lands in local storage.
    let v1 = FidesClient.create configuration catalog browser.Ports
    completeSignIn world browser v1 (Persistent disclosure)
    Assert.Contains("fgb2.", everythingStored browser)
    Assert.Empty jar.Cookies
    Assert.NotEmpty browser.Device

    let v2 = cookieClient browser
    Assert.Equal("signed_out", SessionState.code (run (v2.Restore())))
    Assert.Empty browser.Device
    Assert.Empty browser.Tab
    Assert.Equal(Error TokenUnavailable.NoToken, run (v2.TokenProvider()))
    // Nothing was sent to the exchange on its account.
    Assert.Equal(1, browser.Posted.Count)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a lost cookie ends the session as expired, not revoked`` () =
    let world, jar, browser, client = signedIn SessionScoped
    jar.Clear()
    elapse (TimeSpan.FromHours 8.) world browser
    Assert.Equal(Error TokenUnavailable.Expired, run (client.TokenProvider()))
    Assert.Equal("expired", SessionState.code (client.State()))
    Assert.Empty browser.Tab
    // The exchange answered cookie_missing, which is never reported as a revocation.
    Assert.Contains("signed_out", browser.Broadcasts |> String.concat " ")

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a cookie the exchange cannot open ends the session as expired`` () =
    let world, jar, browser, client = signedIn SessionScoped
    let held = jar.Cookies.Head
    jar.Clear()
    jar.Receive [ "Set-Cookie", $"{held.Name}=garbage; Path=/v2; Secure; HttpOnly; SameSite=Strict" ]
    elapse (TimeSpan.FromHours 8.) world browser
    Assert.Equal(Error TokenUnavailable.Expired, run (client.TokenProvider()))

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``sign-out over v2 sends no refresh token, and the exchange deletes the cookie`` () =
    let world, jar, browser, client = signedIn SessionScoped
    let access = Secret.reveal (token client)
    Assert.Equal(RevokedAtProvider, run (client.SignOut()))
    let request = Assert.Single(bodiesTo "/v2/revoke" browser)
    Assert.DoesNotContain("refreshToken", request)
    Assert.Empty jar.Cookies
    Assert.Empty browser.Tab
    Assert.Equal(Error TokenUnavailable.NoToken, run (client.TokenProvider()))
    Assert.False(accessTokenValid access world.GitHub)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``signing out everywhere over v2 also ends the cookie and the grant`` () =
    let world, jar, browser, client = signedIn SessionScoped
    let access = Secret.reveal (token client)
    Assert.Equal(RevokedAtProvider, run (client.SignOutEverywhere()))
    Assert.Equal(1, (bodiesTo "/v2/revoke-grant" browser).Length)
    Assert.DoesNotContain("refreshToken", Assert.Single(bodiesTo "/v2/revoke-grant" browser))
    Assert.Empty jar.Cookies
    Assert.False(accessTokenValid access world.GitHub)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v1 client is unchanged and speaks only v1`` () =
    let world, jar = World(), Jar()
    let browser = Browser(epoch, exchangeOver world jar)
    let client = FidesClient.create configuration catalog browser.Ports
    completeSignIn world browser client SessionScoped
    elapse (TimeSpan.FromHours 8.) world browser
    Assert.True(Result.isOk (run (client.TokenProvider())))
    Assert.Empty jar.Cookies
    Assert.True(browser.Posted |> Seq.forall (fun (path, _) -> path.StartsWith "/v1/"))
    Assert.Contains("refreshToken\":\"fgb2.", Assert.Single(bodiesTo "/v1/refresh" browser))

// ---------------------------------------------------------------------------
// A refresh answered after the session it renews has ended.

/// A client whose refresh the exchange has answered, with the answer still on
/// its way: `deliver` lets it arrive and returns what the caller is given.
let private refreshOnItsWay (create: Browser -> FidesClient) (retention: Retention) =
    let world, jar = World(), Jar()
    let browser = Browser(epoch, exchangeOver world jar)
    let client = create browser
    completeSignIn world browser client retention
    elapse (TimeSpan.FromHours 8.) world browser
    let answered = Threading.Tasks.TaskCompletionSource()
    let arrive = Threading.Tasks.TaskCompletionSource()

    browser.Exchange <-
        fun path body ->
            async {
                if path.EndsWith "/refresh" then
                    // The browser applies the cookie when the answer arrives.
                    let late = Jar()
                    late.Receive [ for cookie in jar.Cookies -> "Set-Cookie", $"{cookie.Name}={cookie.Value}; Path={cookie.Path}" ]
                    let! answer = exchangeOver world late path body
                    answered.SetResult()
                    do! Async.AwaitTask arrive.Task
                    jar.Receive [ for cookie in late.Cookies -> "Set-Cookie", $"{cookie.Name}={cookie.Value}; Path={cookie.Path}" ]
                    return answer
                else
                    return! exchangeOver world jar path body
            }

    let refresh = client.TokenProvider() |> Async.StartAsTask
    Assert.True(answered.Task.Wait(TimeSpan.FromSeconds 30.))

    world,
    jar,
    browser,
    client,
    fun () ->
        arrive.SetResult()
        refresh.Result

let private liveTokens (world: World) =
    world.GitHub.AccessTokens |> Map.toList |> List.map fst |> List.filter (fun token -> accessTokenValid token world.GitHub)

[<Theory>]
[<InlineData(false, false, true)>]
[<InlineData(false, true, true)>]
[<InlineData(false, true, false)>]
[<InlineData(true, false, true)>]
[<InlineData(true, true, true)>]
[<InlineData(true, true, false)>]
[<Trait("Verifies", "FID-SES-007")>]
let ``a refresh answered after sign-out restores nothing, and the token it brought is revoked`` (v2: bool) (stored: bool) (here: bool) =
    let create = if v2 then cookieClient else (fun browser -> FidesClient.create configuration catalog browser.Ports)
    let world, jar, browser, client, deliver = refreshOnItsWay create (if stored then SessionScoped else MemoryOnly)

    // Signed out in this tab, or told that another tab was.
    if here then run (client.SignOut()) |> ignore else run (client.Receive(FidesClient.message configuration "signed_out"))

    let told = browser.Broadcasts.Count
    // Revoking the old token here ends the grant at GitHub, and the late token with it.
    Assert.Equal((if here then 0 else 1), (liveTokens world).Length)
    Assert.Equal(Error TokenUnavailable.NoToken, deliver ())
    Assert.Equal("signed_out", SessionState.code (client.State()))
    Assert.Empty browser.Tab
    Assert.Empty browser.Device
    Assert.Empty jar.Cookies
    Assert.Equal(told, browser.Broadcasts.Count)
    Assert.Empty(liveTokens world)

[<Theory>]
[<InlineData true>]
[<InlineData false>]
[<Trait("Verifies", "FID-SES-007")>]
let ``a refresh of an ended session does not replace a newer sign-in`` (v2: bool) =
    let create = if v2 then cookieClient else (fun browser -> FidesClient.create configuration catalog browser.Ports)
    let world, jar, browser, client, deliver = refreshOnItsWay create SessionScoped
    run (client.Receive(FidesClient.message configuration "signed_out"))
    completeSignIn world browser client SessionScoped
    let newer = token client
    Assert.Equal(Ok newer, deliver ())
    Assert.Equal(newer, token client)
    Assert.Equal("signed_in", SessionState.code (client.State()))
    Assert.True(accessTokenValid (Secret.reveal newer) world.GitHub)
    // Under v2 the late answer's cookie is the browser's only one: it stays.
    Assert.Equal((if v2 then 1 else 0), jar.Cookies.Length)
    elapse (TimeSpan.FromHours 8.) world browser
    browser.Exchange <- exchangeOver world jar
    Assert.True(Result.isOk (run (client.TokenProvider())))

[<Fact>]
[<Trait("Verifies", "FID-SES-007")>]
let ``a refresh waiting for another tab's lock when the session ends is never sent`` () =
    let world, jar = World(), Jar()
    let browser = Browser(epoch, exchangeOver world jar)
    let client = FidesClient.create configuration catalog browser.Ports
    completeSignIn world browser client MemoryOnly
    elapse (TimeSpan.FromHours 8.) world browser
    let lockKey = $"fides.{configuration.Application}.refresh-lock"
    browser.Device[lockKey] <- Codec.encodeClaim { Owner = "another-tab"; ExpiresAt = browser.Now.AddSeconds 10. }
    let refresh = client.TokenProvider() |> Async.StartAsTask
    // Its first look finds the lock held; it looks again every 100 ms.
    Threading.Thread.Sleep 50
    Assert.False refresh.IsCompleted

    run (client.Receive(FidesClient.message configuration "signed_out"))
    browser.Device.Remove lockKey |> ignore
    Assert.Equal(Error TokenUnavailable.NoToken, refresh.Result)
    Assert.Empty(bodiesTo "/v1/refresh" browser)
