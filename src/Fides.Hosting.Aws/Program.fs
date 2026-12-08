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

    let configuration =
        Function.hostTimeout (variable Function.TimeoutVariable)
        |> Result.mapError List.singleton
        |> Result.bind (fun timeout -> Host.configurationWithin timeout (variable Function.ConfigurationVariable))

    match configuration with
    | Error problems ->
        eprintfn "Fides configuration is invalid: %s" (String.concat "; " problems)
        1
    | Ok configuration ->
        let ports = Function.livePorts (SecretsManagerPort.live (new AmazonSecretsManagerClient()))
        let aegis = Function.liveAegis ()

        let handler =
            Func<APIGatewayHttpApiV2ProxyRequest, ILambdaContext, Task<APIGatewayHttpApiV2ProxyResponse>>(fun request context ->
                Function.handle aegis configuration ports request context)

        use bootstrap = LambdaBootstrapBuilder.Create<APIGatewayHttpApiV2ProxyRequest, APIGatewayHttpApiV2ProxyResponse>(handler, DefaultLambdaJsonSerializer()).Build()
        bootstrap.RunAsync().GetAwaiter().GetResult()
        0
