/// Serves the authority and the GitHub simulator to a real Chromium, which
/// `tests/browser/central-sso-check.mjs` drives through Playwright request
/// routing so the browser sees the real HTTPS origins (`fides.test`,
/// `chrona.test`, `probe.example`). The browser, not the harness, then decides
/// cookies and navigations and sends the real `Origin` header. Runs only when `FIDES_CENTRAL_BROWSER=1`
/// (`scripts/verify-central-browser.sh`); it claims no requirement, because a
/// skipped test verifies nothing (FID-CEN-020 stays open under WI-0078).
module Fides.Tests.Central.CentralBrowserTests

open System
open System.Diagnostics
open System.IO
open System.Net
open System.Text
open System.Text.Json
open System.Threading
open Xunit
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Tests.Central.CentralHarness

type private Answer = { Status: int; Headers: (string * string) list; Body: string }

/// One browser request, answered by the authority or by GitHub's consent page
/// (the simulated person, whom the script names, approves at once).
let private dispatch (world: World) (httpMethod: string) (address: Uri) (headers: (string * string) list) (body: string) : World * Answer =
    match address.Host with
    | "fides.test" ->
        let world, _, response = call world noCookies httpMethod address.PathAndQuery headers body
        world, { Status = response.Status; Headers = response.Headers; Body = response.Body }
    | "github.com" when address.AbsolutePath = "/login/oauth/authorize" ->
        let world, callback = approveAtGitHub (if address.Query.EndsWith "person=hubot" then hubot else octocat) world (string address)
        world, { Status = 302; Headers = [ "Location", issuer + callback ]; Body = "" }
    | _ -> world, { Status = 404; Headers = []; Body = "" }

let private read (element: JsonElement) (name: string) =
    match element.TryGetProperty name with
    | true, value when value.ValueKind = JsonValueKind.String -> value.GetString() |> Option.ofObj |> Option.defaultValue ""
    | _ -> ""

/// Listens on a free port below the range the system hands out to outgoing
/// connections (32768 and up on Linux); a taken port means another try.
let rec private listen (tries: int) : int * HttpListener =
    let port = 20000 + Random.Shared.Next 12768
    let listener = new HttpListener()
    listener.Prefixes.Add $"http://127.0.0.1:{port}/"

    try
        listener.Start()
        port, listener
    with :? HttpListenerException when tries > 1 ->
        listener.Close()
        listen (tries - 1)

let private serve (listener: HttpListener) (world: World ref) =
    let rec loop () =
        let context = try Some(listener.GetContext()) with _ -> None

        match context with
        | None -> ()
        | Some context ->
            use reader = new StreamReader(context.Request.InputStream, Encoding.UTF8)
            use parsed = JsonDocument.Parse(reader.ReadToEnd())
            let root = parsed.RootElement
            let headers = [ for pair in root.GetProperty("headers").EnumerateObject() -> pair.Name, (pair.Value.GetString() |> Option.ofObj |> Option.defaultValue "") ]

            let answer =
                lock world (fun () ->
                    let next, answer = dispatch world.Value (read root "method") (Uri(read root "url")) headers (read root "body")
                    world.Value <- next
                    answer)

            let reply =
                JsonSerializer.Serialize(
                    {| status = answer.Status
                       headers = answer.Headers |> List.map (fun (name, value) -> [| name; value |]) |> List.toArray
                       body = answer.Body |}
                )
                |> Encoding.UTF8.GetBytes

            context.Response.ContentType <- "application/json"
            context.Response.OutputStream.Write(reply, 0, reply.Length)
            context.Response.Close()
            loop ()

    loop ()

[<Fact>]
let ``a real browser signs in to two applications on different sites, is confined, and signs out of both`` () =
    if Environment.GetEnvironmentVariable "FIDES_CENTRAL_BROWSER" = "1" then
        let port, started = listen 10
        use listener = started
        let world = ref start
        let server = Thread((fun () -> serve listener world), IsBackground = true)
        server.Start()
        let script = Path.Combine(Fides.Tests.RepositoryFiles.root (), "tests", "browser", "central-sso-check.mjs")
        let info = ProcessStartInfo("node", $"\"{script}\" {port}", RedirectStandardOutput = true, RedirectStandardError = true)
        use node = nonNull (Process.Start info)
        let errors = node.StandardError.ReadToEndAsync()
        let output = node.StandardOutput.ReadToEnd()
        node.WaitForExit()
        listener.Stop()
        Assert.True(output.Contains "FIDES-CENTRAL-BROWSER-OK" && node.ExitCode = 0, output + "\n" + errors.Result)
