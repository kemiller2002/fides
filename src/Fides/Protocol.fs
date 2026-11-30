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
        /// The person belongs to no organization the application serves, or
        /// no longer does, or asked to act in one they do not belong to
        /// (protocol 2.2).
        | OrganizationAccessDenied
        /// A tenant context the exchange did not issue to this person for this
        /// application (protocol 2.2).
        | TenantContextInvalid
        | ProviderUnavailable
        | ProviderContractViolation
        | NotFound
        | MethodNotAllowed

    let allRefusals =
        [ MalformedRequest; UnknownApplication; OriginNotAllowed; RedirectUriNotAllowed; InvalidCodeVerifier
          ConfigurationUnavailable; CodeRejected; RefreshRejected; IdentityRevoked; RepositoryAccessDenied
          GrantNotBound; OrganizationAccessDenied; TenantContextInvalid; ProviderUnavailable; ProviderContractViolation; NotFound; MethodNotAllowed ]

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
        | OrganizationAccessDenied -> "organization_access_denied"
        | TenantContextInvalid -> "tenant_context_invalid"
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
        | OrganizationAccessDenied
        | TenantContextInvalid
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
    /// `POST /v1/organization` (protocol 2.2): switch the active organization.
    let SwitchPath = "/v1/organization"
    /// `POST /v1/revoke-grant` (protocol 2.3): revoke the person's whole grant
    /// for the provider client, signing them out of every application that
    /// shares it (FID-SES-010). Takes a `RevokeRequest`; the refresh token is
    /// required, not optional.
    let RevokeGrantPath = "/v1/revoke-grant"

    /// `POST /v1/token`.
    type TokenRequest =
        { Application: string
          Code: string
          CodeVerifier: string
          RedirectUri: string }

    /// `POST /v1/refresh`.
    /// `Tenant` (protocol 2.2) is the active tenant the client holds, returned
    /// to the exchange to be verified; it is never taken as given.
    type RefreshRequest =
        { Application: string
          RefreshToken: string
          Tenant: PresentedTenant option }

    /// `POST /v1/organization` (protocol 2.2). `Organization` is a request to
    /// act in an organization: the exchange derives the person's memberships
    /// itself and grants it only to a member. `RefreshToken` is the bound
    /// refresh token that proves the access token is this application's.
    type SwitchRequest =
        { Application: string
          AccessToken: string
          RefreshToken: string option
          Organization: string }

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
        render (
            objectOf
                [ "application", Some(String r.Application)
                  "refreshToken", Some(String r.RefreshToken)
                  "tenantContext",
                  r.Tenant |> Option.map (fun t -> Object [ "organization", String t.Claimed; "proof", String t.Proof ]) ]
        )

    let decodeRefreshRequest (body: string) =
        body
        |> JsonRead.object (fun root ->
            match text "application" root, text "refreshToken" root with
            | Some application, Some token ->
                // A present but unreadable tenant context is not ignored: it is
                // carried as an empty claim, which never verifies.
                let tenant =
                    if JsonRead.has "tenantContext" root then
                        match JsonRead.child "tenantContext" root with
                        | Some t -> Some { Claimed = text "organization" t |> Option.defaultValue ""; Proof = text "proof" t |> Option.defaultValue "" }
                        | None -> Some { Claimed = ""; Proof = "" }
                    else
                        None

                Some { Application = application; RefreshToken = token; Tenant = tenant }
            | _ -> None)

    let encodeSwitchRequest (r: SwitchRequest) =
        render (
            objectOf
                [ "application", Some(String r.Application)
                  "accessToken", Some(String r.AccessToken)
                  "refreshToken", r.RefreshToken |> Option.map String
                  "organization", Some(String r.Organization) ]
        )

    let decodeSwitchRequest (body: string) =
        body
        |> JsonRead.object (fun root ->
            match text "application" root, text "accessToken" root, text "organization" root with
            | Some application, Some access, Some organization ->
                Some { Application = application; AccessToken = access; RefreshToken = text "refreshToken" root; Organization = organization }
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

    let private tenancyValue (view: TenantView) =
        let repositories (tenant: Tenant) = Array(tenant.Repositories |> List.map (RepositoryName.value >> String))

        objectOf
            [ "memberships",
              Some(
                  Array(
                      view.Memberships
                      |> List.map (fun m -> Object [ "organization", String(OrganizationKey.value m.Organization); "login", String m.Login ])
                  )
              )
              "active",
              view.Active
              |> Option.map (fun a ->
                  Object
                      [ "organization", String(OrganizationKey.value a.Tenant.Organization)
                        "repositories", repositories a.Tenant
                        "proof", String a.Proof ]) ]

    /// A tenancy view as a JSON object (protocol 2.2).
    let encodeTenancy (view: TenantView) = render (tenancyValue view)

    let private grantObject (lifetimesAt: DateTimeOffset option) (grant: TokenGrant) (identity: Identity option) (tenancy: TenantView option) =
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
                            "authenticatedAt", i.AuthenticatedAt |> Option.map (formatInstant >> String) ])
                  "tenancy", tenancy |> Option.map tenancyValue ]
        )

    /// A token response without lifetimes: the absolute instants only. The
    /// client stores its sessions this way, on its own clock.
    let encodeGrant (grant: TokenGrant) (identity: Identity option) = grantObject None grant identity None

    /// The same with the session's tenancy (protocol 2.2), which a client
    /// stores with its session.
    let encodeGrantWith (grant: TokenGrant) (identity: Identity option) (tenancy: TenantView option) =
        grantObject None grant identity tenancy

    /// The exchange's token response at `now` on its clock: the absolute
    /// instants plus each token's remaining lifetime in seconds
    /// (`accessTokenExpiresIn`, `refreshTokenExpiresIn`), so a client can
    /// place the deadlines on its own clock (FID-REL-006).
    let encodeGrantAt (now: DateTimeOffset) (grant: TokenGrant) (identity: Identity option) =
        grantObject (Some now) grant identity None

    /// The same with the person's tenancy (protocol 2.2), for an application
    /// that serves organizations.
    let encodeGrantAtWith (now: DateTimeOffset) (grant: TokenGrant) (identity: Identity option) (tenancy: TenantView option) =
        grantObject (Some now) grant identity tenancy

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

    /// The answer to `POST /v1/organization`: the new tenancy only.
    let encodeSwitched (view: TenantView) = render (Object [ "tenancy", tenancyValue view ])

    /// How the `tenancy` of a response body reads (protocol 2.2).
    type TenancyRead =
        /// No `tenancy`: a single-tenant application, or an exchange before 2.2.
        | NoTenancy
        | Tenancy of TenantView
        /// A `tenancy` that is not well formed, or whose active organization is
        /// not one of its memberships. A reader treats it as a contract
        /// violation and keeps no organization.
        | UnreadableTenancy

    let private membershipOf (item: System.Text.Json.JsonElement) =
        match text "organization" item |> Option.bind OrganizationKey.parse, text "login" item with
        | Some organization, Some login -> Some { Membership.Organization = organization; Login = login }
        | _ -> None

    let private activeOf (memberships: Membership list) (item: System.Text.Json.JsonElement) =
        let repositories = JsonRead.strings "repositories" item |> Option.map (List.map RepositoryName.parse)

        match text "organization" item |> Option.bind OrganizationKey.parse, repositories, text "proof" item with
        | Some organization, Some parsed, Some proof when
            not parsed.IsEmpty
            && parsed |> List.forall Result.isOk
            && memberships |> List.exists (fun m -> m.Organization = organization)
            ->
            Some { Tenant = ({ Organization = organization; Repositories = parsed |> List.choose Result.toOption }: Tenant); Proof = proof }
        | _ -> None

    let private tenancyFrom (element: System.Text.Json.JsonElement) =
        match JsonRead.array "memberships" element with
        | None -> None
        | Some items ->
            let memberships = items |> List.map membershipOf

            if memberships |> List.exists Option.isNone then
                None
            else
                let memberships = memberships |> List.choose id

                match JsonRead.has "active" element, JsonRead.child "active" element with
                | false, _ -> Some { Memberships = memberships; Active = None }
                | true, None -> None
                | true, Some active -> activeOf memberships active |> Option.map (fun a -> { Memberships = memberships; Active = Some a })

    /// Reads the `tenancy` of a token response or a switch response.
    let decodeTenancy (body: string) : TenancyRead =
        body
        |> JsonRead.object (fun root ->
            if JsonRead.has "tenancy" root then
                match JsonRead.child "tenancy" root |> Option.bind tenancyFrom with
                | Some view -> Some(Tenancy view)
                | None -> Some UnreadableTenancy
            else
                Some NoTenancy)
        |> Option.defaultValue UnreadableTenancy

    let encodeRefusal (refusal: Refusal) = render (Object [ "error", String(code refusal) ])

    /// Reads a refusal body: `{"error": "<code>"}` with a known code.
    let decodeRefusal (body: string) =
        body |> JsonRead.object (text "error") |> Option.bind ofCode
