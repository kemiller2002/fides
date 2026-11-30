namespace Fides.Client

open Fides

/// The exchange calls that end a session at the provider, as pure functions
/// (FID-SES-007, FID-SES-010). Clearing local state and telling other tabs is
/// the client's job and never waits for these.
module SignOutFlow =
    /// A revocation request for `access`, with the session's bound refresh
    /// token that proves the access token is this application's (FID-AUZ-009).
    /// The same body serves `POST /v1/revoke` (one token) and
    /// `POST /v1/revoke-grant` (the whole grant, protocol 2.3).
    let request (configuration: ClientConfiguration) (grant: TokenGrant) (access: AccessToken) =
        Protocol.encodeRevokeRequest
            { Application = configuration.Application
              AccessToken = Secret.reveal access
              RefreshToken = Some(Secret.reveal grant.RefreshToken) }

    /// The same for wire `/v2`: a session whose refresh token is in the
    /// cookie sends none (the exchange reads the cookie); one kept in memory
    /// sends it as in `/v1`.
    let requestV2 (configuration: ClientConfiguration) (session: Session) (access: AccessToken) =
        Protocol.encodeRevokeRequest
            { Application = configuration.Application
              AccessToken = Secret.reveal access
              RefreshToken = if session.Retention = MemoryOnly then Some(Secret.reveal session.Grant.RefreshToken) else None }

    /// How the exchange's answer ends the sign-out. Anything but a 204 means
    /// the provider did not confirm the revocation.
    let answered (outcome: HttpOutcome) =
        match outcome with
        | Responded { Status = 204 } -> RevokedAtProvider
        | Responded response ->
            RevocationFailed(Protocol.decodeRefusal response.Body |> Option.map Protocol.code |> Option.defaultValue "unknown")
        | Failed _ -> RevocationFailed(Protocol.code Protocol.ProviderUnavailable)
