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
    /// The environment variable that holds the central authority's
    /// configuration document. When it is set the function is the authority.
    [<Literal>]
    let AuthorityVariable = "FIDES_AUTHORITY_CONFIGURATION"

    /// The environment variable that names the authority's DynamoDB table.
    [<Literal>]
    let AuthorityTableVariable = "FIDES_AUTHORITY_TABLE"

    /// As `handle`, for a function that runs the central authority, with the
    /// stateless exchange beside it while one is still configured.
    let handleCentral (aegis: Aegis.AegisConfig) (exchange: Configuration option) (authority: Host.CentralAuthority) (ports: Ports) (request: APIGatewayHttpApiV2ProxyRequest) (context: ILambdaContext) =
        task {
            let platform =
                Translation.platformRequestId request
                |> Option.orElse (if isNull (box context) then None else Option.ofObj context.AwsRequestId)

            let! response, line = Host.handleCentral aegis exchange authority ports platform (Translation.toHostRequest request)

            context.Logger.LogInformation line

            return Translation.toLambdaResponse response
        }

    /// What the function is, from its environment.
    type Startup =
        /// The stateless exchange alone, as before the central authority.
        | Exchange of Configuration
        /// The central authority on a table, with the exchange beside it
        /// while one is still configured.
        | Central of exchange: Configuration option * authority: Fides.Authority.AuthorityConfiguration * table: string

    /// Reads what the function is. Every problem stops it at initialisation:
    /// an authority with no table, or a document that does not parse, never
    /// answers a request.
    let startup (variable: string -> string option) : Result<Startup, string list> =
        let present name = variable name |> Option.filter (fun value -> value.Trim() <> "")

        let exchange () =
            hostTimeout (variable TimeoutVariable)
            |> Result.mapError List.singleton
            |> Result.bind (fun timeout -> Host.configurationWithin timeout (variable ConfigurationVariable))

        match present AuthorityVariable with
        | None -> exchange () |> Result.map Exchange
        | Some document ->
            let legacy =
                match present ConfigurationVariable with
                | None -> Ok None
                | Some _ -> exchange () |> Result.map Some

            match Host.authorityConfiguration (Some document), present AuthorityTableVariable, legacy with
            | Ok authority, Some table, Ok legacy -> Ok(Central(legacy, authority, table.Trim()))
            | authority, table, legacy ->
                Error(
                    (match authority with Error problems -> problems | Ok _ -> [])
                    @ (if table.IsNone then [ $"{AuthorityTableVariable} must name the authority's table" ] else [])
                    @ (match legacy with Error problems -> problems | Ok _ -> [])
                )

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
