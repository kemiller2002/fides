/// Operational security at the exchange host: every audit line and Aegis
/// fault carries the platform's correlation identifier, every response
/// returns it, the audit names the principal and never a secret, and no
/// log line anywhere holds a token (FID-OPS-004, FID-OPS-007, FID-EXC-005).
module Fides.Hosting.Aws.Tests.OperationalTests

open System
open System.Net.Http
open System.Text.RegularExpressions
open System.Threading.Tasks
open Amazon.Lambda.TestUtilities
open Xunit
open Fides
open Fides.Hosting
open Fides.Hosting.Aws
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios

/// The id `Events.json` gives every request, as API Gateway would.
let private platformId = "req-1"

type private Answer =
    { Response: Amazon.Lambda.APIGatewayEvents.APIGatewayHttpApiV2ProxyResponse
      /// Lambda's own log: the audit line.
      Log: string
      /// What Aegis wrote.
      Events: string list }

let private ports (handler: SimulatorHttpHandler) secretAvailable =
    let client = new HttpClient(handler)

    { Send = HttpPort.send client (TimeSpan.FromSeconds 5.)
      SendWithin = fun timeout -> HttpPort.send client (min timeout (TimeSpan.FromSeconds 5.))
      ReadSecret = fun (SecretReference reference) -> Task.FromResult(if secretAvailable then Ok(Secret.create (fixtureSecretFor reference)) else Error())
      Now = fun () -> handler.World.Now }

let private invoke (ports: Ports) (event) =
    let context = TestLambdaContext()
    let logger = TestLambdaLogger()
    context.Logger <- logger
    let aegis, events = Collecting.aegis ()
    let response = (Function.handle aegis ExchangeFixture.configuration ports event context).GetAwaiter().GetResult()
    { Response = response; Log = logger.Buffer.ToString(); Events = List.ofSeq events }

let private post path origin headers body =
    Events.event "POST" path ([ "content-type", "application/json"; "origin", origin ] @ headers) (Some body)

let private signIn (registration: Registration) headers (code: string) =
    post "/v1/token" registration.Origins.Head headers (tokenBody registration code verifier registration.RedirectUris.Head)

let private auditField (name: string) (log: string) =
    let m = Regex.Match(log, $"\"{name}\":\"([^\"]*)\"")
    if m.Success then Some m.Groups[1].Value else None

[<Fact>]
[<Trait("Verifies", "FID-OPS-004")>]
let ``the correlation id in the response header is the id in the audit line`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let answer = invoke (ports handler true) (signIn chrona [] context.Code)
    Assert.Equal(200, answer.Response.StatusCode)
    Assert.Equal(platformId, answer.Response.Headers[Host.CorrelationHeader])
    Assert.Equal(Some platformId, auditField "correlationId" answer.Log)
    // A browser application may read it (CORS exposes it).
    Assert.Equal(Host.CorrelationHeader, answer.Response.Headers["Access-Control-Expose-Headers"])

[<Fact>]
[<Trait("Verifies", "FID-OPS-004")>]
let ``an Aegis fault carries the same correlation id as the audit line and the response`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let answer = invoke (ports (new SimulatorHttpHandler(world)) false) (signIn chrona [] context.Code)
    Assert.Equal(500, answer.Response.StatusCode)
    let event = Assert.Single answer.Events
    Assert.Contains("FIDES.CONFIGURATION.UNAVAILABLE", event)
    Assert.Contains(platformId, event)
    Assert.Equal(platformId, answer.Response.Headers[Host.CorrelationHeader])
    Assert.Equal(Some platformId, auditField "correlationId" answer.Log)

[<Fact>]
[<Trait("Verifies", "FID-OPS-004")>]
let ``an unexpected failure is answered, audited and faulted under one correlation id`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let throwing = { ports (new SimulatorHttpHandler(world)) true with ReadSecret = fun _ -> failwith "store failed" }
    let answer = invoke throwing (signIn chrona [] context.Code)
    Assert.Equal(500, answer.Response.StatusCode)
    Assert.Equal(platformId, answer.Response.Headers[Host.CorrelationHeader])
    Assert.Equal(Some platformId, auditField "correlationId" answer.Log)
    Assert.Contains(platformId, Assert.Single answer.Events)

[<Fact>]
[<Trait("Verifies", "FID-OPS-004")>]
let ``a correlation id the caller supplies is never trusted`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let hostile = "attacker\"}\n{\"outcome\":\"signed_in\",\"principal\":\"github:1\""

    let forged =
        [ "x-fides-request-id", hostile; "x-request-id", hostile; "x-correlation-id", hostile; "x-amzn-trace-id", hostile ]

    let answer = invoke (ports (new SimulatorHttpHandler(world)) true) (signIn chrona forged context.Code)
    Assert.Equal(platformId, answer.Response.Headers[Host.CorrelationHeader])
    Assert.Equal(Some platformId, auditField "correlationId" answer.Log)
    Assert.DoesNotContain("attacker", answer.Log)
    Assert.DoesNotContain("attacker", String.concat "" answer.Events)
    Assert.Single(answer.Log.Trim().Split '\n') |> ignore

[<Fact>]
[<Trait("Verifies", "FID-OPS-004")>]
let ``only a safe platform id is used and a host without one generates its own`` () =
    Assert.Equal(Some "7c9e6679-7425-40de-944b-e07fc1f90ae7", Host.platformId "7c9e6679-7425-40de-944b-e07fc1f90ae7")
    Assert.Equal(Some "Ab1=", Host.platformId "Ab1=")

    for unsafe in [ ""; "a b"; "a\nb"; "a\"b"; "a{b}"; String('x', 129) ] do
        Assert.Equal(None, Host.platformId unsafe)

    Assert.Equal(None, Host.platformId null)
    let generated = Host.correlationId None
    Assert.Matches("^[0-9a-f]{32}$", generated)
    Assert.NotEqual<string>(generated, Host.correlationId None)

[<Fact>]
[<Trait("Verifies", "FID-OPS-004")>]
let ``the host-neutral handler returns a generated id when the platform gave none`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let aegis, _ = Collecting.aegis ()

    let response, line =
        (Host.handle
            aegis
            ExchangeFixture.configuration
            (ports (new SimulatorHttpHandler(world)) true)
            { Method = "POST"
              Path = Protocol.TokenPath
              Headers = [ "Content-Type", "application/json"; "Origin", chrona.Origins.Head ]
              Body = tokenBody chrona context.Code verifier chrona.RedirectUris.Head })
            .GetAwaiter()
            .GetResult()

    let id = response.Headers |> List.find (fun (k, _) -> k = Host.CorrelationHeader) |> snd
    Assert.Matches("^[0-9a-f]{32}$", id)
    Assert.Equal(Some id, auditField "correlationId" line)

[<Fact>]
[<Trait("Verifies", "FID-OPS-007")>]
let ``a sign-in audit names the provider-qualified principal, the application and the outcome`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let answer = invoke (ports (new SimulatorHttpHandler(world)) true) (signIn chrona [] context.Code)
    Assert.Equal(Some "github:583231", auditField "principal" answer.Log)
    Assert.Equal(Some "signed_in", auditField "outcome" answer.Log)
    Assert.Equal(Some "chrona-test", auditField "application" answer.Log)
    Assert.Equal(Some "token", auditField "operation" answer.Log)

[<Fact>]
[<Trait("Verifies", "FID-OPS-007")>]
let ``a refusal before identity is established names no principal`` () =
    let world, _ = signedInAtGitHub chrona octocat (initial epoch)
    let ports = ports (new SimulatorHttpHandler(world)) true
    let wrongCode = invoke ports (signIn chrona [] "not-a-code")
    Assert.Equal(Some "code_rejected", auditField "outcome" wrongCode.Log)
    Assert.Equal(None, auditField "principal" wrongCode.Log)
    Assert.DoesNotContain("principal", wrongCode.Log)

    let unknownApplication = invoke ports (signIn { chrona with Application = "nobody" } [] "not-a-code")
    Assert.DoesNotContain("principal", unknownApplication.Log)

    let foreignOrigin = invoke ports (post "/v1/token" "https://attacker.example" [] (tokenBody chrona "x" verifier chrona.RedirectUris.Head))
    Assert.Equal(Some "origin_not_allowed", auditField "outcome" foreignOrigin.Log)
    Assert.DoesNotContain("principal", foreignOrigin.Log)

[<Fact>]
[<Trait("Verifies", "FID-OPS-007")>]
let ``a repository-access denial after identification names the principal that was refused`` () =
    let world, context = signedInAtGitHub summa hubot (initial epoch)
    let answer = invoke (ports (new SimulatorHttpHandler(world)) true) (signIn summa [] context.Code)
    Assert.Equal(403, answer.Response.StatusCode)
    Assert.Equal(Some "repository_access_denied", auditField "outcome" answer.Log)
    Assert.Equal(Some "github:2", auditField "principal" answer.Log)

[<Fact>]
[<Trait("Verifies", "FID-OPS-007")>]
let ``refresh and revocation are audited with their outcome and without any token`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let ports = ports handler true
    let signedIn = invoke ports (signIn chrona [] context.Code)
    let text name = JsonRead.object (JsonRead.string name) signedIn.Response.Body |> Option.get
    let access, refresh = text "accessToken", text "refreshToken"

    let refreshed =
        invoke ports (post "/v1/refresh" chrona.Origins.Head [] ($"{{\"application\":\"chrona-test\",\"refreshToken\":\"{refresh}\"}}"))

    Assert.Equal(Some "refreshed", auditField "outcome" refreshed.Log)
    Assert.Equal(Some platformId, auditField "correlationId" refreshed.Log)

    let revoked =
        invoke ports (post "/v1/revoke" chrona.Origins.Head [] ($"{{\"application\":\"chrona-test\",\"accessToken\":\"{access}\",\"refreshToken\":\"{refresh}\"}}"))

    Assert.Equal(Some "revoked", auditField "outcome" revoked.Log)

    for answer in [ signedIn; refreshed; revoked ] do
        for secret in [ access; refresh; context.Code; fixtureClientSecret; verifier ] do
            Assert.DoesNotContain(secret, answer.Log)

/// Every request the exchange can answer, as a (name, event) list, against a
/// world that can answer them.
let private traffic () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)
    let handler = new SimulatorHttpHandler(world)
    let ports = ports handler true
    let signedIn = invoke ports (signIn chrona [] context.Code)
    let text name = JsonRead.object (JsonRead.string name) signedIn.Response.Body |> Option.get
    let access, refresh = text "accessToken", text "refreshToken"
    let body (fields: (string * string) list) = Fides.JsonWrite.render (Fides.JsonWrite.Object [ for k, v in fields -> k, Fides.JsonWrite.String v ])

    let others =
        [ post "/v1/refresh" chrona.Origins.Head [] (body [ "application", "chrona-test"; "refreshToken", refresh ])
          post "/v1/revoke" chrona.Origins.Head [] (body [ "application", "chrona-test"; "accessToken", access; "refreshToken", refresh ])
          signIn chrona [] context.Code // a replayed code
          post "/v1/token" chrona.Origins.Head [] ("{\"code\":\"" + access + "\"")
          Events.event "OPTIONS" "/v1/token" [ "origin", chrona.Origins.Head ] None ]
        |> List.map (invoke ports)

    let failing =
        [ invoke { ports with ReadSecret = fun _ -> Task.FromResult(Error()) } (signIn chrona [] context.Code)
          invoke { ports with ReadSecret = fun _ -> failwith $"store failed for {fixtureClientSecret} {access}" } (signIn chrona [] context.Code) ]

    signedIn :: (others @ failing), [ access; refresh; context.Code; fixtureClientSecret; verifier; "ghu_sim"; "ghr_sim"; "fgb2." ]

[<Fact>]
[<Trait("Verifies", "FID-OPS-007")>]
[<Trait("Verifies", "FID-EXC-005")>]
let ``no secret, token, code or verifier appears in any log line or Aegis event for any operation`` () =
    let answers, secrets = traffic ()
    Assert.True(answers.Length >= 8)

    for answer in answers do
        for secret in secrets do
            Assert.DoesNotContain(secret, answer.Log)
            Assert.DoesNotContain(secret, String.concat "\n" answer.Events)

        // Headers the host adds hold nothing secret either.
        for KeyValue(name, value) in answer.Response.Headers do
            if name = Host.CorrelationHeader then
                Assert.Matches("^[A-Za-z0-9._:=-]{1,128}$", value)

[<Fact>]
[<Trait("Verifies", "FID-OPS-007")>]
let ``the audit line holds only the allowed fields`` () =
    let answers, _ = traffic ()
    let allowed = set [ "operation"; "application"; "outcome"; "principal"; "correlationId"; "durationMs" ]

    for answer in answers do
        let fields = Regex.Matches(answer.Log, "\"([A-Za-z]+)\":") |> Seq.map _.Groups[1].Value |> Set.ofSeq
        Assert.Empty(Set.difference fields allowed)

/// The "Origin is not authentication" half of FID-OPS-006 (SEC-THR-114). The
/// requirement stays blocked on its per-source limit (WI-0058), so this test
/// does not claim it.
[<Fact>]
let ``a forged registered Origin authenticates nothing`` () =
    let world, _ = signedInAtGitHub chrona octocat (initial epoch)
    let ports = ports (new SimulatorHttpHandler(world)) true
    let origin = chrona.Origins.Head

    // The registered origin is all an attacker needs to forge; it opens no door.
    let refresh = invoke ports (post "/v1/refresh" origin [] """{"application":"chrona-test","refreshToken":"ghr_stolen_or_guessed"}""")
    Assert.Equal(401, refresh.Response.StatusCode)
    Assert.Equal(Some "refresh_rejected", auditField "outcome" refresh.Log)

    let revoke = invoke ports (post "/v1/revoke" origin [] """{"application":"chrona-test","accessToken":"ghu_stolen_or_guessed"}""")
    Assert.Equal(403, revoke.Response.StatusCode)
    Assert.Equal(Some "grant_not_bound", auditField "outcome" revoke.Log)

    let token = invoke ports (signIn chrona [] "a-code-the-attacker-does-not-hold")
    Assert.Equal(400, token.Response.StatusCode)
    Assert.DoesNotContain("accessToken", token.Response.Body)
