namespace Fides.Client

open Fides

/// How a switch of organization ended (FID-ORG-003).
type SwitchResult =
    /// The exchange derived the person's memberships again and the person is
    /// acting in the organization. The view is the new tenancy.
    | Switched of TenantView
    /// No request was made: there is no session, or the organization is not
    /// one of the person's memberships (FID-ORG-007).
    | NotPermitted
    /// The exchange refused, for example `organization_access_denied`.
    | SwitchDenied of Protocol.Refusal
    /// The exchange or provider could not answer; no organization is active.
    | SwitchFailed of reason: string

/// Switching organization as pure decisions. The client holds no authority
/// over which organizations a person may use; it asks the exchange, which
/// derives memberships from the provider again.
module Organizations =
    /// The request to act in `organization`, with the session's current
    /// access token and bound refresh token.
    let request (configuration: ClientConfiguration) (session: Session) (access: AccessToken) (organization: OrganizationKey) : Protocol.SwitchRequest =
        { Application = configuration.Application
          AccessToken = Secret.reveal access
          RefreshToken = Some(Secret.reveal session.Grant.RefreshToken)
          Organization = OrganizationKey.value organization }

    /// The same for wire `/v2`: a cookie-retained session sends no refresh token.
    let requestV2 (configuration: ClientConfiguration) (session: Session) (access: AccessToken) (organization: OrganizationKey) : Protocol.SwitchRequest =
        { request configuration session access organization with
            RefreshToken = if session.Retention = MemoryOnly then Some(Secret.reveal session.Grant.RefreshToken) else None }

    /// Whether the session lists the organization among its memberships. A
    /// session without tenancy lists none.
    let isMember (session: Session) (organization: OrganizationKey) =
        match session.Tenancy with
        | Some view -> view.Memberships |> List.exists (fun m -> m.Organization = organization)
        | None -> false

    /// The session with no active organization: nothing of the organization
    /// being left survives a switch attempt, whatever its outcome (FID-ORG-003).
    let cleared (session: Session) =
        { session with Tenancy = session.Tenancy |> Option.map (fun view -> { view with Active = None }) }

    /// The active organization of a session, if any.
    let active (session: Session option) =
        session |> Option.bind _.Tenancy |> Option.bind _.Active |> Option.map (fun a -> a.Tenant.Organization)

    /// Reads the exchange's answer to `/v1/organization`.
    let answered (outcome: HttpOutcome) : SwitchResult =
        match outcome with
        | Failed _ -> SwitchFailed(Protocol.code Protocol.ProviderUnavailable)
        | Responded { Status = 200; Body = body } ->
            match Protocol.decodeTenancy body with
            | Protocol.Tenancy view -> Switched view
            | _ -> SwitchFailed(Protocol.code Protocol.ProviderContractViolation)
        | Responded response ->
            match Protocol.decodeRefusal response.Body with
            | Some refusal -> SwitchDenied refusal
            | None -> SwitchFailed(Protocol.code Protocol.ProviderUnavailable)
