namespace Fides.Hosting.Aws

open System
open System.Collections.Generic
open System.Text
open Amazon.Lambda.APIGatewayEvents
open Fides

/// Translates API Gateway HTTP API (payload format 2.0) events to the
/// host-neutral request and back. Nothing else (FID-HOST-001).
module Translation =
    /// The path the exchange routes on. A named stage prefixes the raw path
    /// with `/{stage}`; the default stage does not.
    let path (rawPath: string) (stage: string) =
        let prefix = "/" + stage

        if not (String.IsNullOrEmpty stage) && stage <> "$default" && rawPath.StartsWith(prefix + "/", StringComparison.Ordinal) then
            rawPath.Substring prefix.Length
        else
            rawPath

    let private body (request: APIGatewayHttpApiV2ProxyRequest) =
        match request.Body with
        | null -> ""
        | text when request.IsBase64Encoded ->
            try
                Encoding.UTF8.GetString(Convert.FromBase64String text)
            with :? FormatException ->
                // Undecodable: hand the exchange text it will refuse as malformed.
                "\u0000"
        | text -> text

    let toHostRequest (request: APIGatewayHttpApiV2ProxyRequest) : Service.HostRequest =
        let context = request.RequestContext

        let httpMethod, stage =
            match context with
            | null -> "", ""
            | context ->
                (match context.Http with
                 | null -> ""
                 | http -> string http.Method),
                string context.Stage

        let headers =
            match request.Headers with
            | null -> []
            | headers -> [ for KeyValue(name, value) in headers -> name, string value ]

        // API Gateway's HTTP API removes `Cookie` from the headers and lists
        // the cookies apart (payload format 2.0); the exchange reads the
        // header, so it is put back, exactly as the browser sent it.
        let cookies =
            match request.Cookies with
            | null -> []
            | cookies when cookies.Length = 0 -> []
            | cookies -> [ "Cookie", String.Join("; ", cookies) ]

        let requestPath = path (string request.RawPath) stage

        // The authority reads its parameters from the query string, which
        // API Gateway gives apart, still encoded as the browser sent it.
        let requestPath =
            match request.RawQueryString with
            | null
            | "" -> requestPath
            | query when Fides.Authority.Authority.serves requestPath -> requestPath + "?" + query
            | _ -> requestPath

        { Method = httpMethod
          Path = requestPath
          Headers = headers @ cookies
          Body = body request }

    /// The API Gateway request id, the same value the access log records as
    /// `$context.requestId`. The caller's own headers are never consulted
    /// (FID-OPS-004).
    let platformRequestId (request: APIGatewayHttpApiV2ProxyRequest) =
        match request.RequestContext with
        | null -> None
        | context ->
            match context.RequestId with
            | null
            | "" -> None
            | id -> Some id

    let toLambdaResponse (response: Service.HostResponse) =
        let headers = Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)

        // `Set-Cookie` cannot share a dictionary key, so API Gateway takes the
        // cookies as a list (payload format 2.0) and writes one header each.
        let isCookie (name: string) = String.Equals(name, "Set-Cookie", StringComparison.OrdinalIgnoreCase)

        for name, value in response.Headers do
            if not (isCookie name) then
                headers[name] <- value

        let cookies = response.Headers |> List.filter (fst >> isCookie) |> List.map snd

        let result = APIGatewayHttpApiV2ProxyResponse(StatusCode = response.Status, Headers = headers, Body = response.Body, IsBase64Encoded = false)
        if not cookies.IsEmpty then result.Cookies <- cookies |> Array.ofList
        result
