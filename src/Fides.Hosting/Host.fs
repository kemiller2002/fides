namespace Fides.Hosting

open System
open System.Diagnostics
open Fides
open Fides.JsonWrite

/// What every hosting adapter does with a request once it has translated it.
module Host =
    /// The providers the exchange can use.
    let catalog = ProviderCatalog.ofList [ GitHub.provider GitHub.githubDotCom ]

    /// Reads the configuration document; the problems name no secret.
    let configuration (document: string option) =
        match document with
        | None
        | Some "" -> Error [ "no configuration document was supplied" ]
        | Some document -> Configuration.parse catalog document

    /// Reads the configuration document for a host that stops a request after
    /// `hostTimeout`, when it declares one: the exchange's time budget must end
    /// strictly before that, so the host never stops a sign-in between the
    /// provider issuing a token and Fides returning or revoking it
    /// (FIDES-LAMBDA-TIMEOUT).
    let configurationWithin (hostTimeout: TimeSpan option) (document: string option) =
        configuration document
        |> Result.bind (fun configuration ->
            match hostTimeout with
            | None -> Ok configuration
            | Some timeout ->
                ExchangeBudget.fitsHost timeout configuration.Budget
                |> Result.map (fun () -> configuration)
                |> Result.mapError List.singleton)

    /// The response header that returns the correlation identifier.
    [<Literal>]
    let CorrelationHeader = "X-Fides-Request-Id"

    /// The identifier the platform gave the request, if it is safe to log and
    /// to return: at most 128 characters of letters, digits and `-_.:=`. The
    /// platform's own id is trusted; nothing a caller sends is ever read, so a
    /// caller cannot choose an identifier or inject a log line (FID-OPS-004).
    let platformId (candidate: string | null) =
        match candidate with
        | null -> None
        | text ->
            let safe (c: char) = Char.IsAsciiLetterOrDigit c || "-_.:=".Contains c

            if text.Length >= 1 && text.Length <= 128 && Seq.forall safe text then
                Some text
            else
                None

    /// The correlation identifier for a request: the platform's when it is
    /// usable, else a fresh random one, so every audit line and fault has one.
    let correlationId (platform: string option) =
        platform |> Option.defaultWith (fun () -> Guid.NewGuid().ToString("N"))

    /// The log line for one answered request: the audit record, the
    /// correlation identifier and the duration, and nothing from the request
    /// or response. The principal is an identifier such as `github:583231`,
    /// present only when the exchange had identified the person (FID-OPS-007).
    let auditLine (correlation: string) (audit: Service.AuditRecord) (elapsed: TimeSpan) =
        render (
            objectOf
                [ "operation", Some(String audit.Operation)
                  "application", audit.Application |> Option.map String
                  "outcome", Some(String audit.Outcome)
                  "principal", audit.Principal |> Option.map String
                  "correlationId", Some(String correlation)
                  "durationMs", Some(Number(int64 elapsed.TotalMilliseconds)) ]
        )

    /// Returns the correlation identifier on a response, and lets a browser
    /// application read it when the response carries CORS headers.
    let private withCorrelation (correlation: string) (response: Service.HostResponse) =
        let cors = response.Headers |> List.exists (fun (name, _) -> name = "Access-Control-Allow-Origin")

        { response with
            Headers =
                response.Headers
                @ [ CorrelationHeader, correlation ]
                @ (if cors then [ "Access-Control-Expose-Headers", CorrelationHeader ] else []) }

    /// Answers a request and returns the response with its log line. An
    /// exception that escapes the exchange is captured and classified through
    /// Aegis and answered with `internal_error`; a provider or configuration
    /// failure is reported to Aegis as well (FID-EXC-005). Neither changes
    /// what the caller receives for an answered request, except that every
    /// response carries `X-Fides-Request-Id` (FID-OPS-004). `platform` is the
    /// hosting platform's request id.
    let handleCorrelated
        (aegis: Aegis.AegisConfig)
        (configuration: Configuration)
        (ports: Ports)
        (platform: string option)
        (request: Service.HostRequest)
        =
        task {
            let clock = Stopwatch.StartNew()
            let correlation = correlationId (platform |> Option.bind (fun id -> platformId id))
            let operation = Service.operationName request.Path
            let scope = Diagnostics.scope aegis correlation operation

            let! result =
                Aegis.Aegis.captureAsync aegis scope (Diagnostics.classify aegis) (fun () ->
                    Runtime.run ports (Service.handle configuration request) |> Async.AwaitTask)
                |> Async.StartAsTask

            match result with
            | Ok(response, audit) ->
                match Diagnostics.outcomeFault aegis scope audit.Outcome with
                | Some fault -> Aegis.Aegis.report aegis (Aegis.FaultRecorded fault) |> ignore
                | None -> ()

                return withCorrelation correlation response, auditLine correlation audit clock.Elapsed
            | Error _ ->
                let audit: Service.AuditRecord =
                    { Operation = operation
                      Application = None
                      Outcome = "internal_error"
                      Principal = None }

                return withCorrelation correlation Service.internalError, auditLine correlation audit clock.Elapsed
        }

    /// As `handleCorrelated`, with an identifier the host generates because
    /// the platform supplied none.
    let handle (aegis: Aegis.AegisConfig) (configuration: Configuration) (ports: Ports) (request: Service.HostRequest) =
        handleCorrelated aegis configuration ports None request
