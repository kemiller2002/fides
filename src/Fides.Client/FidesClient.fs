namespace Fides.Client

open System
open System.Threading.Tasks
open Fides

/// One browser store (session storage or local storage), as the host
/// provides it. Implementations must not throw.
type Storage =
    { Read: string -> Async<string option>
      Write: string -> string -> Async<unit>
      Remove: string -> Async<unit> }

/// What the host (a Limen kernel, or JavaScript interop) provides. The client
/// itself touches no browser API.
type ClientPorts =
    { /// POSTs a JSON body to the exchange path (`/v1/token` and so on) with
      /// `Content-Type: application/json`. Must not throw: a failure is `Failed`.
      PostToExchange: string -> string -> Async<HttpOutcome>
      /// This tab's session storage.
      TabStorage: Storage
      /// Local storage, shared by the origin's tabs.
      DeviceStorage: Storage
      /// Sends the browser to a URL (the provider's authorize page).
      Navigate: string -> Async<unit>
      /// Replaces the address bar's URL without navigating (removes `code` and `state`).
      ReplaceAddress: string -> Async<unit>
      /// Tells the origin's other tabs something; never carries a token.
      Broadcast: string -> unit
      Now: unit -> DateTimeOffset
      /// Cryptographically secure random bytes (`crypto.getRandomValues`).
      RandomBytes: int -> byte array }

/// How sign-out ended. Local state is cleared whatever the result.
type SignOutResult =
    | RevokedAtProvider
    | RevocationFailed of reason: string
    | NothingToRevoke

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
      /// Handles a message another tab broadcast.
      Receive: string -> Async<unit> }

module FidesClient =
    let private pendingKey (configuration: ClientConfiguration) = $"fides.{configuration.Application}.pending"
    let private sessionKey (configuration: ClientConfiguration) = $"fides.{configuration.Application}.session"

    /// The cross-tab messages. They carry no token, only what happened.
    let message (configuration: ClientConfiguration) (event: string) = $"fides:{configuration.Application}:{event}"

    let create (configuration: ClientConfiguration) (catalog: ProviderCatalog) (ports: ClientPorts) : FidesClient =
        let mutable session: Session option = None
        let mutable state = SignedOut
        let mutable refreshing: Task<Result<AccessToken, TokenUnavailable>> option = None
        let refreshGate = obj ()

        let key = sessionKey configuration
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
            }

        let save (next: Session) =
            async {
                session <- Some next
                state <- SignedIn next.Identity
                do! clearStores ()

                match storeFor next.Retention with
                | Some store -> do! store.Write key (Codec.encodeSession next)
                | None -> ()
            }

        let forget (next: SessionState) =
            async {
                session <- None
                state <- next
                do! clearStores ()
            }

        let readStored () =
            async {
                let! inTab = ports.TabStorage.Read key
                let! onDevice = ports.DeviceStorage.Read key
                return [ inTab; onDevice ] |> List.choose id |> List.tryPick Codec.decodeSession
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

        let refresh (current: Session) =
            async {
                do! persistMark ()
                let request = Protocol.encodeRefreshRequest { Application = configuration.Application; RefreshToken = Secret.reveal current.Grant.RefreshToken }
                let requestedAt = ports.Now()
                let! outcome = ports.PostToExchange Protocol.RefreshPath request

                match Tokens.refreshed requestedAt current outcome with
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
                            session <- Some other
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
                | Tokens.Unreachable reason ->
                    // A 401 that joined this refresh while it ran marked the
                    // session too; keep that mark across a reload.
                    do! persistMark ()
                    state <- ProviderUnavailable
                    return Error(TokenUnavailable.ProviderFailed reason)
            }

        // At most one refresh at a time, even across threads: the first caller
        // claims it under the lock and runs it outside the lock; everyone else
        // awaits the same result.
        let refreshOnce (current: Session) =
            async {
                let claim =
                    lock refreshGate (fun () ->
                        match refreshing with
                        | Some running -> Choice2Of2 running
                        | None ->
                            let completion = TaskCompletionSource<Result<AccessToken, TokenUnavailable>>()
                            refreshing <- Some completion.Task
                            Choice1Of2 completion)

                match claim with
                | Choice2Of2 running -> return! Async.AwaitTask running
                | Choice1Of2 completion ->
                    let! outcome = refresh current |> Async.Catch
                    lock refreshGate (fun () -> refreshing <- None)

                    match outcome with
                    | Choice1Of2 result ->
                        completion.SetResult result
                        return result
                    | Choice2Of2 error ->
                        completion.SetException error
                        return raise error
            }

        let token () =
            async {
                match Tokens.decide (ports.Now()) state session with
                | Tokens.Use token -> return Ok token
                | Tokens.Unavailable TokenUnavailable.Expired when session.IsSome ->
                    do! forget SessionState.Expired
                    return Error TokenUnavailable.Expired
                | Tokens.Unavailable reason -> return Error reason
                | Tokens.Refresh current -> return! refreshOnce current
            }

        let reportUnauthorized () =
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
                    let! outcome = ports.PostToExchange Protocol.TokenPath (Protocol.encodeTokenRequest request)
                    let retention = pending |> Option.map _.Retention |> Option.defaultValue MemoryOnly

                    match SignIn.completed retention requestedAt outcome with
                    | Ok next ->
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
                        session <- Some found
                        state <- SignedIn found.Identity
                    | Some _ -> do! forget SessionState.Expired
                    | None -> ()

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
                    let request =
                        Protocol.encodeRevokeRequest
                            { Application = configuration.Application
                              AccessToken = Secret.reveal previous.Grant.AccessToken
                              // The bound refresh token proves the access token
                              // is this application's (FID-AUZ-009).
                              RefreshToken = Some(Secret.reveal previous.Grant.RefreshToken) }
                    let! outcome = ports.PostToExchange Protocol.RevokePath request

                    match outcome with
                    | Responded { Status = 204 } -> return RevokedAtProvider
                    | Responded response -> return RevocationFailed(Protocol.decodeRefusal response.Body |> Option.map Protocol.code |> Option.defaultValue "unknown")
                    | Failed _ -> return RevocationFailed(Protocol.code Protocol.ProviderUnavailable)
            }

        let receive (text: string) =
            async {
                if text = message configuration "signed_out" then
                    do! forget SignedOut
                elif text = message configuration "revoked" then
                    do! forget SessionState.Revoked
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
          Receive = receive }
