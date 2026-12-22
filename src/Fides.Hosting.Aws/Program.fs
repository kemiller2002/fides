module Fides.Hosting.Aws.Program

open System
open System.Threading.Tasks
open Amazon.Lambda.APIGatewayEvents
open Amazon.Lambda.Core
open Amazon.Lambda.RuntimeSupport
open Amazon.Lambda.Serialization.SystemTextJson
open Amazon.SecretsManager
open Fides.Hosting

/// Starts the Lambda runtime loop. An invalid configuration, including an
/// exchange time budget that does not end before the function's declared
/// timeout, stops the function at initialisation with the problems on
/// standard error, so a bad deployment fails visibly instead of answering
/// requests.
[<EntryPoint>]
let main _ =
    let variable name = Environment.GetEnvironmentVariable name |> Option.ofObj

    match Function.startup variable with
    | Error problems ->
        eprintfn "Fides configuration is invalid: %s" (String.concat "; " problems)
        1
    | Ok startup ->
        let ports = Function.livePorts (SecretsManagerPort.live (new AmazonSecretsManagerClient()))
        let aegis = Function.liveAegis ()

        let answer =
            match startup with
            | Function.Exchange configuration -> Function.handle aegis configuration ports
            | Function.Central(exchange, authority, table) ->
                let store = DynamoStore.live' (new Amazon.DynamoDBv2.AmazonDynamoDBClient()) table
                Function.handleCentral aegis exchange { Configuration = authority; Store = store } ports

        let handler =
            Func<APIGatewayHttpApiV2ProxyRequest, ILambdaContext, Task<APIGatewayHttpApiV2ProxyResponse>>(fun request context -> answer request context)

        use bootstrap = LambdaBootstrapBuilder.Create<APIGatewayHttpApiV2ProxyRequest, APIGatewayHttpApiV2ProxyResponse>(handler, DefaultLambdaJsonSerializer()).Build()
        bootstrap.RunAsync().GetAwaiter().GetResult()
        0
