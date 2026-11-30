namespace Fides.Client

open System
open Fides

/// When the token provider can hand out a token and when it must refresh, as
/// pure decisions (FID-CLI-001, FID-CLI-003).
module Tokens =
    /// A token is refreshed this long before it expires, so a caller never
    /// gets one that dies mid-request.
    let refreshMargin = TimeSpan.FromMinutes 5.

    type Decision =
        | Use of AccessToken
        | Refresh of Session
        | Unavailable of TokenUnavailable

    /// What to do with the session for a token request now. Every deadline is
    /// on the client's own clock (FID-REL-006), and the boundaries fail closed
    /// (FID-REL-007): the token is used only while more than the margin is
    /// left; from `expiry - margin` on it is refreshed; at the refresh token's
    /// expiry instant the session is expired and no refresh is attempted.
    let decide (now: DateTimeOffset) (state: SessionState) (session: Session option) =
        match session with
        | None ->
            match state with
            | SessionState.Revoked -> Unavailable TokenUnavailable.Revoked
            | SessionState.Expired -> Unavailable TokenUnavailable.Expired
            | _ -> Unavailable TokenUnavailable.NoToken
        | Some session when session.Grant.AccessTokenExpiresAt - refreshMargin > now -> Use session.Grant.AccessToken
        | Some session when session.Grant.RefreshTokenExpiresAt <= now -> Unavailable TokenUnavailable.Expired
        | Some session -> Refresh session

    /// What to do when an application or Arca got a `401` for the access token
    /// (FID-SES-005): one refresh attempt, never a verdict of revoked by
    /// itself. The rejected access token is treated as expired from `now`, so
    /// it is never handed out again, even if the refresh cannot reach the
    /// exchange (FID-REL-010). A refresh token already at its expiry instant
    /// cannot be used: the session is expired.
    let afterUnauthorized (now: DateTimeOffset) (session: Session option) =
        match session with
        | None -> Unavailable TokenUnavailable.NoToken
        | Some session when session.Grant.RefreshTokenExpiresAt <= now -> Unavailable TokenUnavailable.Expired
        | Some session ->
            Refresh
                { session with
                    Grant = { session.Grant with AccessTokenExpiresAt = min session.Grant.AccessTokenExpiresAt now } }

    /// The session to write back to the store after a 401 marked its access
    /// token expired (WI-0050, FID-REL-010), so a reload during an outage does
    /// not restore the rejected token. Written only when the store still holds
    /// the very grant that was marked (same access and refresh token) and holds
    /// it unmarked: a grant renewed by this or another tab is never overwritten
    /// by the older one, and an already marked or removed record is left alone.
    let markToPersist (marked: Session option) (stored: Session option) =
        match marked, stored with
        | Some marked, Some stored when
            stored.Grant.AccessToken = marked.Grant.AccessToken
            && stored.Grant.RefreshToken = marked.Grant.RefreshToken
            && stored.Grant.AccessTokenExpiresAt > marked.Grant.AccessTokenExpiresAt
            ->
            Some { stored with Grant = { stored.Grant with AccessTokenExpiresAt = marked.Grant.AccessTokenExpiresAt } }
        | _ -> None

    /// How a refresh ended.
    type RefreshResult =
        /// New tokens; the session continues.
        | Renewed of Session
        /// The grant is gone: revoked, its refresh token already used elsewhere,
        /// or the renewed token lost the required repository.
        | Rejected
        /// The cookie that carried the refresh token is gone or does not open
        /// (`cookie_missing`, `cookie_invalid`, protocol 3.0.0): the session
        /// ends as `expired`, not `revoked`.
        | Lapsed
        /// The exchange or provider failed; keep the session and retry later.
        | Unreachable of reason: string

    /// Reads the exchange's answer to `/v1/refresh`, requested at `requestedAt`
    /// on the client's clock. The new deadlines are `requestedAt` plus the
    /// lifetimes the exchange sent (FID-REL-006); the request precedes the
    /// answer, so the deadlines can only err early.
    let private refreshedAs (cookie: bool) (requestedAt: DateTimeOffset) (session: Session) (outcome: HttpOutcome) =
        let read = if cookie then Protocol.decodeGrantCookieReceivedAt else Protocol.decodeGrantReceivedAt

        match outcome with
        | Failed _ -> Unreachable(Protocol.code Protocol.ProviderUnavailable)
        | Responded { Status = 200; Body = body } ->
            // The tenancy is replaced by what the exchange just derived: a
            // refresh never carries an organization over by itself (FID-ORG-003).
            match read requestedAt body, Protocol.decodeTenancy body with
            | Some(grant, _), Protocol.NoTenancy -> Renewed { session with Grant = grant; Tenancy = None }
            | Some(grant, _), Protocol.Tenancy view -> Renewed { session with Grant = grant; Tenancy = Some view }
            | _ -> Unreachable(Protocol.code Protocol.ProviderContractViolation)
        | Responded response ->
            match Protocol.decodeRefusal response.Body with
            | Some Protocol.CookieMissing
            | Some Protocol.CookieInvalid -> Lapsed
            | Some Protocol.RefreshRejected -> Rejected
            // The renewed token can no longer read the application's required
            // repository, or is refused outright: the exchange revoked it, and
            // the session ends (FID-AUZ-008).
            | Some Protocol.RepositoryAccessDenied
            // The person no longer belongs to any organization the application
            // serves, or the tenant context did not verify: the grant ends.
            | Some Protocol.OrganizationAccessDenied
            | Some Protocol.TenantContextInvalid
            | Some Protocol.IdentityRevoked -> Rejected
            | Some refusal -> Unreachable(Protocol.code refusal)
            | None -> Unreachable(Protocol.code Protocol.ProviderUnavailable)

    /// Reads the exchange's answer to `/v1/refresh`.
    let refreshed (requestedAt: DateTimeOffset) (session: Session) (outcome: HttpOutcome) = refreshedAs false requestedAt session outcome

    /// Reads the exchange's answer to `/v2/refresh`: a session whose refresh
    /// token is in the cookie reads a response without `refreshToken`.
    let refreshedV2 (requestedAt: DateTimeOffset) (session: Session) (outcome: HttpOutcome) =
        refreshedAs (session.Retention <> MemoryOnly) requestedAt session outcome
