/// The Arca gateway: an application reaches its own repositories with the
/// signed-in person's GitHub authority, and nothing else.
module Fides.Tests.Central.CentralGatewayTests

open System
open Xunit
open Fides
open Fides.Authority
open Fides.Acceptance.GitHubSimulator
open Fides.Tests.Central.CentralHarness

let private signedIn (client: string) (redirect: string) =
    let world, _, tokens = signIn octocat client redirect start noCookies
    world, tokens

[<Fact>]
[<Trait("Verifies", "FID-CEN-011")>]
let ``an application reads and writes its repository with the person's GitHub token, which it never sees`` () =
    resetTranscript ()
    let world, tokens = signedIn chrona chronaRedirect
    let world, response = gateway world "PUT" $"/repos/{chronaRepository}/contents/entries/1.json" tokens.Access [] """{"message":"add","content":"e30="}"""
    Assert.Equal(201, response.Status)
    let world, response = gateway world "GET" $"/repos/{chronaRepository}/contents/entries/1.json" tokens.Access [] ""
    Assert.Equal(200, response.Status)
    Assert.Contains("e30=", response.Body)
    let world, response = gateway world "GET" "/user" tokens.Access [] ""
    Assert.Contains("\"login\":\"octocat\"", response.Body)

    // GitHub was called with the person's own user token, never the
    // application's token and never an installation token.
    let calls = world.GitHub.Requests |> List.filter (fun request -> request.Url.Contains "/contents/")
    Assert.Equal(2, calls.Length)

    for request in calls do
        let authorization = request.Headers |> List.find (fun (name, _) -> name = "Authorization") |> snd
        Assert.StartsWith("Bearer ghu_sim_", authorization)

    Assert.DoesNotContain("ghu_", disclosed ())
    Assert.DoesNotContain("ghr_", disclosed ())

[<Fact>]
[<Trait("Verifies", "FID-CEN-012")>]
let ``one application's token cannot reach another's repository, though the person can reach both`` () =
    let world, chronaTokens = signedIn chrona chronaRedirect
    // The person has GitHub access to both repositories.
    Assert.True(world.GitHub.Readable.Contains(probeRepository, octocat.Id))
    let before = githubRequests world

    for httpMethod, path in
        [ "GET", $"/repos/{probeRepository}"
          "GET", $"/repos/{probeRepository}/contents/secret.json"
          "PUT", $"/repos/{probeRepository}/contents/secret.json"
          "GET", "/repos/ACME/Probe-Data/contents/secret.json"
          "GET", "/repos/acme/unregistered/contents/x" ] do
        let after, response = gateway world httpMethod path chronaTokens.Access [] "{}"
        Assert.Equal(403, response.Status)
        // Refused by the gateway: GitHub is never asked, nothing is written.
        Assert.Equal(before, githubRequests after)
        Assert.True(after.GitHub.Files.IsEmpty)

    // The other application reaches its own repository, and not Chrona's.
    let world, _, probeTokens = signIn octocat probe probeRedirect world noCookies
    let world, response = gateway world "GET" $"/repos/{probeRepository}" probeTokens.Access [] ""
    Assert.Equal(200, response.Status)
    let _, response = gateway world "GET" $"/repos/{chronaRepository}" probeTokens.Access [] ""
    Assert.Equal(403, response.Status)

[<Fact>]
[<Trait("Verifies", "FID-CEN-012")>]
let ``a read-only application cannot write, whatever the person may do at GitHub`` () =
    let world, tokens = signedIn specula speculaRedirect
    let world, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(200, response.Status)
    let before = githubRequests world

    for httpMethod in [ "PUT"; "POST"; "PATCH"; "DELETE" ] do
        let after, response = gateway world httpMethod $"/repos/{chronaRepository}/contents/x.json" tokens.Access [] "{}"
        Assert.Equal(403, response.Status)
        Assert.Contains("write_not_permitted", response.Body)
        Assert.Equal(before, githubRequests after)

[<Fact>]
[<Trait("Verifies", "FID-CEN-013")>]
let ``GitHub's own refusal stands: a person who cannot write or read is denied`` () =
    // A person with read-only access at GitHub, through an application that may write.
    let world = { start with GitHub = start.GitHub |> grantReadOnly chronaRepository hubot }
    let world, _, tokens = signIn hubot chrona chronaRedirect world noCookies
    let world, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(200, response.Status)
    let world, response = gateway world "PUT" $"/repos/{chronaRepository}/contents/x.json" tokens.Access [] "{}"
    Assert.Equal(403, response.Status)
    Assert.True(world.GitHub.Files.IsEmpty)

    // Access removed at GitHub (membership ended, repository deselected or
    // App uninstalled): the very next operation is denied.
    let removed = { world with GitHub = { world.GitHub with Readable = Set.empty; ReadOnly = Set.empty } }
    let _, response = gateway removed "GET" $"/repos/{chronaRepository}" tokens.Access [] ""
    Assert.Equal(404, response.Status)

[<Theory>]
[<Trait("Verifies", "FID-CEN-014")>]
[<InlineData("DELETE", "/repos/acme/chrona-data")>]
[<InlineData("PATCH", "/repos/acme/chrona-data")>]
[<InlineData("GET", "/repos/acme/chrona-data/hooks")>]
[<InlineData("POST", "/repos/acme/chrona-data/hooks")>]
[<InlineData("GET", "/repos/acme/chrona-data/actions/secrets")>]
[<InlineData("PUT", "/repos/acme/chrona-data/collaborators/mallory")>]
[<InlineData("GET", "/repos/acme/chrona-data/../probe-data/contents/x")>]
[<InlineData("GET", "/repos/acme/chrona-data/contents/../../probe-data")>]
[<InlineData("GET", "/repos/acme/chrona-data%2F..%2Fprobe-data/contents/x")>]
[<InlineData("GET", "/repos/acme/chrona-data/contents/%2e%2e/x")>]
[<InlineData("GET", "/repos/acme//chrona-data/contents/x")>]
[<InlineData("GET", "/repos/acme/chrona-data/contents/a\\b")>]
[<InlineData("GET", "/user/repos")>]
[<InlineData("GET", "/orgs/acme/members")>]
[<InlineData("POST", "/user")>]
[<InlineData("GET", "/applications/x/token")>]
[<InlineData("POST", "/graphql")>]
[<InlineData("TRACE", "/repos/acme/chrona-data")>]
let ``the gateway serves a repository's data and nothing else`` (httpMethod: string, path: string) =
    let world, tokens = signedIn chrona chronaRedirect
    let after, response = gateway world httpMethod path tokens.Access [] "{}"
    Assert.Equal(403, response.Status)
    Assert.Equal(githubRequests world, githubRequests after)

[<Fact>]
[<Trait("Verifies", "FID-CEN-012")>]
let ``a token is refused from another application's origin, and preflight admits registered origins only`` () =
    let world, tokens = signedIn chrona chronaRedirect
    let after, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [ "Origin", "https://probe.example" ] ""
    Assert.Equal(403, response.Status)
    Assert.Equal(githubRequests world, githubRequests after)

    let _, response = gateway world "GET" $"/repos/{chronaRepository}" tokens.Access [ "Origin", "https://chrona.test" ] ""
    Assert.Equal(200, response.Status)
    Assert.Contains(("Access-Control-Allow-Origin", "https://chrona.test"), response.Headers)
    Assert.DoesNotContain(response.Headers, fun (name, _) -> name = "Access-Control-Allow-Credentials")

    let _, _, response = call world noCookies "OPTIONS" $"/arca/repos/{chronaRepository}" [ "Origin", "https://evil.example" ] ""
    Assert.DoesNotContain(response.Headers, fun (name, _) -> name = "Access-Control-Allow-Origin")

let private keptAlive (minutes: float) (world: World) (tokens: Tokens) =
    // Uses the session every 50 minutes so that it does not go idle.
    let steps = int (minutes / 50.)

    let world, tokens =
        [ 1..steps ]
        |> List.fold
            (fun (world, tokens: Tokens) _ ->
                let world, response = refresh chrona tokens.Refresh (advance (TimeSpan.FromMinutes 50.) world)
                Assert.Equal(200, response.Status)
                world, tokensOf response)
            (world, tokens)

    advance (TimeSpan.FromMinutes(minutes - float steps * 50.)) world, tokens

let private renewals (world: World) =
    world.GitHub.Requests |> List.filter (fun request -> request.Body.Contains "grant_type=refresh_token") |> List.length

[<Fact>]
[<Trait("Verifies", "FID-CEN-008")>]
let ``GitHub's token is renewed on the server, once, without the application noticing`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    // GitHub's access token lives eight hours, as does this session: in its
    // last minute the stored token is within the renewal margin.
    let world, tokens = keptAlive 479.5 world tokens
    Assert.Equal(0, renewals world)
    let world, response = refresh chrona tokens.Refresh world
    Assert.Equal(200, response.Status)
    Assert.Equal(1, renewals world)
    Assert.DoesNotContain("ghu_", response.Body)
    // The renewed grant was stored, sealed: the next call uses it and does not renew again.
    let world, response = gateway world "GET" $"/repos/{chronaRepository}" (tokensOf response).Access [] ""
    Assert.Equal(200, response.Status)
    Assert.Equal(1, renewals world)
    Assert.DoesNotContain("ghu_", sprintf "%A" world.Store)

[<Fact>]
[<Trait("Verifies", "FID-CEN-008")>]
let ``a concurrent renewal waits rather than spending GitHub's refresh token twice`` () =
    let world, _, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world, tokens = keptAlive 479.5 world tokens
    let key = world.Store |> Map.toList |> List.map fst |> List.find (fun key -> key.StartsWith "session:")
    // Another request holds the renewal.
    let held = { world with Store = world.Store.Add("renewing:" + key.Substring 8, ("1", world.GitHub.Now.AddSeconds 15.)) }
    let held, response = refresh chrona tokens.Refresh held
    Assert.Equal(503, response.Status)
    Assert.Equal(0, renewals held)
    // The application's refresh token was put back: once the other request
    // is done, the same token works.
    let released = { held with Store = held.Store.Remove("renewing:" + key.Substring 8) }
    let released, response = refresh chrona tokens.Refresh released
    Assert.Equal(200, response.Status)
    Assert.Equal(1, renewals released)

let private sessionOf (world: World) =
    world.Store |> Map.toList |> List.pick (fun (key, (value, _)) -> if key.StartsWith "session:" then Records.decodeSession value else None)

/// Uses the session once more: it works, and GitHub is not asked to renew
/// the grant a second time.
let private stillRenewedOnce (access: string) (world: World) =
    let world, response = gateway world "GET" $"/repos/{chronaRepository}" access [] ""
    Assert.Equal(200, response.Status)
    Assert.Equal(1, renewals world)

/// A signed-in application half an hour after its last call, in the last
/// minute of the GitHub token its session holds, and an access token that
/// is still good.
let private aboutToRenew () =
    let world, _, first = signIn octocat chrona chronaRedirect start noCookies
    let world, tokens = keptAlive 477. world first
    // An access token issued now, whose session is then not used for two
    // minutes and a half.
    let world, response = refresh chrona tokens.Refresh world
    let tokens = tokensOf response
    Assert.Equal(0, renewals world)
    advance (TimeSpan.FromMinutes 2.5) world, tokens

[<Fact>]
[<Trait("Verifies", "FID-CEN-008")>]
let ``a request that read the session before a renewal does not put the spent grant back`` () =
    let world, tokens = aboutToRenew ()

    // A request has read the session and is about to record its use.
    let world, inFlight =
        suspended (fun _ op -> op.IsStoreReplace) world "GET" "/oauth2/userinfo" [ "Authorization", "Bearer " + tokens.Access ] ""

    Assert.True(waiting inFlight)

    // Another request renews GitHub's grant.
    let world, response = refresh chrona tokens.Refresh world
    Assert.Equal(200, response.Status)
    Assert.Equal(1, renewals world)
    let renewed = (sessionOf world).Grant

    // The first request finishes. The renewed grant stands: GitHub's old
    // refresh token is spent, so the session would end at its next use.
    let world, response = resume world inFlight
    Assert.Equal(200, response.Status)
    Assert.Equal(renewed, (sessionOf world).Grant)
    stillRenewedOnce tokens.Access world

[<Fact>]
[<Trait("Verifies", "FID-CEN-008")>]
let ``a request that read the session before a renewal does not spend the old refresh token after it`` () =
    let world, tokens = aboutToRenew ()

    // A request has read the session, found its grant about to run out, and
    // is about to take the renewal lock.
    let world, inFlight =
        suspended (fun _ op -> match op with | StoreCreate(key, _, _) -> key.StartsWith "renewing:" | _ -> false) world "GET" $"/arca/repos/{chronaRepository}" [ "Authorization", "Bearer " + tokens.Access ] ""

    Assert.True(waiting inFlight)

    // Another request renews the grant and gives the lock back first.
    let world, response = refresh chrona tokens.Refresh world
    Assert.Equal(200, response.Status)

    let world, response = resume world inFlight
    Assert.Equal(200, response.Status)
    stillRenewedOnce tokens.Access world

[<Fact>]
[<Trait("Verifies", "FID-CEN-008")>]
let ``a renewed grant is stored although the session was used while GitHub answered`` () =
    let world, tokens = aboutToRenew ()

    // GitHub has renewed the grant; the request is about to store it.
    let world, inFlight =
        suspended (fun world op -> op.IsStoreReplace && renewals world = 1) world "POST" "/oauth2/token" [ "Content-Type", "application/x-www-form-urlencoded" ] (form [ "grant_type", "refresh_token"; "client_id", chrona; "refresh_token", tokens.Refresh ])

    Assert.True(waiting inFlight)

    // Another request records its use of the session meanwhile.
    let before = sessionOf world
    let world, _, response = call world noCookies "GET" "/oauth2/userinfo" [ "Authorization", "Bearer " + tokens.Access ] ""
    Assert.Equal(200, response.Status)
    let used = sessionOf world
    Assert.True(used.SeenAt > before.SeenAt)

    let world, response = resume world inFlight
    Assert.Equal(200, response.Status)
    Assert.NotEqual<string>(before.Grant, (sessionOf world).Grant)
    Assert.Equal(used.SeenAt, (sessionOf world).SeenAt)
    stillRenewedOnce tokens.Access world

/// Every order in which the session and renewal-lock steps of several
/// requests can fall, and where each order leaves the world.
let rec private interleavings (world: World) (requests: Effect<Service.HostResponse * Service.AuditRecord> list) : World list =
    let shared (_: World) (op: StoreOp) =
        match op with
        | StoreGet key
        | StoreCreate(key, _, _)
        | StoreDelete key -> key.StartsWith "session:" || key.StartsWith "renewing:"
        | StoreReplace _ -> true
        | _ -> false

    // One step: the operation a request waits at, then on to its next one.
    let advanceOne world request =
        let first = ref true
        runUntil (fun world op -> if first.Value then first.Value <- false; false else shared world op) world request

    match requests |> List.indexed |> List.filter (fun (_, request) -> not request.IsDone) with
    | [] -> [ world ]
    | unfinished ->
        unfinished
        |> List.collect (fun (index, request) ->
            let world, rest = advanceOne world request
            interleavings world (List.updateAt index rest requests))

[<Fact>]
[<Trait("Verifies", "FID-CEN-008")>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``in every order of concurrent requests a renewed grant is kept and an ended session stays ended`` () =
    let world, tokens = aboutToRenew ()
    let bearer = [ "Authorization", "Bearer " + tokens.Access ]
    let request httpMethod path headers body : Service.HostRequest = { Method = httpMethod; Path = path; Headers = headers; Body = body }
    let using = request "GET" "/oauth2/userinfo" bearer ""
    let reading = request "GET" $"/arca/repos/{chronaRepository}" bearer ""
    let refreshing = request "POST" "/oauth2/token" [ "Content-Type", "application/x-www-form-urlencoded" ] (form [ "grant_type", "refresh_token"; "client_id", chrona; "refresh_token", tokens.Refresh ])
    let signingOut = request "GET" ("/oauth2/logout?" + form [ "id_token_hint", tokens.Id ]) [] ""
    let outcomes requests = interleavings world (requests |> List.map (Authority.handle configuration))

    let kept = [ [ using; refreshing ]; [ using; reading ]; [ reading; refreshing ]; [ reading; reading ] ] |> List.collect outcomes
    Assert.True(kept.Length > 100)

    for world in kept do
        stillRenewedOnce tokens.Access world

    let ended = [ [ using; signingOut ]; [ reading; signingOut ]; [ refreshing; signingOut ] ] |> List.collect outcomes
    Assert.True(ended.Length > 30)

    for world in ended do
        Assert.False(world.Store |> Map.exists (fun key _ -> key.StartsWith "session:"))

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``a renewal in flight when the person signs out does not bring the session back`` () =
    let world, browser, first = signIn octocat chrona chronaRedirect start noCookies
    let world, tokens = keptAlive 479.5 world first
    let sessions (world: World) = world.Store |> Map.filter (fun key _ -> key.StartsWith "session:") |> Map.count

    // The application refreshes; GitHub has renewed the grant and the
    // request is about to store it.
    let world, inFlight =
        suspended (fun world _ -> renewals world = 1) world "POST" "/oauth2/token" [ "Content-Type", "application/x-www-form-urlencoded" ] (form [ "grant_type", "refresh_token"; "client_id", chrona; "refresh_token", tokens.Refresh ])

    Assert.True(waiting inFlight)
    Assert.Equal(1, renewals world)

    // The person signs out before it does.
    let world, _, response = get world browser ("/oauth2/logout?" + form [ "id_token_hint", first.Id ])
    Assert.Equal(200, response.Status)
    Assert.Equal(0, sessions world)

    // The request finishes: it is refused, and the session stays ended.
    let world, response = resume world inFlight
    Assert.Equal("invalid_grant", field "error" response.Body)
    Assert.Equal(0, sessions world)
    Assert.False(world.Store |> Map.exists (fun key _ -> key.StartsWith "renewing:"))
    let _, _, response = get world browser (authorizePath probe probeRedirect [ "prompt", "none" ])
    Assert.Equal("login_required", (queryOf (location response))["error"])

[<Fact>]
[<Trait("Verifies", "FID-CEN-010")>]
let ``a grant GitHub will not renew ends the session`` () =
    let world, browser, tokens = signIn octocat chrona chronaRedirect start noCookies
    let world, tokens = keptAlive 479.5 world tokens
    let world = { world with GitHub = withdrawAuthorization octocat world.GitHub }
    let world, response = refresh chrona tokens.Refresh world
    Assert.Equal("invalid_grant", field "error" response.Body)
    Assert.False(world.Store |> Map.exists (fun key _ -> key.StartsWith "session:"))
    let _, _, response = get world browser (authorizePath probe probeRedirect [ "prompt", "none" ])
    Assert.Equal("login_required", (queryOf (location response))["error"])
