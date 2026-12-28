namespace Fides.Client

open System
open System.Threading.Tasks
open Fides

/// A signed-in (or not) application's handle on Fides.
type FidesClient =
    { /// Starts a sign-in: stores the pending sign-in for this tab and
      /// navigates to the provider. Memory-only retention unless chosen.
      SignIn: Retention -> Async<Result<unit, string>>
      /// Completes the callback from the provider's redirect query.
      CompleteCallback: (string * string) list -> Async<CallbackOutcome>
      /// Restores a stored session on page load.
      Restore: unit -> Async<SessionState>
      State: unit -> SessionState
      /// The token provider Arca consumes (ARCA-AUTH-001).
      TokenProvider: TokenProvider
      /// The application or Arca got a 401 for the token. The client makes one
      /// refresh attempt; only a refused refresh grant ends the session as
      /// `revoked` (FID-SES-005). The rejected token is never handed out again.
      ReportUnauthorized: unit -> Async<unit>
      /// Clears every store, tells other tabs, and revokes at the provider.
      SignOut: unit -> Async<SignOutResult>
      /// Revokes the person's whole grant for the GitHub App (FID-SES-010,
      /// protocol 2.3), then clears stores and tells tabs as `SignOut` does.
      /// It signs the person out of every application sharing the App, so say
      /// so first. `RevocationFailed` means the revocation was not confirmed.
      SignOutEverywhere: unit -> Async<SignOutResult>
      /// Handles a message another tab broadcast.
      Receive: string -> Async<unit>
      /// The person's organizations and the one they act in, as the exchange
      /// last stated them; `None` for an application with no tenants. A view
      /// to read, never an authority (FID-ORG-002).
      Tenancy: unit -> TenantView option
      /// Acts in another organization: the exchange derives the person's
      /// memberships again and refuses an organization they do not belong to.
      /// Whatever the answer, the organization being left is cleared first and
      /// the change handlers are told (FID-ORG-003).
      SwitchOrganization: OrganizationKey -> Async<SwitchResult>
      /// Registers a handler told the active organization (`None` when there
      /// is none) whenever it changes: a switch, a refresh that ended a
      /// membership, or sign-out. Applications drop organization-scoped data
      /// and views in it (FID-ORG-003).
      OnOrganizationChanged: (OrganizationKey option -> unit) -> unit }

module FidesClient =
    let private pendingKey (configuration: ClientConfiguration) = $"fides.{configuration.Application}.pending"
    let private sessionKey (configuration: ClientConfiguration) = $"fides.{configuration.Application}.session"

    /// The cross-tab messages. They carry no token, only what happened.
    let message (configuration: ClientConfiguration) (event: string) = $"fides:{configuration.Application}:{event}"

    /// A client on the given wire version that applies the application's own
    /// session limits and serializes refresh across tabs (FID-SES-001..003).
    ///
    /// Under `Wire2` a session kept in memory is as under `Wire1` (its refresh
    /// token in memory, nothing in a cookie); a session kept in tab or device
    /// storage holds no refresh token at all, because the exchange keeps it in
    /// a cookie page script cannot read. The host's `PostToExchange` must send
    /// credentials (`fetch(..., { credentials: "include" })`) on `/v2` paths.
    let createOn (wire: WireVersion) (policy: SessionPolicy) (configuration: ClientConfiguration) (catalog: ProviderCatalog) (ports: ClientPorts) : FidesClient =
        let v2 = (wire = Wire2)
        let tokenPath = if v2 then Protocol.V2.TokenPath else Protocol.TokenPath
        let refreshPath = if v2 then Protocol.V2.RefreshPath else Protocol.RefreshPath
        let revokePath = if v2 then Protocol.V2.RevokePath else Protocol.RevokePath
        let revokeGrantPath = if v2 then Protocol.V2.RevokeGrantPath else Protocol.RevokeGrantPath
        let switchPath = if v2 then Protocol.V2.SwitchPath else Protocol.SwitchPath
        // Whether the session's refresh token is in the cookie, not in this client.
        let cookieHeld (current: Session) = v2 && current.Retention <> MemoryOnly

        let cookieRetention =
            function
            | MemoryOnly -> Protocol.CookieRetention.Memory
            | SessionScoped -> Protocol.CookieRetention.Session
            | Persistent _ -> Protocol.CookieRetention.Persistent

        let mutable session: Session option = None
        // The last token request this tab made (FID-SES-002); the stores hold
        // the same instant for stored retention, so sibling tabs share it.
        let mutable lastActivity: DateTimeOffset option = None
        let mutable state = SignedOut
        // Counts the sessions this client has ended or signed in to, so that a
        // refresh can tell whether its session is still the client's. The
        // refresh token cannot: under `/v2` every session holds the same marker.
        let mutable era = 0
        let refreshGate = obj ()
        let mutable changeHandlers: (OrganizationKey option -> unit) list = []

        // Every change of the session goes through here, so a change of the
        // active organization is announced exactly once, whichever path made
        // it (FID-ORG-003). A handler that throws does not break the client.
        let setSession (next: Session option) =
            let before = Organizations.active session
            session <- next
            let after = Organizations.active session

            if after <> before then
                for handler in changeHandlers do
                    try handler after with _ -> ()

        let key = sessionKey configuration
        let activityKey = $"fides.{configuration.Application}.activity"
        // The refresh lock lives in the shared store whatever the retention
        // mode; it holds an owner and a lease end, never a token.
        let lockKey = $"fides.{configuration.Application}.refresh-lock"
        let broadcast event = ports.Broadcast(message configuration event)

        let storeFor =
            function
            | MemoryOnly -> None
            | SessionScoped -> Some ports.TabStorage
            | Persistent _ -> Some ports.DeviceStorage

        let clearStores () =
            async {
                do! ports.TabStorage.Remove key
                do! ports.DeviceStorage.Remove key
                do! ports.TabStorage.Remove activityKey
                do! ports.DeviceStorage.Remove activityKey
            }

        // A token request is activity; recorded only when an idle timeout is
        // set, so the default policy writes nothing extra.
        let recordActivity (current: Session) =
            async {
                if policy.IdleTimeout.IsSome then
                    let at = ports.Now()
                    lastActivity <- Some at

                    match storeFor current.Retention with
                    | Some store -> do! store.Write activityKey (Protocol.formatInstant at)
                    | None -> ()
            }

        let save (next: Session) =
            async {
                setSession (Some next)
                state <- SignedIn next.Identity
                do! clearStores ()

                match storeFor next.Retention with
                | Some store -> do! store.Write key (Codec.encodeSession next)
                | None -> ()

                lastActivity <- None
                do! recordActivity next
            }

        let forget (next: SessionState) =
            async {
                era <- era + 1
                setSession None
                lastActivity <- None
                state <- next
                do! clearStores ()
            }

        let readStored () =
            async {
                let! inTab = ports.TabStorage.Read key
                let! onDevice = ports.DeviceStorage.Read key
                // A stored session that still holds a real refresh token in storage
                // is from a `/v1` client: not migrated, so a `/v2` client never
                // reads it and the person signs in again (DF-FIDES-2026-0019).
                let current (found: Session) = not v2 || found.Retention = MemoryOnly || Protocol.isCookieMarker found.Grant.RefreshToken

                return [ inTab; onDevice ] |> List.choose id |> List.choose Codec.decodeSession |> List.tryFind current
            }

        // Under `/v2`, removes a stored `/v1` session (it holds a real refresh
        // token where page script can read it); nothing is migrated.
        let discardLegacy () =
            async {
                if v2 then
                    let! inTab = ports.TabStorage.Read key
                    let! onDevice = ports.DeviceStorage.Read key
                    let stored = [ inTab; onDevice ] |> List.choose id |> List.choose Codec.decodeSession

                    if stored |> List.exists (fun found -> found.Retention <> MemoryOnly && not (Protocol.isCookieMarker found.Grant.RefreshToken)) then
                        do! clearStores ()
            }

        // Whether the session may continue by the application's own limits,
        // judged on this client's clock from the sign-in time and the later of
        // this tab's and the store's last activity (FID-SES-001, FID-SES-002).
        let verdictFor (current: Session) (activity: DateTimeOffset option) =
            async {
                let! stored =
                    match storeFor current.Retention with
                    | Some store -> async { return! store.Read activityKey }
                    | None -> async { return None }

                let known = [ activity; stored |> Option.bind Protocol.parseInstant ] |> List.choose id |> List.sortDescending |> List.tryHead
                return Lifecycle.verdict policy (ports.Now()) current.Identity.AuthenticatedAt known
            }

        // Writes a 401's expiry mark through to the store (WI-0050). Called only
        // by the caller holding the refresh claim, so no refresh in this tab
        // saves concurrently; the store is written only while it still holds
        // the marked grant unmarked (`Tokens.markToPersist`).
        let persistMark () =
            async {
                let marked = lock refreshGate (fun () -> session)
                let! stored = readStored ()

                match Tokens.markToPersist marked stored with
                | Some next ->
                    match storeFor next.Retention with
                    | Some store -> do! store.Write key (Codec.encodeSession next)
                    | None -> ()
                | None -> ()
            }

        // What a caller gets whose refresh was for a session that has ended
        // meanwhile: the token of the session the client holds now, if any.
        let overtaken () =
            match Tokens.decide (ports.Now()) state session with
            | Tokens.Use token -> Ok token
            | Tokens.Unavailable reason -> Error reason
            | Tokens.Refresh _ -> Error(TokenUnavailable.ProviderFailed(Protocol.code Protocol.ProviderUnavailable))

        // Revokes the grant a refresh brought for a session that has ended:
        // sign-out could revoke only the one before it. A grant whose refresh
        // token is in the cookie is left alone once there is a newer sign-in,
        // because revoking it would delete the cookie that one depends on.
        let discard (late: Session) =
            async {
                if not (cookieHeld late && session.IsSome) then
                    let body =
                        if v2 then SignOutFlow.requestV2 configuration late late.Grant.AccessToken
                        else SignOutFlow.request configuration late.Grant late.Grant.AccessToken

                    let! _ = ports.PostToExchange revokePath body
                    ()
            }

        // The exchange call itself, made only by the tab holding the refresh lock.
        let exchangeRefresh (started: int) (current: Session) =
            async {
                do! persistMark ()
                let refresh: Protocol.RefreshRequest =
                    { Application = configuration.Application
                      RefreshToken = Secret.reveal current.Grant.RefreshToken
                      // The exchange verifies this; it is never taken as given.
                      Tenant = current.Tenancy |> Option.bind Tenancy.presented }

                let request = if cookieHeld current then Protocol.encodeRefreshRequestCookie refresh else Protocol.encodeRefreshRequest refresh
                let requestedAt = ports.Now()
                let! outcome = ports.PostToExchange refreshPath request
                let read = if v2 then Tokens.refreshedV2 else Tokens.refreshed

                match read requestedAt current outcome with
                | result when era <> started ->
                    // Signed out, here or in another tab, or signed in anew
                    // while the exchange answered: nothing of the answer is kept.
                    match result with
                    | Tokens.Renewed late -> do! discard late
                    | _ -> ()

                    return overtaken ()
                | Tokens.Renewed next ->
                    do! save next
                    return Ok next.Grant.AccessToken
                | Tokens.Rejected ->
                    // Refresh tokens are single use: another tab may already have
                    // rotated this one and stored the result.
                    let! stored = readStored ()

                    match stored with
                    | Some other when other.Grant.RefreshToken <> current.Grant.RefreshToken ->
                        match Tokens.decide (ports.Now()) (SignedIn other.Identity) (Some other) with
                        | Tokens.Use token ->
                            setSession (Some other)
                            state <- SignedIn other.Identity
                            return Ok token
                        | _ ->
                            do! forget SessionState.Revoked
                            broadcast "revoked"
                            return Error TokenUnavailable.Revoked
                    | _ ->
                        do! forget SessionState.Revoked
                        broadcast "revoked"
                        return Error TokenUnavailable.Revoked
                | Tokens.Lapsed ->
                    // The cookie is gone or does not open: the session ends as
                    // expired, unless a sibling tab already refreshed it.
                    let! stored = readStored ()

                    match stored with
                    | Some other when other.Grant.RefreshToken <> current.Grant.RefreshToken ->
                        match Tokens.decide (ports.Now()) (SignedIn other.Identity) (Some other) with
                        | Tokens.Use token ->
                            setSession (Some other)
                            state <- SignedIn other.Identity
                            return Ok token
                        | _ ->
                            do! forget SessionState.Expired
                            broadcast "signed_out"
                            return Error TokenUnavailable.Expired
                    | _ ->
                        do! forget SessionState.Expired
                        broadcast "signed_out"
                        return Error TokenUnavailable.Expired
                | Tokens.Unreachable reason ->
                    // A 401 that joined this refresh while it ran marked the
                    // session too; keep that mark across a reload.
                    do! persistMark ()
                    state <- ProviderUnavailable
                    return Error(TokenUnavailable.ProviderFailed reason)
            }

        // The refresh, with the lock held. A sibling tab may have rotated the
        // grant while this tab waited: its stored session is used, so two tabs
        // needing a refresh at once make one exchange call (FID-SES-003). The
        // sibling's session must itself be within the application's limits;
        // this token request counts as its activity.
        let refreshLocked (started: int) (current: Session) =
            async {
                let! stored = readStored ()
                let now = ports.Now()

                let sibling =
                    match stored with
                    | Some other when other.Grant.RefreshToken <> current.Grant.RefreshToken ->
                        match Tokens.decide now (SignedIn other.Identity) (Some other) with
                        | Tokens.Use token when Lifecycle.verdict policy now other.Identity.AuthenticatedAt (Some now) = Active -> Some(other, token)
                        | _ -> None
                    | _ -> None

                match sibling with
                | Some(other, token) ->
                    setSession (Some other)
                    state <- SignedIn other.Identity
                    return Ok token
                | None -> return! exchangeRefresh started current
            }

        let refresh (current: Session) =
            async {
                let started = era

                match! CrossTab.acquire ports policy.RefreshLock lockKey with
                | None ->
                    // Never present a refresh token without the lock; the
                    // session is kept and the caller may retry.
                    return Error(TokenUnavailable.ProviderFailed "refresh_lock_unavailable")
                | Some owner ->
                    // A session that ended while this tab waited is not refreshed.
                    let! outcome = (if era = started then refreshLocked started current else async { return overtaken () }) |> Async.Catch
                    do! CrossTab.release ports lockKey owner

                    match outcome with
                    | Choice1Of2 result -> return result
                    | Choice2Of2 error -> return raise error
            }

        // At most one refresh at a time, even across threads.
        let flight = SingleFlight.create<Result<AccessToken, TokenUnavailable>> ()
        let refreshOnce (current: Session) = flight (refresh current)

        let token () =
            async {
                let current = session

                // Past the application's own limits the session ends as
                // `expired` and no refresh is attempted (FID-SES-001/002).
                let! verdict =
                    match current with
                    | Some found -> verdictFor found lastActivity
                    | None -> async { return Active }

                match verdict with
                | LifetimeEnded
                | IdleEnded ->
                    do! forget SessionState.Expired
                    return Error TokenUnavailable.Expired
                | Active ->
                    match current with
                    | Some found -> do! recordActivity found
                    | None -> ()

                    match Tokens.decide (ports.Now()) state session with
                    | Tokens.Use token -> return Ok token
                    | Tokens.Unavailable TokenUnavailable.Expired when session.IsSome ->
                        do! forget SessionState.Expired
                        return Error TokenUnavailable.Expired
                    | Tokens.Unavailable reason -> return Error reason
                    | Tokens.Refresh found -> return! refreshOnce found
            }

        let unauthorizedWithin () =
            async {
                // Read and mark the session under the refresh gate, so a refresh
                // that completes concurrently is never overwritten by the older
                // grant (whose refresh token the provider may have rotated).
                let decision =
                    lock refreshGate (fun () ->
                        let decision = Tokens.afterUnauthorized (ports.Now()) session

                        match decision with
                        | Tokens.Refresh current -> session <- Some current
                        | _ -> ()

                        decision)

                match decision with
                | Tokens.Refresh current ->
                    // The rejected token is never handed out again; the refresh
                    // decides whether the session continues.
                    let! _ = refreshOnce current
                    ()
                | Tokens.Unavailable TokenUnavailable.Expired -> do! forget SessionState.Expired
                | Tokens.Unavailable _
                | Tokens.Use _ -> ()
            }

        let reportUnauthorized () =
            async {
                let! verdict =
                    match session with
                    | Some found -> verdictFor found lastActivity
                    | None -> async { return Active }

                // A session past the application's limits is not refreshed.
                match verdict with
                | Active -> do! unauthorizedWithin ()
                | LifetimeEnded
                | IdleEnded -> do! forget SessionState.Expired
            }

        let signIn (retention: Retention) =
            async {
                match ProviderCatalog.tryFind configuration.Provider catalog with
                | None -> return Error "the configured provider is not available"
                | Some provider ->
                    let pending, url = SignIn.start configuration provider retention (ports.RandomBytes 64) (ports.Now())
                    do! ports.TabStorage.Write (pendingKey configuration) (Codec.encodePending pending)
                    // A signed-in person signing in again stays signed in until
                    // the new sign-in completes (FID-IDN-009).
                    if session.IsNone then state <- SigningIn
                    do! ports.Navigate url
                    return Ok()
            }

        let completeCallback (query: (string * string) list) =
            async {
                let pendingKey = pendingKey configuration
                let! stored = ports.TabStorage.Read pendingKey
                // Consumed whatever happens next: a callback is never replayable.
                do! ports.TabStorage.Remove pendingKey
                // The code and state leave the address bar before anything else.
                do! ports.ReplaceAddress configuration.RedirectUri
                let pending = stored |> Option.bind Codec.decodePending
                let previous = if session.IsSome then state else SignedOut

                match SignIn.callback configuration pending query (ports.Now()) with
                | SignIn.Refuse outcome ->
                    state <- previous
                    return outcome
                | SignIn.Exchange request ->
                    if session.IsNone then state <- SigningIn
                    let requestedAt = ports.Now()
                    let retention = pending |> Option.map _.Retention |> Option.defaultValue MemoryOnly

                    let body =
                        if v2 then Protocol.encodeTokenRequestV2 (cookieRetention retention) request else Protocol.encodeTokenRequest request

                    let! outcome = ports.PostToExchange tokenPath body

                    match (if v2 then SignIn.completedV2 else SignIn.completed) retention requestedAt outcome with
                    | Ok next ->
                        era <- era + 1
                        do! save next
                        broadcast "signed_in"
                        return CompletedSignIn next.Identity
                    | Error refusal ->
                        // A failed sign-in leaves an existing session and its
                        // state unchanged (FID-IDN-009); only a person with no
                        // session is told the provider is unavailable.
                        state <- (if refusal = Protocol.ProviderUnavailable && session.IsNone then ProviderUnavailable else previous)
                        return ExchangeRefused refusal
            }

        let restore () =
            async {
                match session with
                | Some _ -> return state
                | None ->
                    let! stored = readStored ()

                    match stored with
                    | Some found when found.Grant.RefreshTokenExpiresAt > ports.Now() ->
                        // The stored activity decides idleness; none stored
                        // falls back to the sign-in time.
                        let! verdict = verdictFor found None

                        if verdict = Active then
                            setSession (Some found)
                            state <- SignedIn found.Identity
                        else
                            do! forget SessionState.Expired
                    | Some _ -> do! forget SessionState.Expired
                    | None -> do! discardLegacy ()

                    return state
            }

        let signOut () =
            async {
                let had = session
                do! forget SignedOut
                broadcast "signed_out"

                match had with
                | None -> return NothingToRevoke
                | Some previous ->
                    let body =
                        if v2 then SignOutFlow.requestV2 configuration previous previous.Grant.AccessToken
                        else SignOutFlow.request configuration previous.Grant previous.Grant.AccessToken

                    let! outcome = ports.PostToExchange revokePath body
                    return SignOutFlow.answered outcome
            }

        // Whole-grant revocation (FID-SES-010): needs a live access token, so
        // one is obtained first; local state is cleared whatever happens.
        let signOutEverywhere () =
            async {
                let! live = if session.IsSome then token () else async { return Error TokenUnavailable.NoToken }
                let had = session
                do! forget SignedOut
                broadcast "signed_out"

                match had, live with
                | None, _ -> return NothingToRevoke
                | Some _, Error reason -> return RevocationFailed(TokenUnavailable.code reason)
                | Some previous, Ok access ->
                    let body =
                        if v2 then SignOutFlow.requestV2 configuration previous access else SignOutFlow.request configuration previous.Grant access

                    let! outcome = ports.PostToExchange revokeGrantPath body
                    return SignOutFlow.answered outcome
            }

        let switchOrganization (organization: OrganizationKey) =
            async {
                match session with
                | None -> return NotPermitted
                | Some current ->
                    // Nothing of the organization being left survives the
                    // attempt, whatever its outcome (FID-ORG-003).
                    do! save (Organizations.cleared current)

                    if not (Organizations.isMember current organization) then
                        // Not one of the person's memberships: refused here,
                        // before any request goes anywhere (FID-ORG-007).
                        return NotPermitted
                    else
                        match! token () with
                        | Error reason -> return SwitchFailed(TokenUnavailable.code reason)
                        | Ok access ->
                            // A refresh may have rotated the grant meanwhile.
                            let latest = session |> Option.defaultValue (Organizations.cleared current)
                            let switch = (if v2 then Organizations.requestV2 else Organizations.request) configuration latest access organization
                            let! outcome = ports.PostToExchange switchPath (Protocol.encodeSwitchRequest switch)

                            match Organizations.answered outcome with
                            | Switched view as result ->
                                do! save { latest with Tenancy = Some view }
                                broadcast "organization"
                                return result
                            | result -> return result
            }

        let receive (text: string) =
            async {
                if text = message configuration "signed_out" then
                    do! forget SignedOut
                elif text = message configuration "revoked" then
                    do! forget SessionState.Revoked
                elif text = message configuration "organization" then
                    // Only the tenancy view is taken from the store, and only
                    // for the same person; never a token (FID-ORG-003).
                    let! stored = readStored ()

                    match session, stored with
                    | Some current, Some other when other.Identity.Provider = current.Identity.Provider && other.Identity.Subject = current.Identity.Subject ->
                        setSession (Some { current with Tenancy = other.Tenancy })
                    | _ -> ()
                elif text = message configuration "signed_in" && session.IsNone then
                    // Only a hint: the session is read from the store, never from the message.
                    let! _ = restore ()
                    ()
            }

        { SignIn = signIn
          CompleteCallback = completeCallback
          Restore = restore
          State = fun () -> state
          TokenProvider = token
          ReportUnauthorized = reportUnauthorized
          SignOut = signOut
          SignOutEverywhere = signOutEverywhere
          Receive = receive
          Tenancy = fun () -> session |> Option.bind _.Tenancy
          SwitchOrganization = switchOrganization
          OnOrganizationChanged = fun handler -> changeHandlers <- changeHandlers @ [ handler ] }

    /// A `/v1` client that applies the application's own session limits and
    /// serializes refresh across tabs (FID-SES-001..003).
    let createWith (policy: SessionPolicy) (configuration: ClientConfiguration) (catalog: ProviderCatalog) (ports: ClientPorts) : FidesClient =
        createOn Wire1 policy configuration catalog ports

    /// A `/v2` client (protocol 3.0.0): the sealed refresh cookie, with the
    /// application's own session limits.
    let createCookieSession (policy: SessionPolicy) (configuration: ClientConfiguration) (catalog: ProviderCatalog) (ports: ClientPorts) : FidesClient =
        createOn Wire2 policy configuration catalog ports

    /// A client with no limits beyond the provider's own token lifetimes.
    let create (configuration: ClientConfiguration) (catalog: ProviderCatalog) (ports: ClientPorts) : FidesClient =
        createWith SessionPolicy.unlimited configuration catalog ports
