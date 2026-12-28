/// The central authority on AWS: the DynamoDB store, the function's start-up
/// choice, the query string's translation, a whole sign-in through the
/// Lambda function, and the deployment template.
module Fides.Hosting.Aws.Tests.CentralAwsTests

open System
open System.Collections.Generic
open System.IO
open System.Net.Http
open System.Security.Cryptography
open System.Text.Json
open System.Threading.Tasks
open Amazon.DynamoDBv2.Model
open Amazon.Lambda.TestUtilities
open Xunit
open Fides
open Fides.Hosting
open Fides.Hosting.Aws
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator

/// DynamoDB as far as the store uses it: conditional put, and delete that
/// returns what it removed.
type FakeTable() =
    let items = Dictionary<string, Dictionary<string, AttributeValue>>()
    member val Down = false with get, set
    member _.Items = items

    member this.Calls: DynamoStore.Calls =
        let guard () = if this.Down then raise (Amazon.DynamoDBv2.AmazonDynamoDBException "down")

        { Get =
            fun request ->
                guard ()
                Assert.True(request.ConsistentRead.GetValueOrDefault false)
                let found = match items.TryGetValue request.Key["pk"].S with | true, item -> item | _ -> Unchecked.defaultof<Dictionary<string, AttributeValue>>
                Task.FromResult(GetItemResponse(Item = found))
          Put =
            fun request ->
                guard ()
                let pk = request.Item["pk"].S

                let current =
                    match items.TryGetValue pk with
                    | true, existing when not (isNull request.ConditionExpression) -> Int64.Parse existing["expires"].N > Int64.Parse request.ExpressionAttributeValues[":now"].N
                    | _ -> false

                match request.ConditionExpression with
                | null -> ()
                | "attribute_not_exists(pk) OR expires <= :now" -> if current then raise (ConditionalCheckFailedException "exists")
                | "v = :expected AND expires > :now" ->
                    if not current || items[pk].["v"].S <> request.ExpressionAttributeValues[":expected"].S then
                        // DynamoDB returns the item that failed the condition only when asked, and only if there is one.
                        let held = if isNull (box request.ReturnValuesOnConditionCheckFailure) then false else items.ContainsKey pk
                        raise (ConditionalCheckFailedException("not as read", Item = (if held then items[pk] else Unchecked.defaultof<Dictionary<string, AttributeValue>>)))
                | other -> failwithf "a condition the fake table does not know: %s" other

                items[pk] <- request.Item
                Task.FromResult(PutItemResponse())
          Delete =
            fun request ->
                guard ()
                let pk = request.Key["pk"].S
                let old = match items.TryGetValue pk with | true, item -> item | _ -> Unchecked.defaultof<Dictionary<string, AttributeValue>>
                items.Remove pk |> ignore
                Task.FromResult(DeleteItemResponse(Attributes = (if isNull (box request.ReturnValues) then Unchecked.defaultof<Dictionary<string, AttributeValue>> else old))) }

let private at = DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero)
let private run (work: Task<'a>) = work.GetAwaiter().GetResult()

[<Fact>]
[<Trait("Verifies", "FID-CEN-015")>]
let ``the DynamoDB store creates once, takes once, honours expiry and fails closed`` () =
    let table = FakeTable()
    let mutable now = at
    let store = DynamoStore.store table.Calls (fun () -> now) "t"
    Assert.Equal(Missing, run (store (StoreGet "a")))
    Assert.Equal(Stored, run (store (StoreCreate("a", "1", at.AddMinutes 1.))))
    Assert.Equal(Conflict, run (store (StoreCreate("a", "2", at.AddMinutes 1.))))
    Assert.Equal(Found "1", run (store (StoreGet "a")))
    Assert.Equal(Stored, run (store (StorePut("a", "3", at.AddMinutes 1.))))
    // Taken exactly once.
    Assert.Equal(Found "3", run (store (StoreTake "a")))
    Assert.Equal(Missing, run (store (StoreTake "a")))
    // DynamoDB deletes late: an item past its instant is not found, and can be created over.
    Assert.Equal(Stored, run (store (StoreCreate("b", "1", at.AddMinutes 1.))))
    now <- at.AddMinutes 2.
    Assert.True(table.Items.ContainsKey "b")
    Assert.Equal(Missing, run (store (StoreGet "b")))
    Assert.Equal(Missing, run (store (StoreTake "b")))
    Assert.Equal(Stored, run (store (StoreCreate("c", "1", at.AddMinutes 1.))))
    Assert.Equal(Stored, run (store (StoreCreate("c", "2", at.AddMinutes 9.))))
    Assert.Equal(Stored, run (store (StoreDelete "c")))
    // Replaced only while it is as it was read: a deleted or run-out record
    // is not brought back, and a changed one is not overwritten.
    Assert.Equal(Missing, run (store (StoreReplace("c", "2", "3", at.AddMinutes 9.))))
    Assert.False(table.Items.ContainsKey "c")
    Assert.Equal(Missing, run (store (StoreReplace("b", "1", "2", at.AddMinutes 9.))))
    Assert.Equal(Missing, run (store (StoreGet "b")))
    Assert.Equal(Stored, run (store (StoreCreate("d", "1", at.AddMinutes 9.))))
    Assert.Equal(Stored, run (store (StoreReplace("d", "1", "2", at.AddMinutes 9.))))
    Assert.Equal(Conflict, run (store (StoreReplace("d", "1", "3", at.AddMinutes 9.))))
    Assert.Equal(Found "2", run (store (StoreGet "d")))
    table.Down <- true

    for op in [ StoreGet "a"; StorePut("a", "1", at); StoreCreate("a", "1", at); StoreReplace("a", "0", "1", at); StoreTake "a"; StoreDelete "a" ] do
        Assert.Equal(StoreFailed, run (store op))

let private issuer = "https://auth.example.test"
let private signingPem = RSA.Create(2048).ExportRSAPrivateKeyPem()

let private document =
    $"""{{"issuer":"{issuer}","upstream":{{"clientId":"{fixtureClientId}","clientSecret":"ref:client"}},"signingKeys":["ref:signing"],"sealingKey":"{fixtureSealingKeyReference}","clients":[{{"clientId":"chrona","redirectUris":["https://chrona.example/"],"resources":[{{"repository":"acme/chrona-data","actions":["read","write"]}}]}}]}}"""

[<Fact>]
[<Trait("Verifies", "FID-CEN-016")>]
let ``the function is the authority only when it is given a document and a table`` () =
    let from (pairs: (string * string) list) = Function.startup (fun name -> pairs |> List.tryFind (fst >> (=) name) |> Option.map snd)

    match from [ Function.AuthorityVariable, document; Function.AuthorityTableVariable, "fides-authority-test" ] with
    | Ok(Function.Central(None, authority, "fides-authority-test")) -> Assert.Equal(issuer, authority.Issuer)
    | other -> failwithf "%A" other

    Assert.True(Result.isError (from [ Function.AuthorityVariable, document ]))
    Assert.True(Result.isError (from [ Function.AuthorityVariable, "{}"; Function.AuthorityTableVariable, "t" ]))
    Assert.True(Result.isError (from [ Function.AuthorityVariable, document; Function.AuthorityTableVariable, "t"; Function.ConfigurationVariable, "not json" ]))
    // Without an authority document it is the exchange, as before.
    Assert.True(Result.isError (from []))

let private event (httpMethod: string) (path: string) (query: string) (headers: (string * string) list) (cookies: string list) (body: string option) =
    (Events.jsonWithCookies httpMethod path headers cookies body).Replace("\"rawQueryString\":\"\"", $"\"rawQueryString\":\"{query}\"") |> Events.read

[<Fact>]
[<Trait("Verifies", "FID-CEN-016")>]
let ``the query string reaches the authority and no other path`` () =
    Assert.Equal("/oauth2/authorize?a=1&b=%20x", (Translation.toHostRequest (event "GET" "/oauth2/authorize" "a=1&b=%20x" [] [] None)).Path)
    Assert.Equal("/arca/repos/o/r/commits?sha=main", (Translation.toHostRequest (event "GET" "/arca/repos/o/r/commits" "sha=main" [] [] None)).Path)
    Assert.Equal("/v1/token", (Translation.toHostRequest (event "POST" "/v1/token" "a=1" [] [] None)).Path)

[<Fact>]
[<Trait("Verifies", "FID-CEN-016")>]
[<Trait("Verifies", "FID-CEN-023")>]
let ``a sign-in, a repository call and a confirmed sign-out run through the Lambda function, DynamoDB and GitHub over HTTP`` () =
    let world = initial at |> grantRead "acme/chrona-data" octocat
    let handler = new SimulatorHttpHandler(world)
    let client = new HttpClient(handler)
    let table = FakeTable()
    let now () = handler.World.Now

    // True while GitHub answers every call with its rate limit.
    let limited = ref false

    let github budget request =
        if limited.Value then
            Task.FromResult(HttpOutcome.Responded { Status = 403; Body = """{"message":"API rate limit exceeded"}""" })
        else
            HttpPort.send client budget request

    let ports =
        { Send = fun request -> github (TimeSpan.FromSeconds 5.) request
          SendWithin = fun budget request -> github budget request
          ReadSecret = fun (SecretReference reference) -> Task.FromResult(Ok(Secret.create (if reference = "ref:signing" then signingPem else fixtureSecretFor reference)))
          Now = now }

    let authority: Host.CentralAuthority =
        { Configuration = (Fides.Authority.Registry.parse document |> Result.toOption).Value
          Store = DynamoStore.store table.Calls now "t" }

    let logger = TestLambdaLogger()

    let invoke event =
        let context = TestLambdaContext()
        context.Logger <- logger
        let aegis, _ = Collecting.aegis ()
        run (Function.handleCentral aegis None authority ports event context)

    let verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"
    let query = $"response_type=code&client_id=chrona&redirect_uri=https%%3A%%2F%%2Fchrona.example%%2F&scope=openid&state=s1&nonce=n1&code_challenge={challengeOf verifier}&code_challenge_method=S256"
    let started = invoke (event "GET" "/oauth2/authorize" query [] [] None)
    Assert.Equal(302, started.StatusCode)
    let upstream = (Fides.Authority.Web.pairs (started.Headers["Location"].Split('?', 2).[1])).Value
    Assert.Equal(issuer + "/oauth2/callback", upstream["redirect_uri"])
    let flow = (started.Cookies |> Seq.exactlyOne).Split(';').[0]

    // The person approves at GitHub, which sends the browser to the one callback.
    let approved, code = authorize octocat upstream["redirect_uri"] upstream["code_challenge"] handler.World
    handler.World <- approved
    let upstreamState = upstream["state"]
    let landed = invoke (event "GET" "/oauth2/callback" $"code={code}&state={upstreamState}" [] [ flow ] None)
    Assert.Equal(302, landed.StatusCode)
    Assert.Contains(landed.Cookies, fun cookie -> cookie.StartsWith "__Host-fides-session=" && cookie.Contains "HttpOnly")
    let back = (Fides.Authority.Web.pairs (landed.Headers["Location"].Split('?', 2).[1])).Value

    let issued = back["code"]
    let form = $"grant_type=authorization_code&client_id=chrona&redirect_uri=https%%3A%%2F%%2Fchrona.example%%2F&code={issued}&code_verifier={verifier}"
    let headers = [ "content-type", "application/x-www-form-urlencoded"; "origin", "https://chrona.example" ]
    let tokens = invoke (event "POST" "/oauth2/token" "" headers [] (Some form))
    Assert.Equal(200, tokens.StatusCode)
    Assert.Equal("https://chrona.example", tokens.Headers["Access-Control-Allow-Origin"])
    let access = (JsonRead.object (JsonRead.string "access_token") tokens.Body).Value

    let call = invoke (event "GET" "/arca/repos/acme/chrona-data" "" [ "authorization", "Bearer " + access; "origin", "https://chrona.example" ] [] None)
    Assert.Equal(200, call.StatusCode)
    Assert.Contains("\"full_name\":\"acme/chrona-data\"", call.Body)

    // GitHub's rate limit, as a browser application may read it: Lambda takes
    // one value per header, so the exposed names must all be in that one.
    limited.Value <- true
    let answer = invoke (event "GET" "/arca/repos/acme/chrona-data" "" [ "authorization", "Bearer " + access; "origin", "https://chrona.example" ] [] None)
    limited.Value <- false
    Assert.Equal(403, answer.StatusCode)
    Assert.Equal("60", answer.Headers["Retry-After"])
    let exposed = answer.Headers["Access-Control-Expose-Headers"].Split(',') |> Array.map _.Trim() |> Array.sort
    Assert.Equal<string array>([| "Retry-After"; Host.CorrelationHeader; "x-ratelimit-remaining" |] |> Array.sort, exposed)

    let denied = invoke (event "GET" "/arca/repos/acme/other" "" [ "authorization", "Bearer " + access ] [] None)
    Assert.Equal(403, denied.StatusCode)
    Assert.Equal(404, (invoke (event "POST" "/v1/token" "" [] [] (Some "{}"))).StatusCode)

    // Another person signs in to this browser while the first application's
    // session lives on. Its sign-out asks them, and their answer, a form post
    // with the cookie apart and the body in base 64, reaches the authority.
    let started = invoke (event "GET" "/oauth2/authorize" query [] [] None)
    let upstream = (Fides.Authority.Web.pairs (started.Headers["Location"].Split('?', 2).[1])).Value
    let approved, code = authorize hubot upstream["redirect_uri"] upstream["code_challenge"] handler.World
    handler.World <- approved
    let upstreamState = upstream["state"]
    let landed = invoke (event "GET" "/oauth2/callback" $"code={code}&state={upstreamState}" [] [ (started.Cookies |> Seq.exactlyOne).Split(';').[0] ] None)
    let hubots = (landed.Cookies |> Seq.find _.StartsWith("__Host-fides-session=")).Split(';').[0]
    let hint = (JsonRead.object (JsonRead.string "id_token") tokens.Body).Value
    let asked = invoke (event "GET" "/oauth2/logout" $"id_token_hint={hint}" [] [ hubots ] None)
    Assert.Equal(200, asked.StatusCode)
    Assert.Contains("hubot", asked.Body)
    Assert.True(isNull asked.Cookies)
    let ticket = Text.RegularExpressions.Regex.Match(asked.Body, "name=\"ticket\" value=\"([^\"]+)\"").Groups[1].Value
    let own = [ "content-type", "application/x-www-form-urlencoded"; "origin", "null"; "sec-fetch-site", "same-origin" ]
    let posted = event "POST" "/oauth2/logout/confirm" "" own [ hubots ] (Some $"ticket={ticket}&answer=yes")
    posted.Body <- Convert.ToBase64String(Text.Encoding.UTF8.GetBytes posted.Body)
    posted.IsBase64Encoded <- true
    let done' = invoke posted
    Assert.Equal(200, done'.StatusCode)
    Assert.Contains("You are signed out", done'.Body)
    Assert.StartsWith("__Host-fides-session=;", Assert.Single done'.Cookies)
    Assert.DoesNotContain(table.Items.Keys, fun key -> key.StartsWith "session:")

    // Nothing answered, logged or stored in the clear is a GitHub token or a secret.
    let stored = String.Join("\n", table.Items.Values |> Seq.map (fun item -> item["pk"].S + " " + item["v"].S))
    let log = logger.Buffer.ToString()

    for text in [ tokens.Body; call.Body; log; stored ] do
        Assert.DoesNotContain("ghu_", text)
        Assert.DoesNotContain("ghr_", text)
        Assert.DoesNotContain(fixtureClientSecret, text)

    Assert.Contains("\"operation\":\"gateway\"", log)
    Assert.Contains("\"principal\":\"github:583231\"", log)
    Assert.Contains("\"outcome\":\"repository_not_permitted\"", log)

let rec private root (directory: DirectoryInfo | null) =
    match directory with
    | Null -> failwith "repository root not found"
    | NonNull d when File.Exists(Path.Combine(d.FullName, "Fides.slnx")) -> d.FullName
    | NonNull d -> root d.Parent

let private templateText = File.ReadAllText(Path.Combine(root (DirectoryInfo AppContext.BaseDirectory), "infrastructure", "aws", "fides-authority.template.json"))
let private resources = JsonDocument.Parse(templateText).RootElement.GetProperty "Resources"

[<Fact>]
[<Trait("Verifies", "FID-CEN-018")>]
let ``the authority template grants the function its table and its own secrets, and nothing else`` () =
    let statements = resources.GetProperty("FunctionRole").GetProperty("Properties").GetProperty("Policies").[0].GetProperty("PolicyDocument").GetProperty("Statement").EnumerateArray() |> List.ofSeq
    let actions = statements |> List.collect (fun s -> match s.GetProperty "Action" with | a when a.ValueKind = JsonValueKind.Array -> a.EnumerateArray() |> Seq.map (fun x -> string (x.GetString())) |> List.ofSeq | a -> [ string (a.GetString()) ]) |> List.sort
    Assert.Equal<string list>([ "dynamodb:DeleteItem"; "dynamodb:GetItem"; "dynamodb:PutItem"; "logs:CreateLogStream"; "logs:PutLogEvents"; "secretsmanager:GetSecretValue"; "secretsmanager:GetSecretValue"; "secretsmanager:GetSecretValue" ], actions)
    Assert.DoesNotContain("\"Resource\": \"*\"", templateText)
    Assert.DoesNotContain("dynamodb:Scan", templateText)

    let table = resources.GetProperty("SessionTable").GetProperty "Properties"
    Assert.Equal("expires", table.GetProperty("TimeToLiveSpecification").GetProperty("AttributeName").GetString())
    Assert.True(table.GetProperty("TimeToLiveSpecification").GetProperty("Enabled").GetBoolean())
    Assert.True(table.GetProperty("SSESpecification").GetProperty("SSEEnabled").GetBoolean())
    Assert.Equal("PAY_PER_REQUEST", table.GetProperty("BillingMode").GetString())

[<Fact>]
[<Trait("Verifies", "FID-CEN-018")>]
let ``the authority template routes only the authority's paths and embeds no secret`` () =
    let routes =
        resources.EnumerateObject()
        |> Seq.filter (fun r -> r.Value.GetProperty("Type").GetString() = "AWS::ApiGatewayV2::Route")
        |> Seq.map (fun r -> string (r.Value.GetProperty("Properties").GetProperty("RouteKey").GetString()))
        |> Seq.sort
        |> List.ofSeq

    Assert.Equal<string list>([ "ANY /arca/{proxy+}"; "GET /.well-known/openid-configuration"; "GET /oauth2/{proxy+}"; "OPTIONS /oauth2/{proxy+}"; "POST /oauth2/{proxy+}" ], routes)
    Assert.True(resources.GetProperty("HttpApi").GetProperty("Properties").GetProperty("DisableExecuteApiEndpoint").GetBoolean())
    let variables = resources.GetProperty("Function").GetProperty("Properties").GetProperty("Environment").GetProperty "Variables"
    Assert.True(variables.TryGetProperty("FIDES_AUTHORITY_CONFIGURATION") |> fst)
    Assert.True(variables.TryGetProperty("FIDES_AUTHORITY_TABLE") |> fst)
    Assert.False(variables.TryGetProperty("FIDES_CONFIGURATION") |> fst)
    Assert.DoesNotContain("PRIVATE KEY", templateText)
    Assert.DoesNotContain("NoEcho", templateText)
    // Every route is throttled by the stage's default.
    Assert.True(resources.GetProperty("Stage").GetProperty("Properties").GetProperty("DefaultRouteSettings").TryGetProperty("ThrottlingRateLimit") |> fst)
