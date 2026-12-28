namespace Fides.Authority

open System
open Fides
open Fides.Effect

/// Central sessions and the GitHub credentials they hold (FID-CEN-005,
/// FID-CEN-006, FID-CEN-008). A session's store key is the digest of its
/// cookie; the cookie itself is never stored.
module Sessions =
    /// The key material one request works with.
    type Keys =
        { Signing: Jose.SigningKeys
          Sealing: CookieSeal.SealingKeys }

    /// Reads the signing and sealing keys. Any key that is missing or
    /// unusable fails the whole read: the authority never signs or seals with
    /// part of its keys.
    let keys (configuration: AuthorityConfiguration) : Effect<Result<Keys, unit>> =
        let rec signing (found: Jose.SigningKey list) (references: SecretReference list) =
            match references with
            | [] -> Done(Ok(List.rev found))
            | reference :: rest ->
                readSecret reference
                |> bind (fun secret ->
                    match secret |> Result.bind (Secret.reveal >> Jose.load) with
                    | Ok key -> signing (key :: found) rest
                    | Error() -> Done(Error()))

        effect {
            let! signing = signing [] configuration.SigningKeys
            let! sealing = readSecret configuration.SealingKey

            return
                match signing, sealing |> Result.bind (Secret.reveal >> CookieSeal.parseKeys) with
                | Ok signing, Ok sealing -> Ok { Signing = signing; Sealing = sealing }
                | _ -> Error()
        }

    let private storeKey (key: string) = "session:" + key

    /// A session that exists and is current. `Stored` is the record as this
    /// request last read or wrote it: a write replaces that and nothing newer.
    type Live =
        { Key: string
          Record: Records.Session
          Stored: string }

    type Lookup =
        | Live of Live
        | NoSession
        /// The store did not answer: nothing protected proceeds.
        | StoreDown

    /// Whether a session is still current at `now`.
    let current (lifetimes: Lifetimes) (now: DateTimeOffset) (session: Records.Session) =
        now < session.EndsAt && now - session.SeenAt < lifetimes.SessionIdle

    /// The session with this key, if it is current. One that has run out is
    /// deleted on sight.
    let load (configuration: AuthorityConfiguration) (now: DateTimeOffset) (key: string) : Effect<Lookup> =
        effect {
            match! store (StoreGet(storeKey key)) with
            | Found value ->
                match Records.decodeSession value with
                | Some session when current configuration.Lifetimes now session -> return Live { Key = key; Record = session; Stored = value }
                | _ ->
                    let! _ = store (StoreDelete(storeKey key))
                    return NoSession
            | StoreFailed -> return StoreDown
            | _ -> return NoSession
        }

    /// The session the request's cookie names.
    let ofRequest (configuration: AuthorityConfiguration) (now: DateTimeOffset) (request: Service.HostRequest) =
        match Web.cookie Web.SessionCookie request with
        | Some value -> load configuration now (Records.digest value)
        | None -> Done NoSession

    /// Writes a session this request read earlier, only if it is still as it
    /// was read. A request does not hold the session while it works. The
    /// person may sign out in between: a session that has ended stays ended
    /// (FID-CEN-010), and the store answers `Missing`. Another request may
    /// renew GitHub's grant in between: that grant is not overwritten with
    /// the spent one (FID-CEN-008), and the store answers `Conflict`.
    let private write (live: Live) (record: Records.Session) : Effect<StoreResult * Live> =
        let value = Records.encodeSession record

        store (StoreReplace(storeKey live.Key, live.Stored, value, record.EndsAt))
        |> map (function
            | Stored -> Stored, { live with Record = record; Stored = value }
            | other -> other, live)

    /// Records that the session was used, at most once a minute. A session
    /// that ended or changed meanwhile is not written: whoever changed it
    /// was using it.
    let touch (now: DateTimeOffset) (live: Live) : Effect<Live> =
        if now - live.Record.SeenAt < TimeSpan.FromMinutes 1. then
            Done live
        else
            write live { live.Record with SeenAt = now } |> map snd

    /// Ends a session. Every credential issued under it stops working: each
    /// one is checked against the session before it is honoured. The answer
    /// says whether the store did it.
    let tryEnding (key: string) = store (StoreDelete(storeKey key)) |> map ((=) Stored)

    /// Ends a session where nobody is told that it ended.
    let ending (key: string) = tryEnding key |> map ignore

    /// Starts a session for a person who has just signed in at GitHub. The
    /// identifier is always new: one that existed before sign-in is never
    /// kept (session fixation).
    let start (configuration: AuthorityConfiguration) (keys: Keys) (now: DateTimeOffset) (identity: Identity) (grant: TokenGrant) : Effect<Result<string * Live, unit>> =
        effect {
            let! random = random 44
            let cookie = Pkce.base64Url random[0..31]
            let key = Records.digest cookie

            let session: Records.Session =
                { Subject = Identity.principal identity |> Option.map Principal.value |> Option.defaultValue ""
                  Login = identity.Login
                  Name = identity.Name |> Option.defaultValue identity.Login
                  AuthenticatedAt = now
                  SeenAt = now
                  EndsAt = now + configuration.Lifetimes.SessionAbsolute
                  Grant = Records.sealGrant keys.Sealing random[32..43] key grant }

            // An identity with no provider-qualified principal starts nothing.
            if session.Subject = "" then
                return Error()
            else
                let value = Records.encodeSession session

                match! store (StoreCreate(storeKey key, value, session.EndsAt)) with
                | Stored -> return Ok(cookie, { Key = key; Record = session; Stored = value })
                | _ -> return Error()
        }

    type GrantOutcome =
        /// GitHub's current grant for the session's person, and the session
        /// as it now stands in the store.
        | Granted of TokenGrant * Live
        /// GitHub no longer honours the grant: the session has been ended.
        | Ended
        /// Another request is renewing the grant: try again shortly.
        | Busy
        /// GitHub or the store did not answer.
        | Down

    /// How close to its expiry a GitHub token is renewed.
    let renewMargin = TimeSpan.FromSeconds 60.

    /// Stores a renewed grant. GitHub has already retired the old one, so a
    /// use recorded meanwhile must not cost the new one: the grant is put on
    /// the session as it now stands. Only the holder of the renewal writes a
    /// grant, and a use is recorded at most once a minute, so one repeat is
    /// the ordinary case; the bound only keeps the loop finite.
    let rec private keep (configuration: AuthorityConfiguration) (now: DateTimeOffset) (attempts: int) (live: Live) (sealedGrant: string) : Effect<StoreResult * Live> =
        effect {
            match! write live { live.Record with Grant = sealedGrant } with
            | Conflict, _ when attempts > 1 ->
                match! load configuration now live.Key with
                | Live current -> return! keep configuration now (attempts - 1) current sealedGrant
                | NoSession -> return Missing, live
                | StoreDown -> return StoreFailed, live
            | written -> return written
        }

    /// The session's GitHub grant, renewed at GitHub when its access token is
    /// about to expire. GitHub's refresh token works once, so one request
    /// renews at a time, from the session as it stands once the request holds
    /// the renewal; a grant GitHub refuses ends the session, which is how a
    /// revoked authorization reaches every application (FID-CEN-010).
    let grant (configuration: AuthorityConfiguration) (keys: Keys) (now: DateTimeOffset) (live: Live) : Effect<GrantOutcome> =
        let fresh (grant: TokenGrant) = grant.AccessTokenExpiresAt - renewMargin > now

        match Records.openGrant keys.Sealing live.Key live.Record.Grant with
        | None -> ending live.Key |> map (fun () -> Ended)
        | Some grant when fresh grant -> Done(Granted(grant, live))
        | Some grant when grant.RefreshTokenExpiresAt <= now -> ending live.Key |> map (fun () -> Ended)
        | Some _ ->
            let lock = "renewing:" + live.Key

            /// Renews the grant of the session just read under the lock.
            let renew (live: Live) (grant: TokenGrant) : Effect<GrantOutcome> =
                effect {
                    match! readSecret configuration.Upstream.ClientSecret with
                    | Error() -> return Down
                    | Ok secret ->
                        let credentials = { ClientId = configuration.Upstream.ClientId; ClientSecret = secret }
                        let! renewed = Provider.refresh configuration.Upstream.Provider credentials grant.RefreshToken
                        let! nonce = random 12

                        match renewed with
                        | Ok renewed ->
                            match! keep configuration now 5 live (Records.sealGrant keys.Sealing nonce live.Key renewed) with
                            | Stored, live -> return Granted(renewed, live)
                            // The session ended while GitHub answered.
                            | Missing, _ -> return Ended
                            | _ -> return Down
                        | Error RefreshRejected
                        | Error TokenRejected ->
                            let! () = ending live.Key
                            return Ended
                        | Error _ -> return Down
                }

            effect {
                match! store (StoreCreate(lock, "1", now + TimeSpan.FromSeconds 15.)) with
                | Stored ->
                    // Another request may have renewed the grant between this
                    // request's read and its lock: the grant read then is spent.
                    let! outcome =
                        effect {
                            match! load configuration now live.Key with
                            | StoreDown -> return Down
                            | NoSession -> return Ended
                            | Live live ->
                                match Records.openGrant keys.Sealing live.Key live.Record.Grant with
                                | Some grant when fresh grant -> return Granted(grant, live)
                                | Some grant -> return! renew live grant
                                | None ->
                                    let! () = ending live.Key
                                    return Ended
                        }

                    let! _ = store (StoreDelete lock)
                    return outcome
                | Conflict -> return Busy
                | _ -> return Down
            }
