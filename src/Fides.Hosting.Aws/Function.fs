namespace Fides.Hosting.Aws

open System
open System.Threading.Tasks
open Amazon.Lambda.APIGatewayEvents
open Amazon.Lambda.Core
open Fides
open Fides.Hosting

/// The Lambda function: translate, run the exchange, translate back, and log
/// the audit line and nothing else.
module Function =
    /// The environment variable holding the configuration document.
    [<Literal>]
    let ConfigurationVariable = "FIDES_CONFIGURATION"

    /// The environment variable declaring the function's own timeout, in
    /// seconds. Lambda does not tell a function its timeout before the first
    /// request, so the template declares it beside `Timeout`.
    [<Literal>]
    let TimeoutVariable = "FIDES_FUNCTION_TIMEOUT_SECONDS"

    /// The declared function timeout: `None` when undeclared, an error when
    /// it is not a positive whole number of seconds.
    let hostTimeout (value: string option) =
        match value with
        | None -> Ok None
        | Some text ->
            match Int32.TryParse(text.Trim(), Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture) with
            | true, seconds when seconds > 0 -> Ok(Some(TimeSpan.FromSeconds(float seconds)))
            | _ -> Error $"{TimeoutVariable} must be the function's timeout as a positive whole number of seconds"

    let handle (aegis: Aegis.AegisConfig) (configuration: Configuration) (ports: Ports) (request: APIGatewayHttpApiV2ProxyRequest) (context: ILambdaContext) =
        task {
            // The API Gateway request id joins the audit line to the access log;
            // the Lambda request id is the fallback for a direct invocation.
            let platform =
                Translation.platformRequestId request
                |> Option.orElse (if isNull (box context) then None else Option.ofObj context.AwsRequestId)

            let! response, line = Host.handleCorrelated aegis configuration ports platform (Translation.toHostRequest request)

            context.Logger.LogInformation line

            return Translation.toLambdaResponse response
        }

    /// Aegis for a deployed function: faults go to standard error, which
    /// Lambda sends to the function's log group.
    let liveAegis () =
        Diagnostics.configure (Some(string (typeof<Ports>.Assembly.GetName().Version))) [ Aegis.Sinks.standardError ]

    /// The ports a deployed function uses: an HttpClient whose calls take the
    /// timeout the exchange's budget gives them (ten seconds for a call made
    /// outside a budget), Secrets Manager behind a five-minute cache, and the
    /// system clock.
    let livePorts (secrets: SecretReference -> Task<Result<ClientSecret, unit>>) =
        let client = HttpPort.client ()
        let now () = DateTimeOffset.UtcNow

        { Send = HttpPort.send client (TimeSpan.FromSeconds 10.)
          SendWithin = fun timeout request -> HttpPort.send client timeout request
          ReadSecret = SecretCache.cached (TimeSpan.FromMinutes 5.) now secrets
          Now = now }
