/// The Lambda function in process, with its real HttpClient path pointed at
/// the GitHub simulator: local emulation of the deployed function.
module Fides.Hosting.Aws.Tests.FunctionTests

open System
open System.Net.Http
open System.Threading.Tasks
open Amazon.Lambda.TestUtilities
open Xunit
open Fides
open Fides.Hosting
open Fides.Hosting.Aws
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios

let private ports (handler: HttpMessageHandler) (timeout: TimeSpan) (world: unit -> World) secretAvailable =
    let client = new HttpClient(handler)

    { Send = HttpPort.send client timeout
      SendWithin = fun budgeted -> HttpPort.send client (min budgeted timeout)
      ReadSecret = fun (SecretReference reference) -> Task.FromResult(if secretAvailable then Ok(Secret.create (fixtureSecretFor reference)) else Error())
      Now = fun () -> (world ()).Now }

let private invoke (ports: Ports) (event) =
    let context = TestLambdaContext()
    let logger = TestLambdaLogger()
    context.Logger <- logger
    let aegis, _ = Collecting.aegis ()
    let response = (Function.handle aegis ExchangeFixture.configuration ports event context).GetAwaiter().GetResult()
    response, logger.Buffer.ToString()

let private tokenEvent (code: string) =
    Events.event
        "POST"
        "/v1/token"
        [ "content-type", "application/json"; "origin", "https://chrona.example" ]
        (Some(tokenBody chrona code verifier chrona.RedirectUris.Head))

[<Fact>]
[<Trait("Verifies", "FID-HOST-002")>]
let ``a sign-in through the Lambda function reaches GitHub over HTTP and returns the tokens`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let response, log = invoke (ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true) (tokenEvent context.Code)
    Assert.Equal(200, response.StatusCode)
    Assert.Equal(Some "octocat", JsonRead.object (JsonRead.child "identity" >> Option.bind (JsonRead.string "login")) response.Body)
    Assert.Equal("https://chrona.example", response.Headers["Access-Control-Allow-Origin"])
    Assert.Contains("\"outcome\":\"signed_in\"", log)
    Assert.Contains("\"application\":\"chrona-test\"", log)

[<Fact>]
[<Trait("Verifies", "FID-EXC-005")>]
let ``the function's log carries the audit line and no secret material`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let _, log = invoke (ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true) (tokenEvent context.Code)

    for secret in [ "ghu_sim"; "ghr_sim"; context.Code; fixtureClientSecret; verifier ] do
        Assert.DoesNotContain(secret, log)

[<Fact>]
[<Trait("Verifies", "FID-EXC-004")>]
let ``GitHub unreachable over HTTP is a typed outage`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler({ world with Outage = NetworkDown })
    let response, log = invoke (ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true) (tokenEvent context.Code)
    Assert.Equal(503, response.StatusCode)
    Assert.Equal("""{"error":"provider_unavailable"}""", response.Body)
    Assert.Contains("provider_unavailable", log)

type private SlowHandler() =
    inherit HttpMessageHandler()

    override _.SendAsync(_, cancellationToken) =
        task {
            do! Task.Delay(TimeSpan.FromSeconds 30., cancellationToken)
            return new HttpResponseMessage()
        }

[<Fact>]
[<Trait("Verifies", "FID-EXC-004")>]
let ``GitHub timing out is a typed outage, within the timeout`` () =
    let _, context = signedInAtGitHub chrona octocat (initial epoch)
    let clock = Diagnostics.Stopwatch.StartNew()
    let response, _ = invoke (ports (new SlowHandler()) (TimeSpan.FromMilliseconds 200.) (fun () -> initial epoch) true) (tokenEvent context.Code)
    Assert.Equal(503, response.StatusCode)
    Assert.True(clock.Elapsed < TimeSpan.FromSeconds 10., $"took {clock.Elapsed}")

[<Fact>]
let ``a missing client secret refuses without calling GitHub`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let response, _ = invoke (ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) false) (tokenEvent context.Code)
    Assert.Equal(500, response.StatusCode)
    Assert.Empty handler.World.Requests

[<Fact>]
[<Trait("Verifies", "FID-HOST-005")>]
let ``a preflight through the function answers with the exact origin`` () =
    let handler = new SimulatorHttpHandler(initial epoch)
    let event = Events.event "OPTIONS" "/v1/token" [ "origin", "https://summa.example" ] None
    let response, _ = invoke (ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true) event
    Assert.Equal(204, response.StatusCode)
    Assert.Equal("https://summa.example", response.Headers["Access-Control-Allow-Origin"])

[<Fact>]
let ``the hosting configuration loader reports a missing or invalid document`` () =
    Assert.True(Result.isError (Host.configuration None))
    Assert.True(Result.isError (Host.configuration (Some "{}")))
    Assert.True(Result.isOk (Host.configuration (Some ExchangeFixture.configurationDocument)))

// ---------------------------------------------------------------------------
// Wire /v2 through the Lambda function (WI-0064, FID-SES-008): the cookie
// crosses the API Gateway payload exactly as the template and adapter
// promise, with the real HttpClient path pointed at the simulator.

let private invokeWith (configuration: Configuration) (ports: Ports) event =
    let context = TestLambdaContext()
    let logger = TestLambdaLogger()
    context.Logger <- logger
    let aegis, _ = Collecting.aegis ()
    let response = (Function.handle aegis configuration ports event context).GetAwaiter().GetResult()
    response, logger.Buffer.ToString()

let private v2Headers = [ "content-type", "application/json"; "origin", "https://chrona.example" ]

let private v2TokenEvent (code: string) =
    let body = Protocol.encodeTokenRequestV2 Protocol.CookieRetention.Persistent { Application = "chrona-test"; Code = code; CodeVerifier = verifier; RedirectUri = chrona.RedirectUris.Head }
    Events.event "POST" "/v2/token" v2Headers (Some body)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 sign-in through the function sets the cookie in the response's cookies list with its attributes intact`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let response, log = invokeWith ExchangeFixture.cookieConfiguration (ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true) (v2TokenEvent context.Code)
    Assert.Equal(200, response.StatusCode)
    let cookie = Assert.Single response.Cookies
    Assert.StartsWith("__Secure-fides-chrona-test=fsc1.", cookie)
    Assert.EndsWith("; Path=/v2; Secure; HttpOnly; SameSite=Strict; Max-Age=15811200", cookie)
    Assert.DoesNotContain("Domain", cookie)
    // Nothing in the response carries the refresh token, and `Set-Cookie` is not a header.
    Assert.False(response.Headers.ContainsKey "Set-Cookie")
    Assert.DoesNotContain("\"refreshToken\":", response.Body)
    Assert.DoesNotContain("ghr_sim", response.Body + cookie)
    Assert.Equal("https://chrona.example", response.Headers["Access-Control-Allow-Origin"])
    Assert.Equal("true", response.Headers["Access-Control-Allow-Credentials"])
    // The log carries the audit line and nothing of the cookie.
    Assert.Contains("\"outcome\":\"signed_in\"", log)
    Assert.DoesNotContain(cookie.Substring(cookie.IndexOf '=' + 1, 40), log)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 refresh through the function reads the cookie API Gateway lists apart and rotates it`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let p = ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true
    let signedIn, _ = invokeWith ExchangeFixture.cookieConfiguration p (v2TokenEvent context.Code)
    let first = Assert.Single signedIn.Cookies
    let pair = first.Substring(0, first.IndexOf ';')

    let refresh =
        Events.read (
            Events.jsonWithCookies "POST" "/v2/refresh" v2Headers [ pair ] (Some(Protocol.encodeRefreshRequestCookie { Application = "chrona-test"; RefreshToken = ""; Tenant = None }))
        )

    let refreshed, _ = invokeWith ExchangeFixture.cookieConfiguration p refresh
    Assert.Equal(200, refreshed.StatusCode)
    Assert.False((first = Assert.Single refreshed.Cookies))
    Assert.DoesNotContain("\"refreshToken\":", refreshed.Body)

    // No cookie in the event is `cookie_missing`, a 401 with nothing set.
    let missing, _ = invokeWith ExchangeFixture.cookieConfiguration p (Events.event "POST" "/v2/refresh" v2Headers (Some(Protocol.encodeRefreshRequestCookie { Application = "chrona-test"; RefreshToken = ""; Tenant = None })))
    Assert.Equal(401, missing.StatusCode)
    Assert.Equal("""{"error":"cookie_missing"}""", missing.Body)
    Assert.True(isNull missing.Cookies || missing.Cookies.Length = 0)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 preflight allows credentials for a registered origin only, and v1's never does`` () =
    let handler = new SimulatorHttpHandler(initial epoch)
    let p = ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true

    let preflight path origin = invokeWith ExchangeFixture.cookieConfiguration p (Events.event "OPTIONS" path [ "origin", origin ] None) |> fst

    let allowed = preflight "/v2/refresh" "https://chrona.example"
    Assert.Equal(204, allowed.StatusCode)
    Assert.Equal("https://chrona.example", allowed.Headers["Access-Control-Allow-Origin"])
    Assert.Equal("true", allowed.Headers["Access-Control-Allow-Credentials"])

    let denied = preflight "/v2/refresh" "https://attacker.example"
    Assert.Equal(403, denied.StatusCode)
    Assert.False(denied.Headers.ContainsKey "Access-Control-Allow-Credentials")
    Assert.False(denied.Headers.ContainsKey "Access-Control-Allow-Origin")

    let v1 = preflight "/v1/refresh" "https://chrona.example"
    Assert.Equal(204, v1.StatusCode)
    Assert.False(v1.Headers.ContainsKey "Access-Control-Allow-Credentials")

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the function serves v2 only to applications on the exchange's site and v1 to all`` () =
    let world, context = signedInAtGitHub summa octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world |> grantRead "echelon-data/summa" octocat)
    let p = ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true

    let v2Body = Protocol.encodeTokenRequestV2 Protocol.CookieRetention.Session { Application = "summa-test"; Code = context.Code; CodeVerifier = verifier; RedirectUri = summa.RedirectUris.Head }
    let off, _ = invokeWith ExchangeFixture.cookieConfiguration p (Events.event "POST" "/v2/token" [ "content-type", "application/json"; "origin", "https://summa.example" ] (Some v2Body))
    Assert.Equal(404, off.StatusCode)
    Assert.True(isNull off.Cookies || off.Cookies.Length = 0)
    Assert.Empty handler.World.Requests

    let v1, _ = invokeWith ExchangeFixture.cookieConfiguration p (Events.event "POST" "/v1/token" [ "content-type", "application/json"; "origin", "https://summa.example" ] (Some(tokenBody summa context.Code verifier summa.RedirectUris.Head)))
    Assert.Equal(200, v1.StatusCode)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the function refuses to serve v2 when the sealing key cannot be read, without calling GitHub`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let response, _ = invokeWith ExchangeFixture.cookieConfiguration (ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) false) (v2TokenEvent context.Code)
    Assert.Equal(500, response.StatusCode)
    Assert.True(isNull response.Cookies || response.Cookies.Length = 0)
    Assert.Empty handler.World.Requests

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a v2 revoke through the function deletes the cookie in the cookies list`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let p = ports handler (TimeSpan.FromSeconds 5.) (fun () -> handler.World) true
    let signedIn, _ = invokeWith ExchangeFixture.cookieConfiguration p (v2TokenEvent context.Code)
    let pair = (Assert.Single signedIn.Cookies) |> fun c -> c.Substring(0, c.IndexOf ';')
    let access = (field "accessToken" signedIn.Body).Value
    let body = Protocol.encodeRevokeRequest { Application = "chrona-test"; AccessToken = access; RefreshToken = None }
    let revoked, _ = invokeWith ExchangeFixture.cookieConfiguration p (Events.read (Events.jsonWithCookies "POST" "/v2/revoke" v2Headers [ pair ] (Some body)))
    Assert.Equal(204, revoked.StatusCode)

    Assert.Equal(
        "__Secure-fides-chrona-test=; Path=/v2; Secure; HttpOnly; SameSite=Strict; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT",
        Assert.Single revoked.Cookies
    )
