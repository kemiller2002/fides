namespace Fides.UI

open Fides
open Fides.Client

/// Everything that can stop a Fides flow short of a usable session, as typed
/// values (FID-UX-010). Each comes from a typed client state, a callback
/// outcome or an exchange refusal, never from text.
[<RequireQualifiedAccess>]
type Cause =
    /// The exchange refused, with one of its protocol codes.
    | Refused of Protocol.Refusal
    /// The callback's state did not match this tab's pending sign-in.
    | StateInvalid
    /// The pending sign-in was older than its lifetime.
    | StateExpired
    /// The person did not authorize the application at the provider.
    | ProviderDenied
    /// The session reached its end (`expired`).
    | SessionExpired
    /// The session was revoked (`revoked`).
    | SessionRevoked
    /// The application refused an operation to a signed-in person (Limen `NotPermitted`).
    | ApplicationNotPermitted
    /// The exchange did not answer within the protocol timeout (FID-REL-009).
    | TimedOut
    /// The request could not be sent or its answer could not be read.
    | TransportFailed
    /// An answer outside the exchange's contract.
    | Unrecognized

module Cause =
    /// Every cause, for exhaustive checks.
    let all =
        [ yield! Protocol.allRefusals |> List.map Cause.Refused
          Cause.StateInvalid
          Cause.StateExpired
          Cause.ProviderDenied
          Cause.SessionExpired
          Cause.SessionRevoked
          Cause.ApplicationNotPermitted
          Cause.TimedOut
          Cause.TransportFailed
          Cause.Unrecognized ]

    /// The cause a callback ended with; `None` when it signed the person in.
    let ofCallback =
        function
        | CompletedSignIn _ -> None
        | StateInvalid -> Some Cause.StateInvalid
        | StateExpired -> Some Cause.StateExpired
        | ProviderDenied -> Some Cause.ProviderDenied
        | ExchangeRefused refusal -> Some(Cause.Refused refusal)

    /// The cause a session state shows; `None` for states that are not a failure.
    let ofSession =
        function
        | SignedOut
        | SigningIn
        | SignedIn _ -> None
        | Expired -> Some Cause.SessionExpired
        | Revoked -> Some Cause.SessionRevoked
        | ProviderUnavailable -> Some(Cause.Refused Protocol.ProviderUnavailable)

    /// A stable, non-secret code for diagnostics and tests.
    let code =
        function
        | Cause.Refused refusal -> Protocol.code refusal
        | Cause.StateInvalid -> "state_invalid"
        | Cause.StateExpired -> "state_expired"
        | Cause.ProviderDenied -> "provider_denied"
        | Cause.SessionExpired -> "expired"
        | Cause.SessionRevoked -> "revoked"
        | Cause.ApplicationNotPermitted -> "not_permitted"
        | Cause.TimedOut -> "timeout"
        | Cause.TransportFailed -> "transport_failure"
        | Cause.Unrecognized -> "unrecognized"

/// The three failure classes the person must be able to tell apart
/// (FID-UX-010, docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md section 3).
type FailureClass =
    /// Who you are could not be established: sign in.
    | AuthenticationFailure
    /// You are signed in, or were recognised, but are not permitted.
    | AuthorizationDenial
    /// The provider or the sign-in service failed: not your fault, try again.
    | ServiceOutage

module FailureClass =
    /// The one class of every cause. Exhaustive by construction: a new refusal
    /// does not compile until it is classified.
    let ofCause =
        function
        | Cause.StateInvalid
        | Cause.StateExpired
        | Cause.ProviderDenied
        | Cause.SessionExpired
        | Cause.SessionRevoked -> AuthenticationFailure
        | Cause.ApplicationNotPermitted -> AuthorizationDenial
        | Cause.TimedOut
        | Cause.TransportFailed
        | Cause.Unrecognized -> ServiceOutage
        | Cause.Refused refusal ->
            match refusal with
            | Protocol.CodeRejected
            | Protocol.MalformedRequest
            | Protocol.InvalidCodeVerifier
            | Protocol.IdentityRevoked
            | Protocol.RefreshRejected
            // The /v2 refresh cookie is absent or does not open: the person
            // signs in again (protocol 3.0).
            | Protocol.CookieMissing
            | Protocol.CookieInvalid -> AuthenticationFailure
            | Protocol.RepositoryAccessDenied
            | Protocol.OrganizationAccessDenied
            | Protocol.TenantContextInvalid
            // Configuration errors of the application: shown as denial to the
            // person and reported as faults to the operator (section 3).
            | Protocol.OriginNotAllowed
            | Protocol.RedirectUriNotAllowed
            | Protocol.UnknownApplication
            | Protocol.GrantNotBound -> AuthorizationDenial
            | Protocol.ProviderUnavailable
            | Protocol.ProviderContractViolation
            | Protocol.ConfigurationUnavailable
            // A path or method the exchange does not serve is a fault of the
            // integration, never the person's: the generic outage screen.
            | Protocol.NotFound
            | Protocol.MethodNotAllowed -> ServiceOutage

    let code =
        function
        | AuthenticationFailure -> "authentication"
        | AuthorizationDenial -> "authorization"
        | ServiceOutage -> "outage"

/// The error and recovery screens of the inventory (S5..S10).
[<RequireQualifiedAccess>]
type Problem =
    /// S5 Sign-in could not be completed.
    | SignInFailed
    /// S6 Sign-in cancelled.
    | SignInCancelled
    /// S7 Not permitted.
    | NotPermitted
    /// S8 Service unavailable.
    | ServiceUnavailable
    /// S9 Session expired.
    | SessionExpired
    /// S10 Session revoked.
    | SessionRevoked

module Problem =
    /// The screen a cause is shown on. It never crosses classes: every
    /// authentication failure lands on S5, S6, S9 or S10, every denial on S7,
    /// every outage on S8.
    let ofCause (cause: Cause) =
        match FailureClass.ofCause cause, cause with
        | AuthorizationDenial, _ -> Problem.NotPermitted
        | ServiceOutage, _ -> Problem.ServiceUnavailable
        | AuthenticationFailure, Cause.ProviderDenied -> Problem.SignInCancelled
        | AuthenticationFailure, Cause.SessionExpired
        | AuthenticationFailure, Cause.Refused Protocol.RefreshRejected
        | AuthenticationFailure, Cause.Refused Protocol.CookieMissing
        | AuthenticationFailure, Cause.Refused Protocol.CookieInvalid -> Problem.SessionExpired
        | AuthenticationFailure, Cause.SessionRevoked
        | AuthenticationFailure, Cause.Refused Protocol.IdentityRevoked -> Problem.SessionRevoked
        | AuthenticationFailure, _ -> Problem.SignInFailed

    let failureClass =
        function
        | Problem.SignInFailed
        | Problem.SignInCancelled
        | Problem.SessionExpired
        | Problem.SessionRevoked -> AuthenticationFailure
        | Problem.NotPermitted -> AuthorizationDenial
        | Problem.ServiceUnavailable -> ServiceOutage

    let code =
        function
        | Problem.SignInFailed -> "sign-in-failed"
        | Problem.SignInCancelled -> "sign-in-cancelled"
        | Problem.NotPermitted -> "not-permitted"
        | Problem.ServiceUnavailable -> "service-unavailable"
        | Problem.SessionExpired -> "session-expired"
        | Problem.SessionRevoked -> "session-revoked"

/// What the person can do about a problem. Each class has its own action
/// (FID-UX-010): authentication failures sign in again, denials never do,
/// outages retry.
[<RequireQualifiedAccess>]
type Recovery =
    /// Start a new sign-in, returning to the route the person was on.
    | SignInAgain
    /// Try the same thing again: start the sign-in again after an outage.
    | TryAgain
    /// End the current session (S7 while signed in).
    | SignOut
    /// Go back to the start page (S7 when no session exists).
    | ReturnToStart

module Recovery =
    let forProblem (problem: Problem) (signedIn: bool) =
        match problem with
        | Problem.SignInFailed
        | Problem.SignInCancelled
        | Problem.SessionExpired
        | Problem.SessionRevoked -> [ Recovery.SignInAgain ]
        | Problem.ServiceUnavailable -> [ Recovery.TryAgain ]
        | Problem.NotPermitted -> if signedIn then [ Recovery.SignOut ] else [ Recovery.ReturnToStart ]

/// An Aegis-style reference the person can quote to support: random, short,
/// and never derived from a code, token or provider text (FID-UX-007).
type Reference = private Reference of string

module Reference =
    let private alphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ"

    /// A reference from five random bytes the edge drew.
    let ofEntropy (bytes: byte array) =
        if bytes.Length < 5 then
            invalidArg (nameof bytes) "a reference needs five random bytes"

        let letters = bytes[0..4] |> Array.map (fun b -> alphabet[int b % alphabet.Length])
        Reference("FID-" + System.String letters)

    let text (Reference value) = value
