/// The operator's smoke test (scripts/smoke-test.sh, FID-OPS-013) run for
/// real against the exchange code behind a local HTTP listener: it passes the
/// real exchange, and it fails an exchange that is broken in each way the
/// requirement names. The live sign-in and a real deployment stay with the
/// operator.
module Fides.Hosting.Aws.Tests.SmokeTestScriptTests

open System
open System.Diagnostics
open System.IO
open System.Net
open System.Net.Sockets
open System.Text
open System.Threading
open System.Threading.Tasks
open Xunit
open Fides
open Fides.Hosting
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios

let rec private root (directory: DirectoryInfo | null) =
    match directory with
    | Null -> failwith "repository root not found"
    | NonNull d when File.Exists(Path.Combine(d.FullName, "Fides.slnx")) -> d.FullName
    | NonNull d -> root d.Parent

let private script = Path.Combine(root (DirectoryInfo AppContext.BaseDirectory), "scripts", "smoke-test.sh")

let private started (info: ProcessStartInfo) =
    match Process.Start info with
    | NonNull proc -> proc
    | Null -> failwith "the process did not start"

let private orEmpty (value: string | null) =
    match value with
    | NonNull text -> text
    | Null -> ""

type private Answer = int * (string * string) list * string

/// The real exchange: the host-neutral handler with the acceptance configuration.
let private realExchange (request: Service.HostRequest) : Answer =
    let aegis, _ = Collecting.aegis ()

    let ports =
        { Send = fun _ -> Task.FromResult(HttpOutcome.Failed TransportFailure.Unreachable)
          SendWithin = fun _ _ -> Task.FromResult(HttpOutcome.Failed TransportFailure.Unreachable)
          ReadSecret = fun (SecretReference reference) -> Task.FromResult(Ok(Secret.create (fixtureSecretFor reference)))
          Now = fun () -> epoch }

    let response, _ = (Host.handle aegis ExchangeFixture.configuration ports request).GetAwaiter().GetResult()
    response.Status, response.Headers, response.Body

let private withoutHeader (name: string) ((status, headers, body): Answer) : Answer =
    status, headers |> List.filter (fun (k, _) -> k <> name), body

/// Runs `body` with a listener that answers through `exchange`, giving it the URL.
let private serving (exchange: Service.HostRequest -> Answer) (body: string -> 'a) =
    let port =
        let probe = new TcpListener(IPAddress.Loopback, 0)
        probe.Start()
        let port = (probe.LocalEndpoint :?> IPEndPoint).Port
        probe.Stop()
        port

    let listener = new HttpListener()
    listener.Prefixes.Add $"http://127.0.0.1:{port}/"
    listener.Start()

    let loop =
        Task.Run(fun () ->
            try
                while listener.IsListening do
                    let context = listener.GetContext()
                    let request = context.Request

                    let headers = [ for name in request.Headers.AllKeys do if not (isNull name) then orEmpty name, orEmpty request.Headers[name] ]
                    use reader = new StreamReader(request.InputStream, Encoding.UTF8)

                    let status, responseHeaders, text =
                        exchange { Method = request.HttpMethod; Path = (match request.Url with NonNull url -> url.AbsolutePath | Null -> ""); Headers = headers; Body = reader.ReadToEnd() }

                    context.Response.StatusCode <- status

                    for name, value in responseHeaders do
                        context.Response.AppendHeader(name, value)

                    let bytes = Encoding.UTF8.GetBytes text
                    context.Response.ContentLength64 <- int64 bytes.Length
                    context.Response.OutputStream.Write(bytes, 0, bytes.Length)
                    context.Response.Close()
            with _ ->
                ())

    try
        body $"http://127.0.0.1:{port}"
    finally
        listener.Stop()
        listener.Close()
        loop.Wait(TimeSpan.FromSeconds 5.) |> ignore

/// Runs the script; returns its exit status and output.
let private smoke (url: string) (extra: string list) =
    let start = ProcessStartInfo("bash")
    start.ArgumentList.Add script

    for argument in [ "--url"; url; "--allow-loopback-http"; "--origin"; "https://chrona.example"; "--origin"; "https://summa.example" ] @ extra do
        start.ArgumentList.Add argument

    start.RedirectStandardOutput <- true
    start.RedirectStandardError <- true
    start.RedirectStandardInput <- true
    use proc = started start
    proc.StandardInput.Close()
    let output = proc.StandardOutput.ReadToEndAsync()
    let error = proc.StandardError.ReadToEndAsync()
    Assert.True(proc.WaitForExit 60000, "the smoke test did not finish")
    proc.ExitCode, output.Result + error.Result

[<Fact>]
[<Trait("Verifies", "FID-OPS-013")>]
let ``the smoke test passes the real exchange once a live sign-in is confirmed`` () =
    serving realExchange (fun url ->
        let status, output = smoke url [ "--signed-in" ]
        Assert.True((status = 0), output)
        Assert.Contains("PASS", output)
        Assert.Contains("preflight from registered origin https://chrona.example -> 204", output)
        Assert.Contains("preflight from unregistered origin", output)
        Assert.DoesNotContain("FAIL", output))

[<Fact>]
[<Trait("Verifies", "FID-OPS-013")>]
let ``without a confirmed live sign-in the result is incomplete, never a pass`` () =
    serving realExchange (fun url ->
        let status, output = smoke url []
        Assert.Equal(2, status)
        Assert.Contains("INCOMPLETE", output)
        Assert.DoesNotContain("PASS", output))

[<Fact>]
[<Trait("Verifies", "FID-OPS-013")>]
let ``an exchange that allows an unregistered origin fails the smoke test`` () =
    let permissive (request: Service.HostRequest) : Answer =
        match request.Method, Service.header "Origin" request with
        | "OPTIONS", Some origin -> 204, [ "Access-Control-Allow-Origin", origin; "X-Fides-Request-Id", "abc" ], ""
        | _ -> realExchange request

    serving permissive (fun url ->
        let status, output = smoke url [ "--signed-in"; "--unregistered-origin"; "https://attacker.example" ]
        Assert.Equal(1, status)
        Assert.Contains("FAIL  preflight from unregistered origin https://attacker.example", output)
        Assert.DoesNotContain("PASS", output))

[<Fact>]
[<Trait("Verifies", "FID-OPS-013")>]
let ``an exchange that refuses a registered origin, fails to start or hides its request id fails the smoke test`` () =
    let refusing (request: Service.HostRequest) : Answer =
        if request.Method = "OPTIONS" then 403, [ "X-Fides-Request-Id", "abc" ], "{\"error\":\"origin_not_allowed\"}" else realExchange request

    let broken (request: Service.HostRequest) : Answer =
        if request.Method = "POST" then 500, [ "X-Fides-Request-Id", "abc" ], "{\"error\":\"configuration_unavailable\"}" else realExchange request

    let anonymous (request: Service.HostRequest) : Answer = realExchange request |> withoutHeader Host.CorrelationHeader

    for exchange, expected in
        [ refusing, "FAIL  preflight from registered origin"
          broken, "FAIL  a malformed request -> 500"
          anonymous, "carries no usable X-Fides-Request-Id" ] do
        serving exchange (fun url ->
            let status, output = smoke url [ "--signed-in" ]
            Assert.Equal(1, status)
            Assert.Contains(expected, output))

[<Fact>]
[<Trait("Verifies", "FID-OPS-013")>]
let ``the smoke test refuses plain http and a missing registered origin`` () =
    let start (arguments: string list) =
        let info = ProcessStartInfo("bash")
        info.ArgumentList.Add script
        for a in arguments do info.ArgumentList.Add a
        info.RedirectStandardError <- true
        info.RedirectStandardOutput <- true
        use proc = started info
        proc.WaitForExit()
        proc.ExitCode

    Assert.Equal(64, start [ "--url"; "http://127.0.0.1:9"; "--origin"; "https://a.example" ])
    Assert.Equal(64, start [ "--url"; "https://auth.example.com" ])
    Assert.Equal(64, start [ "--origin"; "https://a.example" ])
