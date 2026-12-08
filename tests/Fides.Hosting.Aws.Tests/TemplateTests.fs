/// The CloudFormation template deploys one environment per stack with its own
/// GitHub App, hard-codes no account, region, domain or secret, and grants the
/// function only what it needs (FID-HOST-002, FID-HOST-003, DF-FIDES-2026-0005).
module Fides.Hosting.Aws.Tests.TemplateTests

open System
open System.IO
open System.Text.Json
open System.Text.RegularExpressions
open Xunit
open Fides

let rec private root (directory: DirectoryInfo | null) =
    match directory with
    | Null -> failwith "repository root not found"
    | NonNull d when File.Exists(Path.Combine(d.FullName, "Fides.slnx")) -> d.FullName
    | NonNull d -> root d.Parent

let private path = Path.Combine(root (DirectoryInfo AppContext.BaseDirectory), "infrastructure", "aws", "fides-exchange.template.json")
let private text = File.ReadAllText path
let private template = JsonDocument.Parse(text).RootElement
let private resources = template.GetProperty "Resources"

let private ofType (kind: string) =
    resources.EnumerateObject()
    |> Seq.filter (fun r -> string (r.Value.GetProperty("Type").GetString()) = kind)
    |> Seq.map _.Value
    |> List.ofSeq

let private single kind =
    match ofType kind with
    | [ one ] -> one.GetProperty "Properties"
    | many -> failwith $"expected one {kind}, found {many.Length}"

[<Fact>]
[<Trait("Verifies", "FID-HOST-003")>]
let ``one stack serves one named environment with its own GitHub App`` () =
    let parameters = template.GetProperty "Parameters"
    let environments = parameters.GetProperty("EnvironmentName").GetProperty("AllowedValues").EnumerateArray() |> Seq.map (fun e -> string (e.GetString())) |> List.ofSeq
    Assert.Equal<string list>([ "test"; "staging"; "production" ], environments)

    for name in [ "DomainName"; "CertificateArn"; "GitHubClientId"; "ClientSecretArn"; "BindingKeySecretArn"; "SealingKeySecretArn"; "ApplicationsJson"; "CodeBucket"; "CodeKey" ] do
        let parameter = parameters.GetProperty name
        Assert.False(parameter.TryGetProperty("Default") |> fst, $"{name} must be supplied per deployment, not defaulted")

[<Fact>]
[<Trait("Verifies", "FID-HOST-002")>]
let ``the template hard-codes no account, region, ARN or secret`` () =
    Assert.DoesNotMatch(@"\b\d{12}\b", text)
    Assert.DoesNotMatch(@"\b(us|eu|ap|sa|ca|me|af|il|mx)-[a-z]+-\d\b", text)
    Assert.DoesNotMatch(@"arn:aws:[a-z]", text)

    for marker in [ "ghu_"; "ghr_"; "ghs_"; "BEGIN"; "client_secret"; "PRIVATE KEY" ] do
        Assert.DoesNotContain(marker, text)

[<Fact>]
[<Trait("Verifies", "FID-HOST-002")>]
let ``the function may read exactly the client secret, the binding-key secret and the sealing-key secret and write its own logs, nothing else`` () =
    let role = single "AWS::IAM::Role"

    /// (sid, action, resource) for every policy statement, as plain text.
    let statements =
        [ for policy in role.GetProperty("Policies").EnumerateArray() do
              for statement in policy.GetProperty("PolicyDocument").GetProperty("Statement").EnumerateArray() ->
                  string (statement.GetProperty("Sid").GetString()),
                  statement.GetProperty("Action").GetRawText(),
                  statement.GetProperty("Resource").GetRawText() ]

    Assert.Equal(4, statements.Length)
    let _, action, resource = statements |> List.find (fun (sid, _, _) -> sid = "ReadClientSecretOnly")
    Assert.Equal("\"secretsmanager:GetSecretValue\"", action)
    Assert.Equal("""{"Ref":"ClientSecretArn"}""", Regex.Replace(resource, @"\s", ""))
    let _, bindingAction, bindingResource = statements |> List.find (fun (sid, _, _) -> sid = "ReadBindingKeySecretOnly")
    Assert.Equal("\"secretsmanager:GetSecretValue\"", bindingAction)
    Assert.Equal("""{"Ref":"BindingKeySecretArn"}""", Regex.Replace(bindingResource, @"\s", ""))
    let _, sealingAction, sealingResource = statements |> List.find (fun (sid, _, _) -> sid = "ReadSealingKeySecretOnly")
    Assert.Equal("\"secretsmanager:GetSecretValue\"", sealingAction)
    Assert.Equal("""{"Ref":"SealingKeySecretArn"}""", Regex.Replace(sealingResource, @"\s", ""))
    Assert.DoesNotContain("\"Resource\": \"*\"", text)
    Assert.DoesNotContain("\"Action\": \"*\"", text)

[<Fact>]
[<Trait("Verifies", "FID-HOST-002")>]
let ``the function is the provided.al2023 bootstrap on arm64, configured with a secret reference`` () =
    let fn = single "AWS::Lambda::Function"
    Assert.Equal("provided.al2023", fn.GetProperty("Runtime").GetString() |> string)
    Assert.Equal("bootstrap", fn.GetProperty("Handler").GetString() |> string)
    Assert.Equal("arm64", (fn.GetProperty "Architectures").[0].GetString() |> string)

    let configuration =
        fn.GetProperty("Environment").GetProperty("Variables").GetProperty("FIDES_CONFIGURATION").GetProperty("Fn::Sub").GetString() |> string

    Assert.Contains("\"clientSecret\":\"${ClientSecretArn}\"", configuration)
    Assert.Contains("\"bindingKey\":\"${BindingKeySecretArn}\"", configuration)
    Assert.Contains("\"sealingKey\":\"${SealingKeySecretArn}\"", configuration)
    Assert.Contains("\"exchangeOrigin\":\"https://${DomainName}\"", configuration)
    Assert.Contains("\"applications\":${ApplicationsJson}", configuration)

    let rendered =
        configuration
            .Replace("${GitHubClientId}", "Iv23fixture")
            .Replace("${ClientSecretArn}", "arn:aws:secretsmanager:us-east-1:000000000000:secret:x")
            .Replace("${BindingKeySecretArn}", "arn:aws:secretsmanager:us-east-1:000000000000:secret:y")
            .Replace("${SealingKeySecretArn}", "arn:aws:secretsmanager:us-east-1:000000000000:secret:z")
            .Replace("${DomainName}", "auth.chrona.example")
            .Replace("${ApplicationsJson}", """[{"id":"chrona-test","provider":"github","origins":["https://chrona.example"],"redirectUris":["https://chrona.example/auth/callback"]}]""")

    match Fides.Hosting.Host.configuration (Some rendered) with
    | Ok parsed ->
        Assert.Equal(Some "https://auth.chrona.example", parsed.Cookies |> Option.map _.ExchangeOrigin)
        Assert.True(Configuration.servesCookies parsed (parsed.Applications |> Map.toList |> List.head |> snd))
    | Error problems -> failwith ("the rendered configuration must parse: " + String.concat "; " problems)

[<Fact>]
[<Trait("Verifies", "FID-HOST-005")>]
let ``the HTTP API routes exactly the protocol's paths and leaves CORS to the function`` () =
    let api = single "AWS::ApiGatewayV2::Api"
    Assert.False(api.TryGetProperty("CorsConfiguration") |> fst, "CORS must be answered by the function's exact allow-list")
    Assert.True(api.GetProperty("DisableExecuteApiEndpoint").GetBoolean())

    let routes =
        ofType "AWS::ApiGatewayV2::Route"
        |> List.map (fun r -> string (r.GetProperty("Properties").GetProperty("RouteKey").GetString()))
        |> Set.ofList

    let v1 = [ Protocol.TokenPath; Protocol.RefreshPath; Protocol.RevokePath; Protocol.SwitchPath; Protocol.RevokeGrantPath ]

    let expected =
        Set.ofList [ for p in v1 @ Protocol.V2.Paths do
                         for m in [ "POST"; "OPTIONS" ] -> $"{m} {p}" ]

    Assert.Equal<Set<string>>(expected, routes)

[<Fact>]
[<Trait("Verifies", "FID-OPS-005")>]
let ``the API uses payload format 2.0, TLS 1.2, throttling and bounded log retention`` () =
    Assert.Equal("2.0", (single "AWS::ApiGatewayV2::Integration").GetProperty("PayloadFormatVersion").GetString() |> string)
    let domain = ((single "AWS::ApiGatewayV2::DomainName").GetProperty "DomainNameConfigurations").[0]
    Assert.Equal("TLS_1_2", domain.GetProperty("SecurityPolicy").GetString() |> string)
    Assert.Equal("REGIONAL", domain.GetProperty("EndpointType").GetString() |> string)
    let stage = single "AWS::ApiGatewayV2::Stage"
    Assert.True(stage.GetProperty("DefaultRouteSettings").TryGetProperty("ThrottlingRateLimit") |> fst)

    for group in ofType "AWS::Logs::LogGroup" do
        Assert.True(group.GetProperty("Properties").TryGetProperty("RetentionInDays") |> fst)

    Assert.DoesNotContain("sourceIp", text)

[<Fact>]
[<Trait("Verifies", "FID-HOST-003")>]
let ``the hosting guide documents every template parameter and the GitHub App's required settings`` () =
    let guide = File.ReadAllText(Path.Combine(root (DirectoryInfo AppContext.BaseDirectory), "docs", "hosting", "AWS.md"))

    for parameter in (template.GetProperty "Parameters").EnumerateObject() do
        Assert.Contains($"`{parameter.Name}`", guide)

    for setting in [ "Expire user authorization tokens"; "Contents: Read and write"; "Webhook"; "Callback URL"; "Client ID" ] do
        Assert.Contains(setting, guide)

/// The `name=value` parameter names one `--parameter-overrides` block passes.
let overriddenParameters (block: string) =
    Regex.Matches(block, @"\b([A-Z][A-Za-z]+)=") |> Seq.map _.Groups[1].Value |> Set.ofSeq

let private script () =
    File.ReadAllText(Path.Combine(root (DirectoryInfo AppContext.BaseDirectory), "scripts", "deploy-aws.sh"))

/// The `--parameter-overrides` block of the script's first-deployment step.
let private initOverrides (source: string) =
    let start = source.IndexOf "deploy_stack() {"
    let block = source.Substring(start, source.IndexOf("\n}", start) - start)
    overriddenParameters (block.Substring(block.IndexOf "--parameter-overrides"))

[<Fact>]
[<Trait("Verifies", "FID-HOST-003")>]
let ``the deployment script passes every template parameter that has no default, and only template parameters`` () =
    let parameters = (template.GetProperty "Parameters").EnumerateObject() |> List.ofSeq
    let declared = parameters |> List.map _.Name |> Set.ofList

    let required =
        parameters
        |> List.filter (fun p -> not (p.Value.TryGetProperty "Default" |> fst))
        |> List.map _.Name
        |> Set.ofList

    let passed = initOverrides (script ())
    Assert.Empty(Set.difference required passed)
    Assert.Empty(Set.difference passed declared)

[<Fact>]
let ``a script that forgets a required parameter is detected`` () =
    let passed = overriddenParameters "--parameter-overrides EnvironmentName=x DomainName=y"
    Assert.Equal<Set<string>>(set [ "EnvironmentName"; "DomainName" ], passed)
    Assert.DoesNotContain("CertificateArn", passed)

[<Fact>]
let ``the deployment script never takes the client secret as an argument or prints it`` () =
    let source = script ()
    Assert.Contains("--secret-string \"file://$file\"", source)
    Assert.DoesNotContain("--secret-string \"$secret\"", source)
    Assert.DoesNotContain("echo \"$secret\"", source)
    Assert.Contains("read -rsp", source)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-010")>]
let ``the GitHub App the script creates asks only for contents and metadata, with no webhook, installable only on the owner's account`` () =
    let source = script ()
    let start = source.IndexOf "manifest_json() {"
    let manifest = source.Substring(start, source.IndexOf("\n}", start) - start)
    Assert.Contains("\"default_permissions\":{\"contents\":\"write\",\"metadata\":\"read\"}", manifest)
    Assert.Contains("\"hook_attributes\":{\"url\":\"%s\",\"active\":false}", manifest)
    Assert.Contains("\"public\":false", manifest)
    Assert.Contains("\"default_events\":[]", manifest)

[<Fact>]
let ``the script refuses a manifest code from another run and never keeps the App's private key`` () =
    let source = script ()
    Assert.Contains("state mismatch", source)
    Assert.Contains("--jq '.client_id, .slug, .client_secret'", source)
    Assert.DoesNotContain(".pem", source)

[<Fact>]
[<Trait("Verifies", "FID-HOST-003")>]
let ``the deployment script uses nothing newer than bash 3.2, which macOS ships`` () =
    let source = script ()

    for construct in [ "mapfile"; "readarray"; "declare -A"; "local -n"; "coproc"; "wait -n"; "--ignore-missing"; "&>>" ] do
        Assert.DoesNotContain(construct, source)

    Assert.False(Regex.IsMatch(source, @"\$\{[A-Za-z_]+(,,|\^\^)\}"), "case-changing expansions need bash 4")

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the deployment script creates the sealing key once and never prints or replaces it`` () =
    let source = script ()
    let start = source.IndexOf "ensure_sealing_key() {"
    let body = source.Substring(start, source.IndexOf("\n}", start) - start)
    Assert.Contains("describe-secret", body)
    Assert.Contains("if [[ -z \"$SEALING_KEY_ARN\" ]]", body)
    Assert.Contains("--secret-string \"file://$file\"", body)
    Assert.Contains("umask 077", body)
    Assert.DoesNotContain("put-secret-value", body)
    Assert.DoesNotContain("echo", body)
    // The key is written to a private file from openssl and never shown: no `note` or `say` carries it.
    Assert.DoesNotMatch(@"(note|say|printf '%s\\n')[^\n]*openssl", body)
    Assert.Contains("ensure_sealing_key", source.Substring(source.IndexOf "deploy_stack() {"))

/// The exchange's time budget must end before Lambda kills the function
/// (FIDES-LAMBDA-TIMEOUT): the template declares the function's timeout to
/// the function itself, so the function can refuse at start-up a budget that
/// does not fit, and the default budget fits the template's timeout.
[<Fact>]
[<Trait("Verifies", "FID-REL-009")>]
let ``the function is told its own timeout and the default exchange budget fits inside it`` () =
    let fn = single "AWS::Lambda::Function"
    let timeout = fn.GetProperty("Timeout").GetInt32()

    let declared =
        fn.GetProperty("Environment").GetProperty("Variables").GetProperty(Fides.Hosting.Aws.Function.TimeoutVariable).GetString() |> string

    Assert.Equal(string timeout, declared)
    Assert.True(ExchangeBudget.fitsHost (TimeSpan.FromSeconds(float timeout)) ExchangeBudget.defaults |> Result.isOk)
