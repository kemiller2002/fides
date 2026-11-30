/// The template's operational controls: the access-log format is pinned to a
/// fixed field set (FID-OPS-002), and configuration faults and provider
/// contract violations raise an operator alarm (FID-OPS-003).
module Fides.Hosting.Aws.Tests.OperationsTemplateTests

open System
open System.IO
open System.Text.Json
open System.Collections.Generic
open System.Text.RegularExpressions
open Xunit
open Aegis
open Fides.Hosting

let rec private root (directory: DirectoryInfo | null) =
    match directory with
    | Null -> failwith "repository root not found"
    | NonNull d when File.Exists(Path.Combine(d.FullName, "Fides.slnx")) -> d.FullName
    | NonNull d -> root d.Parent

let private templateText =
    File.ReadAllText(Path.Combine(root (DirectoryInfo AppContext.BaseDirectory), "infrastructure", "aws", "fides-exchange.template.json"))

/// The only fields the access log may hold, each with the one variable it
/// may use. None is a header, a body, a query string, a caller address or an
/// authorizer claim: the platform log must not record what Fides's own audit
/// is careful not to.
let allowedAccessLogFields =
    Map.ofList
        [ "requestId", "$context.requestId"
          "routeKey", "$context.routeKey"
          "status", "$context.status"
          "latency", "$context.responseLatency"
          "integrationStatus", "$context.integrationStatus" ]

/// What is wrong with an access-log format, as plain findings; empty when it
/// holds exactly the allowed fields.
let accessLogFindings (format: string) =
    let parsed =
        try
            use document = JsonDocument.Parse format
            Some [ for property in document.RootElement.EnumerateObject() -> property.Name, string (property.Value.GetString()) ]
        with :? JsonException ->
            None

    match parsed with
    | None -> [ "the format is not a JSON object" ]
    | Some fields ->
        [ for name, value in fields do
              match allowedAccessLogFields.TryFind name with
              | None -> $"field {name} is not allowed"
              | Some variable when variable <> value -> $"field {name} holds {value}, not {variable}"
              | Some _ -> ()
          for name in allowedAccessLogFields.Keys do
              if not (fields |> List.exists (fun (n, _) -> n = name)) then $"field {name} is missing"
          for variable in Regex.Matches(format, @"\$[A-Za-z_.\[\]]+") |> Seq.map _.Value do
              if not (allowedAccessLogFields.Values |> Seq.contains variable) then $"variable {variable} is not allowed" ]
        |> List.distinct

let private template = JsonDocument.Parse(templateText).RootElement

/// The template's resources by logical name.
let private resourcesOf (template: JsonElement) =
    [ for property in template.GetProperty("Resources").EnumerateObject() -> property.Name, property.Value ] |> Map.ofList

let private at (path: string list) (element: JsonElement) =
    path |> List.fold (fun (e: JsonElement) name -> e.GetProperty name) element

let private text (path: string list) (element: JsonElement) = string ((at path element).ToString())

let private accessLogFormat = text [ "Resources"; "Stage"; "Properties"; "AccessLogSettings"; "Format" ] template

[<Fact>]
[<Trait("Verifies", "FID-OPS-002")>]
let ``the access log format holds exactly the allowed fields`` () =
    Assert.Empty(accessLogFindings accessLogFormat)

[<Fact>]
[<Trait("Verifies", "FID-OPS-002")>]
let ``an access log that adds a header, a query string, an authorizer claim or an address fails the pin`` () =
    let formatWith (extra: string) =
        """{"requestId":"$context.requestId","routeKey":"$context.routeKey","status":"$context.status","latency":"$context.responseLatency","integrationStatus":"$context.integrationStatus",""" + extra + "}"

    for extra in
        [ "\"claims\":\"$context.authorizer.claims.sub\""
          "\"authorizer\":\"$context.authorizer\""
          "\"authorization\":\"$request.header.Authorization\""
          "\"query\":\"$context.requestParameters\""
          "\"qs\":\"$request.querystring\""
          "\"source\":\"$context.identity.sourceIp\""
          "\"path\":\"$context.path\""
          "\"body\":\"$request.body\"" ] do
        Assert.NotEmpty(accessLogFindings (formatWith extra))

    // Swapping what a permitted field holds is caught too, and so is a format
    // that drops a field or is not a JSON object.
    Assert.NotEmpty(accessLogFindings """{"requestId":"$context.requestId","routeKey":"$request.header.Origin","status":"$context.status","latency":"$context.responseLatency","integrationStatus":"$context.integrationStatus"}""")
    Assert.NotEmpty(accessLogFindings """{"requestId":"$context.requestId"}""")
    Assert.NotEmpty(accessLogFindings "not json")

[<Fact>]
[<Trait("Verifies", "FID-OPS-002")>]
let ``no resource in the template logs a request header, body or query string`` () =
    for marker in [ "$request.header"; "$request.body"; "$request.querystring"; "$context.requestParameters"; "$context.authorizer"; "$context.identity" ] do
        Assert.DoesNotContain(marker, templateText)

    Assert.DoesNotContain("DataTraceEnabled", templateText)
    Assert.DoesNotContain("\"LoggingLevel\"", templateText)

let private codeOf (FaultCode code) = code

/// The fault codes an operator must be alarmed on.
let private alarmedCodes = [ codeOf Diagnostics.configurationUnavailable; codeOf Diagnostics.providerContractViolation ]

/// The alarmed fault codes the resources fail to alarm: each needs a metric
/// filter on the function's log group matching the code, and an alarm on that
/// filter's metric that notifies a topic.
let alarmFindings (resources: Map<string, JsonElement>) =
    let ofType kind = [ for KeyValue(_, resource) in resources do if text [ "Type" ] resource = kind then resource ]
    let properties (resource: JsonElement) = resource.GetProperty "Properties"
    let compact (element: JsonElement) = Regex.Replace(element.GetRawText(), @"\s", "")

    [ for code in alarmedCodes do
          match ofType "AWS::Logs::MetricFilter" |> List.filter (fun f -> text [ "FilterPattern" ] (properties f) = $"\"{code}\"") with
          | [] -> $"no metric filter for {code}"
          | filter :: _ ->
              if text [ "LogGroupName"; "Ref" ] (properties filter) <> "FunctionLogGroup" then
                  $"the filter for {code} is not on the function's log group"

              let metric = (properties filter).GetProperty("MetricTransformations")[0]

              let alarms =
                  ofType "AWS::CloudWatch::Alarm"
                  |> List.filter (fun a ->
                      text [ "MetricName" ] (properties a) = text [ "MetricName" ] metric
                      && compact (at [ "Namespace" ] (properties a)) = compact (at [ "MetricNamespace" ] metric))

              match alarms with
              | [] -> $"no alarm on the metric for {code}"
              | alarm :: _ ->
                  match (properties alarm).TryGetProperty "AlarmActions" with
                  | true, actions when actions.GetArrayLength() > 0 -> ()
                  | _ -> $"the alarm for {code} notifies no one" ]

[<Fact>]
[<Trait("Verifies", "FID-OPS-003")>]
let ``the template alarms on configuration faults and provider contract violations`` () =
    Assert.Equal<string list>([ "FIDES.CONFIGURATION.UNAVAILABLE"; "FIDES.PROVIDER.CONTRACT_VIOLATION" ], alarmedCodes)
    Assert.Empty(alarmFindings (resourcesOf template))

/// The resource with one property of its `Properties` removed.
let private withoutProperty (name: string) (resource: JsonElement) =
    let dictionary (raw: string) =
        match JsonSerializer.Deserialize<Dictionary<string, JsonElement>> raw with
        | NonNull d -> d
        | Null -> failwith "an object was expected"

    let all = dictionary (resource.GetRawText())
    let properties = dictionary (all["Properties"].GetRawText())
    properties.Remove name |> ignore
    all["Properties"] <- JsonDocument.Parse(JsonSerializer.Serialize properties).RootElement
    JsonDocument.Parse(JsonSerializer.Serialize all).RootElement

[<Fact>]
[<Trait("Verifies", "FID-OPS-003")>]
let ``a template without the filters, the alarms or a notification target fails`` () =
    let resources = resourcesOf template
    let without (names: string list) = names |> List.fold (fun (m: Map<string, JsonElement>) name -> m.Remove name) resources

    Assert.NotEmpty(alarmFindings (without [ "ConfigurationUnavailableFilter" ]))
    Assert.NotEmpty(alarmFindings (without [ "ProviderContractViolationAlarm" ]))
    let bare = without [ "ConfigurationUnavailableFilter"; "ConfigurationUnavailableAlarm"; "ProviderContractViolationFilter"; "ProviderContractViolationAlarm" ]
    Assert.Equal(2, (alarmFindings bare).Length)

    let silent = resources.Add("ConfigurationUnavailableAlarm", withoutProperty "AlarmActions" resources["ConfigurationUnavailableAlarm"])
    Assert.Equal<string list>([ "the alarm for FIDES.CONFIGURATION.UNAVAILABLE notifies no one" ], alarmFindings silent)

[<Fact>]
[<Trait("Verifies", "FID-OPS-003")>]
let ``the alarms treat a quiet period as healthy and the topic reaches the operator`` () =
    for name in [ "ConfigurationUnavailableAlarm"; "ProviderContractViolationAlarm"; "UnexpectedFailureAlarm" ] do
        let alarm = [ "Resources"; name; "Properties" ]
        Assert.Equal("notBreaching", text (alarm @ [ "TreatMissingData" ]) template)
        Assert.Equal("GreaterThanOrEqualToThreshold", text (alarm @ [ "ComparisonOperator" ]) template)
        Assert.Equal("1", text (alarm @ [ "Threshold" ]) template)

    // A provider outage is one failed sign-in too many, not one: it alarms on a burst.
    let outage = [ "Resources"; "ProviderUnavailableAlarm"; "Properties" ]
    Assert.Equal("5", text (outage @ [ "Threshold" ]) template)
    Assert.Equal("300", text (outage @ [ "Period" ]) template)
    Assert.Equal("\"FIDES.PROVIDER.UNAVAILABLE\"", text [ "Resources"; "ProviderUnavailableFilter"; "Properties"; "FilterPattern" ] template)
    Assert.Equal(codeOf Diagnostics.providerUnavailable, "FIDES.PROVIDER.UNAVAILABLE")

    Assert.Equal("HasAlarmEmail", text [ "Resources"; "AlarmEmailSubscription"; "Condition" ] template)
    Assert.True((template.GetProperty "Outputs").TryGetProperty("AlarmTopicArn") |> fst)
