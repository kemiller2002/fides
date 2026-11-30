/// Fides's client acceptance scenarios (FID-TEST-001): callback outcomes,
/// session states and token-provider results, run against the client
/// (WI-0009). Split from `Scenarios` (exchange scenarios) to keep each file
/// small; the categories are shared.
module Fides.Acceptance.ClientScenarios

open Fides.Acceptance.Scenarios

// ---------------------------------------------------------------------------
// Client callback scenarios (run against the client in WI-0009).

/// A pending sign-in this tab stored before navigating to GitHub.
type Pending = { State: string; AgeMinutes: int }

type CallbackStep =
    { Query: (string * string) list
      /// The client's outcome code (EXCHANGE-PROTOCOL.md section 5).
      Expect: string
      ExchangeCalled: bool }

type CallbackScenario =
    { Id: string
      Category: Category
      Requirements: string list
      Description: string
      Pending: Pending option
      /// What the exchange answers if it is called: `signed_in` or a refusal code.
      ExchangeAnswer: string
      Steps: CallbackStep list }

let private pendingState = "c3RhdGUtZml4dHVyZS0wMDAwMDAwMDAwMDAwMDAwMDA"

let private callback query expect called =
    { Query = query; Expect = expect; ExchangeCalled = called }

let callbackScenarios: CallbackScenario list =
    [ { Id = "callback-succeeds"; Category = Supporting; Requirements = [ "FID-CLI-001" ]
        Description = "A callback with the pending state completes sign-in"
        Pending = Some { State = pendingState; AgeMinutes = 1 }; ExchangeAnswer = "signed_in"
        Steps = [ callback [ "code", "sim-code-0001"; "state", pendingState ] "signed_in" true ] }
      { Id = "invalid-state"; Category = InvalidState; Requirements = [ "FID-EXC-001" ]
        Description = "A callback whose state differs from the pending one is refused without calling the exchange"
        Pending = Some { State = pendingState; AgeMinutes = 1 }; ExchangeAnswer = "signed_in"
        Steps = [ callback [ "code", "sim-code-0001"; "state", "Zm9yZ2VkLXN0YXRlLTAwMDAwMDAwMDAwMDAwMDAwMDA" ] "state_invalid" false ] }
      { Id = "missing-state"; Category = InvalidState; Requirements = [ "FID-EXC-001" ]
        Description = "A callback without state is refused"
        Pending = Some { State = pendingState; AgeMinutes = 1 }; ExchangeAnswer = "signed_in"
        Steps = [ callback [ "code", "sim-code-0001" ] "state_invalid" false ] }
      { Id = "unsolicited-callback"; Category = InvalidState; Requirements = [ "FID-EXC-001" ]
        Description = "A callback this tab never started (login CSRF) is refused"
        Pending = None; ExchangeAnswer = "signed_in"
        Steps = [ callback [ "code", "sim-code-0001"; "state", pendingState ] "state_invalid" false ] }
      { Id = "replayed-state"; Category = Replay; Requirements = [ "FID-EXC-003" ]
        Description = "The same callback a second time finds the pending sign-in consumed"
        Pending = Some { State = pendingState; AgeMinutes = 1 }; ExchangeAnswer = "signed_in"
        Steps =
          [ callback [ "code", "sim-code-0001"; "state", pendingState ] "signed_in" true
            callback [ "code", "sim-code-0001"; "state", pendingState ] "state_invalid" false ] }
      { Id = "expired-state"; Category = InvalidState; Requirements = [ "FID-EXC-001" ]
        Description = "A pending sign-in older than ten minutes is refused"
        Pending = Some { State = pendingState; AgeMinutes = 11 }; ExchangeAnswer = "signed_in"
        Steps = [ callback [ "code", "sim-code-0001"; "state", pendingState ] "state_expired" false ] }
      { Id = "user-denied"; Category = Supporting; Requirements = [ "FID-CLI-003" ]
        Description = "The person declining at GitHub is a typed outcome"
        Pending = Some { State = pendingState; AgeMinutes = 1 }; ExchangeAnswer = "signed_in"
        Steps = [ callback [ "error", "access_denied"; "state", pendingState ] "provider_denied" false ] }
      { Id = "callback-exchange-refused"; Category = WrongCallback; Requirements = [ "FID-CLI-003" ]
        Description = "An exchange refusal reaches the application as its code"
        Pending = Some { State = pendingState; AgeMinutes = 1 }; ExchangeAnswer = "redirect_uri_not_allowed"
        Steps = [ callback [ "code", "sim-code-0001"; "state", pendingState ] "redirect_uri_not_allowed" true ] }
      { Id = "callback-provider-outage"; Category = ProviderOutage; Requirements = [ "FID-EXC-004"; "FID-CLI-003" ]
        Description = "An outage during the exchange is a typed outcome with no session"
        Pending = Some { State = pendingState; AgeMinutes = 1 }; ExchangeAnswer = "provider_unavailable"
        Steps = [ callback [ "code", "sim-code-0001"; "state", pendingState ] "provider_unavailable" true ] } ]

// ---------------------------------------------------------------------------
// Session and token-provider scenarios (run against the client in WI-0009).

type SessionFixture =
    | NoSession
    | Session of accessExpiresInMinutes: int * refreshExpiresInMinutes: int

/// What the exchange's refresh endpoint answers if it is called.
type RefreshAnswer =
    | RefreshSucceeds
    | RefreshRefused
    | RefreshUnavailable
    | RefreshNotExpected

type SessionEvent =
    | ApplicationReportedUnauthorized
    | SignOut

type SessionScenario =
    { Id: string
      Category: Category
      Requirements: string list
      Description: string
      Session: SessionFixture
      Events: SessionEvent list
      Refresh: RefreshAnswer
      /// `token`, `none`, `expired`, `revoked` or `provider_unavailable`
      /// (EXCHANGE-PROTOCOL.md section 6).
      ExpectToken: string
      ExpectState: string }

let sessionScenarios: SessionScenario list =
    [ { Id = "token-current"; Category = Supporting; Requirements = [ "FID-CLI-001" ]
        Description = "A valid access token is handed to Arca without refreshing"
        Session = Session(120, 100000); Events = []; Refresh = RefreshNotExpected; ExpectToken = "token"; ExpectState = "signed_in" }
      { Id = "token-near-expiry-refreshes"; Category = ExpiredSession; Requirements = [ "FID-CLI-001" ]
        Description = "An access token inside the five-minute margin is refreshed first"
        Session = Session(3, 100000); Events = []; Refresh = RefreshSucceeds; ExpectToken = "token"; ExpectState = "signed_in" }
      { Id = "expired-session-refreshes"; Category = ExpiredSession; Requirements = [ "FID-CLI-003" ]
        Description = "An expired access token is refreshed"
        Session = Session(-30, 100000); Events = []; Refresh = RefreshSucceeds; ExpectToken = "token"; ExpectState = "signed_in" }
      { Id = "expired-refresh-token"; Category = ExpiredSession; Requirements = [ "FID-CLI-003" ]
        Description = "An expired access token whose refresh token has also expired yields expired, without calling the exchange"
        Session = Session(-30, -1); Events = []; Refresh = RefreshNotExpected; ExpectToken = "expired"; ExpectState = "expired" }
      { Id = "expired-session-outage"; Category = ProviderOutage; Requirements = [ "FID-EXC-004"; "FID-CLI-003"; "FID-REL-010" ]
        Description = "An expired access token that cannot be refreshed during an outage is a transient provider failure, and the session is kept"
        Session = Session(-30, 100000); Events = []; Refresh = RefreshUnavailable; ExpectToken = "provider_unavailable"; ExpectState = "provider_unavailable" }
      { Id = "revoked-refresh"; Category = RevokedIdentity; Requirements = [ "FID-TB-005"; "FID-CLI-003" ]
        Description = "A refresh refused before the refresh token's expiry means the grant was revoked"
        Session = Session(-30, 100000); Events = []; Refresh = RefreshRefused; ExpectToken = "revoked"; ExpectState = "revoked" }
      { Id = "revoked-identity-reported"; Category = RevokedIdentity; Requirements = [ "FID-TB-005"; "FID-CLI-003"; "FID-SES-005" ]
        Description = "An application reporting a 401 for the token makes one refresh attempt; a refused refresh grant revokes the session"
        Session = Session(120, 100000); Events = [ ApplicationReportedUnauthorized ]; Refresh = RefreshRefused; ExpectToken = "revoked"; ExpectState = "revoked" }
      { Id = "unauthorized-refreshes"; Category = RevokedIdentity; Requirements = [ "FID-SES-005" ]
        Description = "A 401 for a token whose refresh grant is still valid yields a new token and the session continues"
        Session = Session(120, 100000); Events = [ ApplicationReportedUnauthorized ]; Refresh = RefreshSucceeds; ExpectToken = "token"; ExpectState = "signed_in" }
      { Id = "unauthorized-outage"; Category = ProviderOutage; Requirements = [ "FID-SES-005"; "FID-REL-010" ]
        Description = "A 401 during an outage keeps the session but never hands out the rejected token: provider_unavailable until a refresh succeeds"
        Session = Session(120, 100000); Events = [ ApplicationReportedUnauthorized ]; Refresh = RefreshUnavailable; ExpectToken = "provider_unavailable"; ExpectState = "provider_unavailable" }
      { Id = "signed-out"; Category = Supporting; Requirements = [ "FID-CLI-003" ]
        Description = "With no session the token provider yields none"
        Session = NoSession; Events = []; Refresh = RefreshNotExpected; ExpectToken = "none"; ExpectState = "signed_out" }
      { Id = "sign-out-clears"; Category = Supporting; Requirements = [ "FID-TB-005"; "FID-CLI-002" ]
        Description = "Signing out clears the session; the token provider yields none"
        Session = Session(120, 100000); Events = [ SignOut ]; Refresh = RefreshNotExpected; ExpectToken = "none"; ExpectState = "signed_out" } ]
