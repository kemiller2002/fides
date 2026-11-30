namespace Fides

open System
open System.Text
open Fides.Protocol

/// The exchange as an HTTP service, still pure: a host-neutral request in,
/// an effect producing a host-neutral response out. A hosting adapter only
/// translates its platform's request and response shapes to these and runs
/// the effects (FID-HOST-001).
module Service =
    /// An HTTP request as any host receives it.
    [<StructuredFormatDisplay("{Display}")>]
    type HostRequest =
        { Method: string
          Path: string
          Headers: (string * string) list
          Body: string }

        member this.Display = $"{this.Method} {this.Path}"
        override this.ToString() = this.Display

    /// An HTTP response for the host to send. The body can carry tokens.
    [<StructuredFormatDisplay("{Display}")>]
    type HostResponse =
        { Status: int
          Headers: (string * string) list
          Body: string }

        member this.Display = $"HTTP {this.Status}"
        override this.ToString() = this.Display

    /// What the host may log about a request. It holds no request or response
    /// content: the operation, the application only if it is registered, the
    /// outcome code (FID-EXC-005) and, once the exchange had identified the
    /// person, the provider-qualified principal such as `github:583231`
    /// (FID-OPS-007). A principal is an identifier, never a credential. The
    /// correlation identifier is the host's, added where the platform's
    /// request id is known (FID-OPS-004).
    type AuditRecord =
        { Operation: string
          Application: string option
          Outcome: string
          Principal: string option }

    let header (name: string) (request: HostRequest) =
        request.Headers
        |> List.tryFind (fun (k, _) -> String.Equals(k, name, StringComparison.OrdinalIgnoreCase))
        |> Option.map snd

    let private allOrigins (configuration: Configuration) =
        configuration.Applications |> Map.toSeq |> Seq.collect (fun (_, a) -> a.Origins) |> Set.ofSeq

    /// CORS headers for an origin that is allowed, else none (FID-HOST-005).
    let corsHeaders (origin: string) =
        [ "Access-Control-Allow-Origin", origin
          "Vary", "Origin"
          "Access-Control-Allow-Methods", "POST, OPTIONS"
          "Access-Control-Allow-Headers", "content-type"
          "Access-Control-Max-Age", "600" ]

    /// CORS headers for `/v2`: the same, and the browser may send and accept
    /// the cookie. The origin is always the one exact registered origin,
    /// never `*` (protocol 3.0.0, section 7.4).
    let corsHeadersV2 (origin: string) = corsHeaders origin @ [ "Access-Control-Allow-Credentials", "true" ]

    /// Token responses must never be cached (RFC 6749 section 5.1).
    let private baseHeaders =
        [ "Cache-Control", "no-store"
          "Pragma", "no-cache"
          "X-Content-Type-Options", "nosniff" ]

    let private json = [ "Content-Type", "application/json" ]

    /// Which origin, if any, gets CORS headers: an origin registered for the
    /// named application, or, when no registered application is named, an
    /// origin registered for any application.
    let private corsOrigin (configuration: Configuration) (request: HostRequest) =
        match header "Origin" request with
        | None -> None
        | Some origin ->
            match Protocol.application request.Body |> Option.bind (Exchange.registered configuration) with
            | Some application -> if Exchange.originAllowed application (Some origin) then Some origin else None
            | None -> if (allOrigins configuration).Contains origin then Some origin else None

    let private respond configuration request status body =
        let cors =
            corsOrigin configuration request
            |> Option.map (if isV2 request.Path then corsHeadersV2 else corsHeaders)
            |> Option.defaultValue []
        let content = if String.IsNullOrEmpty body then [] else json

        { Status = status
          Headers = baseHeaders @ content @ cors
          Body = body }

    let private refuse configuration request refusal =
        respond configuration request (status refusal) (encodeRefusal refusal)

    /// The operation a path names: `token`, `refresh`, `revoke`, `organization`,
    /// `revoke_grant` or `unknown`.
    let operationName (path: string) =
        match path with
        | p when p = TokenPath || p = V2.TokenPath -> "token"
        | p when p = RefreshPath || p = V2.RefreshPath -> "refresh"
        | p when p = RevokePath || p = V2.RevokePath -> "revoke"
        | p when p = SwitchPath || p = V2.SwitchPath -> "organization"
        | p when p = RevokeGrantPath || p = V2.RevokeGrantPath -> "revoke_grant"
        | _ -> "unknown"

    let private audit configuration (request: HostRequest) (principal: Principal option) outcome =
        { Principal = principal |> Option.map Principal.value
          Operation = operationName request.Path
          Application =
            Protocol.application request.Body
            |> Option.filter (fun name -> (Exchange.registered configuration name).IsSome)
          Outcome = outcome }

    let private isJson (request: HostRequest) =
        match header "Content-Type" request with
        | Some value -> value.Trim().StartsWith("application/json", StringComparison.OrdinalIgnoreCase)
        | None -> false

    let private decode (request: HostRequest) =
        if Encoding.UTF8.GetByteCount request.Body > MaxBodyBytes || not (isJson request) then
            None
        else
            match request.Path with
            | p when p = TokenPath -> decodeTokenRequest request.Body |> Option.map Exchange.ExchangeCode
            | p when p = RefreshPath -> decodeRefreshRequest request.Body |> Option.map Exchange.RefreshTokens
            | p when p = RevokePath -> decodeRevokeRequest request.Body |> Option.map Exchange.RevokeToken
            | p when p = SwitchPath -> decodeSwitchRequest request.Body |> Option.map Exchange.SwitchOrganization
            | p when p = RevokeGrantPath -> decodeRevokeRequest request.Body |> Option.map Exchange.RevokeGrant
            | _ -> None

    let private knownPath (path: string) =
        path = TokenPath || path = RefreshPath || path = RevokePath || path = SwitchPath || path = RevokeGrantPath || List.contains path V2.Paths

    let private preflight configuration (request: HostRequest) =
        match header "Origin" request with
        | Some origin when (allOrigins configuration).Contains origin ->
            { Status = 204; Headers = baseHeaders @ (if isV2 request.Path then corsHeadersV2 origin else corsHeaders origin); Body = "" }
        | _ ->
            { Status = 403; Headers = baseHeaders @ json; Body = encodeRefusal OriginNotAllowed }

    /// The answer when the host itself fails unexpectedly: nothing about the
    /// failure, and no CORS headers.
    let internalError =
        { Status = 500
          Headers = baseHeaders @ json
          Body = "{\"error\":\"internal_error\"}" }

    // ---- Wire /v2: the sealed refresh cookie (WI-0064, protocol section 7) ----

    /// What `/v2` knows once the request is read.
    type private V2Call =
        | V2Token of Protocol.TokenRequest * Protocol.CookieRetention
        | V2Refresh of Protocol.RefreshRequest
        | V2Revoke of Protocol.RevokeRequest
        | V2Switch of Protocol.SwitchRequest
        | V2RevokeGrant of Protocol.RevokeRequest

    let private decodeV2 (request: HostRequest) =
        if Encoding.UTF8.GetByteCount request.Body > MaxBodyBytes || not (isJson request) then
            None
        else
            match request.Path with
            | p when p = V2.TokenPath -> decodeTokenRequestV2 request.Body |> Option.map V2Token
            | p when p = V2.RefreshPath -> decodeRefreshRequestV2 request.Body |> Option.map V2Refresh
            | p when p = V2.RevokePath -> decodeRevokeRequest request.Body |> Option.map V2Revoke
            | p when p = V2.SwitchPath -> decodeSwitchRequest request.Body |> Option.map V2Switch
            | p when p = V2.RevokeGrantPath -> decodeRevokeRequest request.Body |> Option.map V2RevokeGrant
            | _ -> None

    let private v2Application (call: V2Call) =
        match call with
        | V2Token(r, _) -> r.Application
        | V2Refresh r -> r.Application
        | V2Revoke r
        | V2RevokeGrant r -> r.Application
        | V2Switch r -> r.Application

    /// Reads the sealing keys. Unusable keys are `configuration_unavailable`
    /// to the caller; the value is never reported.
    let private sealingKeys (cookies: CookieConfiguration) =
        Effect.effect {
            match! Effect.readSecret cookies.SealingKey with
            | Error() -> return Error()
            | Ok keys -> return CookieSeal.parseKeys (Secret.reveal keys)
        }

    /// The cookie for a refreshed or new grant: sealed under the current key
    /// with a fresh nonce, with a lifetime only when the person chose to
    /// persist.
    let private issue (keys: CookieSeal.SealingKeys) (application: Application) (persistent: bool) (now: DateTimeOffset) (grant: TokenGrant) =
        Effect.random CookieSeal.NonceLength
        |> Effect.map (fun nonce ->
            let contents: CookieSeal.Contents =
                { Application = application.Id
                  RefreshToken = Secret.reveal grant.RefreshToken
                  ExpiresAt = grant.RefreshTokenExpiresAt
                  Persistent = persistent }

            let maxAge = if persistent then Some(lifetimeSeconds now grant.RefreshTokenExpiresAt) else None
            "Set-Cookie", CookieSeal.setCookie application.Id (CookieSeal.sealWith nonce keys contents) maxAge)

    /// Answers one `/v2` request. The guards come first (fetch metadata,
    /// registered origin, same site, JSON); then the exchange runs exactly as
    /// under `/v1`, with the refresh token taken from the cookie instead of
    /// the body, and a new cookie instead of a body token.
    let private handleV2 (configuration: Configuration) (cookies: CookieConfiguration) (request: HostRequest) : Effect<HostResponse * AuditRecord> =
        let origin = header "Origin" request
        let finish response outcome principal = Done(response, audit configuration request principal outcome)

        let refused refusal =
            finish (refuse configuration request refusal) (code refusal) None

        let withHeaders extra (response: HostResponse) =
            { response with Headers = response.Headers @ extra }

        let crossSite =
            match header "Sec-Fetch-Site" request with
            | Some site -> String.Equals(site.Trim(), "cross-site", StringComparison.OrdinalIgnoreCase)
            | None -> false

        match decodeV2 request with
        | None -> refused MalformedRequest
        | Some call ->
            match Exchange.registered configuration (v2Application call) with
            | None -> refused UnknownApplication
            | Some application when crossSite || not (Exchange.originAllowed application origin) -> refused OriginNotAllowed
            | Some application when not (Configuration.servesCookies configuration application) -> refused NotFound
            | Some application ->
                let run operation = Exchange.runAudited configuration origin operation

                // The refresh token the request stands for: the body's, for a
                // client that keeps it in memory, else the one in the cookie.
                // `Error` says why the cookie does not give one.
                let fromCookie (keys: CookieSeal.SealingKeys) (now: DateTimeOffset) =
                    match header "Cookie" request |> Option.map (CookieSeal.fromCookieHeader application.Id) with
                    | None
                    | Some(Ok None) -> Error CookieMissing
                    | Some(Error()) -> Error CookieInvalid
                    | Some(Ok(Some value)) ->
                        match CookieSeal.unseal keys application.Id now value with
                        | Ok contents -> Ok contents
                        | Error _ -> Error CookieInvalid

                // For operations that can proceed without one: sign-out must
                // work with a lost or invalid cookie.
                let optionalRefreshToken (supplied: string option) =
                    match supplied with
                    | Some token -> Done(Some token)
                    | None ->
                        Effect.effect {
                            let! now = Effect.now

                            match! sealingKeys cookies with
                            | Error() -> return None
                            | Ok keys ->
                                match fromCookie keys now with
                                | Ok contents -> return Some contents.RefreshToken
                                | Error _ -> return None
                        }

                let audited (answer: Exchange.Audited) (now: DateTimeOffset) (extra: (string * string) list) =
                    match answer.Result with
                    | Ok(Exchange.Switched view) -> respond configuration request 200 (encodeSwitched view) |> withHeaders extra, "switched"
                    | Ok Exchange.Revoked -> respond configuration request 204 "" |> withHeaders extra, "revoked"
                    | Ok Exchange.GrantRevoked -> respond configuration request 204 "" |> withHeaders extra, "grant_revoked"
                    | Ok _ -> refuse configuration request ProviderContractViolation |> withHeaders extra, code ProviderContractViolation
                    | Error refusal -> refuse configuration request refusal |> withHeaders extra, code refusal

                let conclude (answer: Exchange.Audited) (now: DateTimeOffset) extra =
                    let response, outcome = audited answer now extra
                    Done(response, audit configuration request answer.Principal outcome)

                let unavailable = refused ConfigurationUnavailable

                match call with
                | V2Token(token, retention) ->
                    // Sealing is possible before the code is spent: a code is
                    // never consumed for a cookie that cannot be set.
                    let proceed (keys: CookieSeal.SealingKeys option) =
                        Effect.effect {
                            let! answer = run (Exchange.ExchangeCode token)
                            let! now = Effect.now

                            match answer.Result, keys with
                            | Ok(Exchange.SignedIn(grant, identity, tenancy)), None ->
                                // Memory: the refresh token travels in the body, as in /v1.
                                let body = encodeGrantAtWith now grant (Some { identity with AuthenticatedAt = Some now }) tenancy
                                return respond configuration request 200 body, audit configuration request answer.Principal "signed_in"
                            | Ok(Exchange.SignedIn(grant, identity, tenancy)), Some keys ->
                                let! cookie = issue keys application (retention = CookieRetention.Persistent) now grant
                                let body = encodeGrantAtWithoutRefreshToken now grant (Some { identity with AuthenticatedAt = Some now }) tenancy
                                return respond configuration request 200 body |> withHeaders [ cookie ], audit configuration request answer.Principal "signed_in"
                            | Ok _, _ -> return! conclude { answer with Result = Error ProviderContractViolation } now []
                            | Error _, _ -> return! conclude answer now []
                        }

                    match retention with
                    | CookieRetention.Memory -> proceed None
                    | _ ->
                        Effect.effect {
                            match! sealingKeys cookies with
                            | Error() -> return! unavailable
                            | Ok keys -> return! proceed (Some keys)
                        }
                | V2Refresh refresh when refresh.RefreshToken <> "" ->
                    // A client that keeps the refresh token in memory: no cookie either way.
                    Effect.effect {
                        let! answer = run (Exchange.RefreshTokens refresh)
                        let! now = Effect.now

                        match answer.Result with
                        | Ok(Exchange.Refreshed(grant, tenancy)) ->
                            return respond configuration request 200 (encodeGrantAtWith now grant None tenancy), audit configuration request answer.Principal "refreshed"
                        | _ -> return! conclude answer now []
                    }
                | V2Refresh refresh ->
                    Effect.effect {
                        let! now = Effect.now

                        match! sealingKeys cookies with
                        | Error() -> return! unavailable
                        | Ok keys ->
                            match fromCookie keys now with
                            | Error refusal -> return! refused refusal
                            | Ok contents ->
                                let! answer = run (Exchange.RefreshTokens { refresh with RefreshToken = contents.RefreshToken })
                                let! after = Effect.now

                                match answer.Result with
                                | Ok(Exchange.Refreshed(grant, tenancy)) ->
                                    // Every refresh rotates the token, so it rotates the cookie.
                                    let! cookie = issue keys application contents.Persistent after grant
                                    let body = encodeGrantAtWithoutRefreshToken after grant None tenancy
                                    return respond configuration request 200 body |> withHeaders [ cookie ], audit configuration request answer.Principal "refreshed"
                                | _ -> return! conclude answer after []
                    }
                | V2Revoke revoke ->
                    Effect.effect {
                        let! token = optionalRefreshToken revoke.RefreshToken
                        let! answer = run (Exchange.RevokeToken { revoke with RefreshToken = token })
                        let! now = Effect.now
                        // Whatever the provider answered, the cookie ends.
                        return! conclude answer now [ "Set-Cookie", CookieSeal.deleteCookie application.Id ]
                    }
                | V2RevokeGrant revoke ->
                    Effect.effect {
                        let! token = optionalRefreshToken revoke.RefreshToken
                        let! answer = run (Exchange.RevokeGrant { revoke with RefreshToken = token })
                        let! now = Effect.now
                        return! conclude answer now [ "Set-Cookie", CookieSeal.deleteCookie application.Id ]
                    }
                | V2Switch switch ->
                    Effect.effect {
                        let! token = optionalRefreshToken switch.RefreshToken
                        let! answer = run (Exchange.SwitchOrganization { switch with RefreshToken = token })
                        let! now = Effect.now
                        return! conclude answer now []
                    }

    /// Answers one request.
    let handle (configuration: Configuration) (request: HostRequest) : Effect<HostResponse * AuditRecord> =
        let finish response outcome = Done(response, audit configuration request None outcome)

        let refused refusal =
            finish (refuse configuration request refusal) (code refusal)

        match request.Method.ToUpperInvariant(), knownPath request.Path with
        | _, false -> refused NotFound
        // A deployment without a sealing key serves no `/v2`: to a 3.0.0
        // client it is as an exchange from before 3.0.0 (protocol 7.7).
        | _, true when isV2 request.Path && configuration.Cookies.IsNone -> refused NotFound
        | "OPTIONS", true ->
            let response = preflight configuration request
            finish response (if response.Status = 204 then "preflight" else code OriginNotAllowed)
        | "POST", true when isV2 request.Path ->
            match configuration.Cookies with
            | Some cookies -> handleV2 configuration cookies request
            | None -> refused NotFound
        | "POST", true ->
            match decode request with
            | None -> refused MalformedRequest
            | Some operation ->
                Exchange.runAudited configuration (header "Origin" request) operation
                |> Effect.bind (fun audited -> Effect.now |> Effect.map (fun now -> audited, now))
                |> Effect.map (fun (audited, now) ->
                    let response, outcome =
                        match audited.Result with
                        | Ok(Exchange.SignedIn(grant, identity, tenancy)) ->
                            respond configuration request 200 (encodeGrantAtWith now grant (Some { identity with AuthenticatedAt = Some now }) tenancy), "signed_in"
                        | Ok(Exchange.Refreshed(grant, tenancy)) -> respond configuration request 200 (encodeGrantAtWith now grant None tenancy), "refreshed"
                        | Ok(Exchange.Switched view) -> respond configuration request 200 (encodeSwitched view), "switched"
                        | Ok Exchange.Revoked -> respond configuration request 204 "", "revoked"
                        | Ok Exchange.GrantRevoked -> respond configuration request 204 "", "grant_revoked"
                        | Error refusal -> refuse configuration request refusal, code refusal

                    response, audit configuration request audited.Principal outcome)
        | _, true -> refused MethodNotAllowed
