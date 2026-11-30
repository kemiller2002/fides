namespace Fides

open System
open System.Globalization

/// The exchange's public wire contract (docs/architecture/EXCHANGE-PROTOCOL.md),
/// shared by the exchange and the client so both read and write it the same way.
module Protocol =
    /// Every refusal the exchange can answer with. The codes are the contract.
    type Refusal =
        | MalformedRequest
        | UnknownApplication
        | OriginNotAllowed
        | RedirectUriNotAllowed
        | InvalidCodeVerifier
        | ConfigurationUnavailable
        | CodeRejected
        | RefreshRejected
        | IdentityRevoked
        | RepositoryAccessDenied
        /// A revocation not bound to the requesting application (protocol 2.0).
        | GrantNotBound
        | ProviderUnavailable
        | ProviderContractViolation
        | NotFound
        | MethodNotAllowed

    let allRefusals =
        [ MalformedRequest; UnknownApplication; OriginNotAllowed; RedirectUriNotAllowed; InvalidCodeVerifier
          ConfigurationUnavailable; CodeRejected; RefreshRejected; IdentityRevoked; RepositoryAccessDenied
          GrantNotBound; ProviderUnavailable; ProviderContractViolation; NotFound; MethodNotAllowed ]

    let code =
        function
        | MalformedRequest -> "malformed_request"
        | UnknownApplication -> "unknown_application"
        | OriginNotAllowed -> "origin_not_allowed"
        | RedirectUriNotAllowed -> "redirect_uri_not_allowed"
        | InvalidCodeVerifier -> "invalid_code_verifier"
        | ConfigurationUnavailable -> "configuration_unavailable"
        | CodeRejected -> "code_rejected"
        | RefreshRejected -> "refresh_rejected"
        | IdentityRevoked -> "identity_revoked"
        | RepositoryAccessDenied -> "repository_access_denied"
        | GrantNotBound -> "grant_not_bound"
        | ProviderUnavailable -> "provider_unavailable"
        | ProviderContractViolation -> "provider_contract_violation"
        | NotFound -> "not_found"
        | MethodNotAllowed -> "method_not_allowed"

    let status =
        function
        | MalformedRequest
        | UnknownApplication
        | RedirectUriNotAllowed
        | InvalidCodeVerifier
        | CodeRejected -> 400
        | RefreshRejected
        | IdentityRevoked -> 401
        | OriginNotAllowed
        | RepositoryAccessDenied
        | GrantNotBound -> 403
        | NotFound -> 404
        | MethodNotAllowed -> 405
        | ConfigurationUnavailable -> 500
        | ProviderContractViolation -> 502
        | ProviderUnavailable -> 503

    let ofCode (value: string) = allRefusals |> List.tryFind (fun r -> code r = value)

    /// The largest request body the exchange reads, in UTF-8 bytes.
    [<Literal>]
    let MaxBodyBytes = 8192

    let TokenPath = "/v1/token"
    let RefreshPath = "/v1/refresh"
    let RevokePath = "/v1/revoke"

    /// `POST /v1/token`.
    type TokenRequest =
        { Application: string
          Code: string
          CodeVerifier: string
          RedirectUri: string }

    /// `POST /v1/refresh`.
    type RefreshRequest = { Application: string; RefreshToken: string }

    /// `POST /v1/revoke`. `RefreshToken` (protocol 2.0) is the session's
    /// bound refresh token; it proves the access token was issued through the
    /// requesting application (FID-AUZ-009).
    type RevokeRequest =
        { Application: string
          AccessToken: string
          RefreshToken: string option }

    open JsonWrite

    let private text (name: string) root = JsonRead.string name root |> Option.filter (fun v -> v.Length > 0)

    let encodeTokenRequest (r: TokenRequest) =
        render (Object [ "application", String r.Application; "code", String r.Code; "codeVerifier", String r.CodeVerifier; "redirectUri", String r.RedirectUri ])

    let decodeTokenRequest (body: string) =
        body
        |> JsonRead.object (fun root ->
            match text "application" root, text "code" root, text "codeVerifier" root, text "redirectUri" root with
            | Some application, Some code, Some verifier, Some redirect ->
                Some { Application = application; Code = code; CodeVerifier = verifier; RedirectUri = redirect }
            | _ -> None)

    let encodeRefreshRequest (r: RefreshRequest) =
        render (Object [ "application", String r.Application; "refreshToken", String r.RefreshToken ])

    let decodeRefreshRequest (body: string) =
        body
        |> JsonRead.object (fun root ->
            match text "application" root, text "refreshToken" root with
            | Some application, Some token -> Some { Application = application; RefreshToken = token }
            | _ -> None)

    let encodeRevokeRequest (r: RevokeRequest) =
        render (
            objectOf
                [ "application", Some(String r.Application)
                  "accessToken", Some(String r.AccessToken)
                  "refreshToken", r.RefreshToken |> Option.map String ]
        )

    let decodeRevokeRequest (body: string) =
        body
        |> JsonRead.object (fun root ->
            match text "application" root, text "accessToken" root with
            | Some application, Some token -> Some { Application = application; AccessToken = token; RefreshToken = text "refreshToken" root }
            | _ -> None)

    /// The application named by a request body, if it names one.
    let application (body: string) = body |> JsonRead.object (text "application")

    /// Instants travel as UTC ISO 8601 with a `Z`.
    let formatInstant (instant: DateTimeOffset) =
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)

    let parseInstant (value: string) =
        match DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) with
        | true, instant -> Some instant
        | _ -> None

    /// Whole seconds from `now` until `instant`, rounded down and never
    /// negative, so a lifetime never outlasts the deadline it describes.
    let lifetimeSeconds (now: DateTimeOffset) (instant: DateTimeOffset) =
        max 0L (int64 (Math.Floor (instant - now).TotalSeconds))

    let private grantObject (lifetimesAt: DateTimeOffset option) (grant: TokenGrant) (identity: Identity option) =
        let lifetime (instant: DateTimeOffset) =
            lifetimesAt |> Option.map (fun now -> Number(lifetimeSeconds now instant))

        render (
            objectOf
                [ "accessToken", Some(String(Secret.reveal grant.AccessToken))
                  "accessTokenExpiresAt", Some(String(formatInstant grant.AccessTokenExpiresAt))
                  "accessTokenExpiresIn", lifetime grant.AccessTokenExpiresAt
                  "refreshToken", Some(String(Secret.reveal grant.RefreshToken))
                  "refreshTokenExpiresAt", Some(String(formatInstant grant.RefreshTokenExpiresAt))
                  "refreshTokenExpiresIn", lifetime grant.RefreshTokenExpiresAt
                  "identity",
                  identity
                  |> Option.map (fun i ->
                      let (ProviderId provider) = i.Provider

                      objectOf
                          [ "provider", Some(String provider)
                            "subject", Some(String i.Subject)
                            "login", Some(String i.Login)
                            "name", i.Name |> Option.map String
                            // Derived and additive (2.1.0): the key applications use.
                            "principal", Principal.create i.Provider i.Subject |> Option.map (Principal.value >> String)
                            "authenticatedAt", i.AuthenticatedAt |> Option.map (formatInstant >> String) ]) ]
        )

    /// A token response without lifetimes: the absolute instants only. The
    /// client stores its sessions this way, on its own clock.
    let encodeGrant (grant: TokenGrant) (identity: Identity option) = grantObject None grant identity

    /// The exchange's token response at `now` on its clock: the absolute
    /// instants plus each token's remaining lifetime in seconds
    /// (`accessTokenExpiresIn`, `refreshTokenExpiresIn`), so a client can
    /// place the deadlines on its own clock (FID-REL-006).
    let encodeGrantAt (now: DateTimeOffset) (grant: TokenGrant) (identity: Identity option) =
        grantObject (Some now) grant identity

    let private identityOf root =
        JsonRead.child "identity" root
        |> Option.bind (fun i ->
            match text "provider" i, text "subject" i, text "login" i with
            | Some provider, Some subject, Some login ->
                Some
                    { Provider = ProviderId provider
                      Subject = subject
                      Login = login
                      Name = text "name" i
                      AuthenticatedAt = text "authenticatedAt" i |> Option.bind parseInstant }
            | _ -> None)

    /// Reads a token response. The identity is `None` when absent.
    let decodeGrant (body: string) : (TokenGrant * Identity option) option =
        body
        |> JsonRead.object (fun root ->
            match
                text "accessToken" root,
                text "accessTokenExpiresAt" root |> Option.bind parseInstant,
                text "refreshToken" root,
                text "refreshTokenExpiresAt" root |> Option.bind parseInstant
            with
            | Some access, Some accessExpiry, Some refresh, Some refreshExpiry ->
                Some(
                    { AccessToken = Secret.create access
                      AccessTokenExpiresAt = accessExpiry
                      RefreshToken = Secret.create refresh
                      RefreshTokenExpiresAt = refreshExpiry },
                    identityOf root
                )
            | _ -> None)

    /// Reads a token response received at `receivedAt` on the reader's own
    /// clock (FID-REL-006). When the response carries lifetimes, both
    /// deadlines are `receivedAt` plus the lifetime, whatever the sender's
    /// clock says; an older exchange that sends only absolute instants is read
    /// as before.
    let decodeGrantReceivedAt (receivedAt: DateTimeOffset) (body: string) : (TokenGrant * Identity option) option =
        let lifetimes =
            body
            |> JsonRead.object (fun root ->
                match JsonRead.int64 "accessTokenExpiresIn" root, JsonRead.int64 "refreshTokenExpiresIn" root with
                | Some access, Some refresh when access >= 0L && refresh >= 0L -> Some(access, refresh)
                | _ -> None)

        decodeGrant body
        |> Option.map (fun (grant, identity) ->
            match lifetimes with
            | Some(access, refresh) ->
                { grant with
                    AccessTokenExpiresAt = receivedAt.AddSeconds(float access)
                    RefreshTokenExpiresAt = receivedAt.AddSeconds(float refresh) },
                identity
            | None -> grant, identity)

    let encodeRefusal (refusal: Refusal) = render (Object [ "error", String(code refusal) ])

    /// Reads a refusal body: `{"error": "<code>"}` with a known code.
    let decodeRefusal (body: string) =
        body |> JsonRead.object (text "error") |> Option.bind ofCode
