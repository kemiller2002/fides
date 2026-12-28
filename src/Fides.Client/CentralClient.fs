namespace Fides.Client

open System
open System.Security.Cryptography
open System.Text
open Fides

/// How an application reaches the central Fides authority (FID-CEN-017):
/// it is a public OpenID Connect client of the authority, and holds only
/// the authority's credentials for this application, never GitHub's.
type CentralConfiguration =
    { /// The authority's issuer: its https origin.
      Authority: string
      /// The application's client id as registered with the authority.
      ClientId: string
      /// The exact redirect URI registered for the application.
      RedirectUri: string }

/// The sign-in client for the central authority. It answers through the same
/// `FidesClient` interface as the exchange client, so an application changes
/// its configuration, not its code.
///
/// The host's `PostToExchange` port must send its body to the authority's
/// origin as `application/x-www-form-urlencoded`: the token endpoint is
/// OAuth's, and takes a form.
///
/// The ID token is read here without verifying its signature: it arrives
/// directly from the token endpoint over TLS, which OpenID Connect Core
/// 3.1.3.7 accepts in place of the signature check, and its issuer, audience,
/// nonce and expiry are checked. Nothing here is an authorization decision:
/// the gateway verifies every access token's signature itself.
module CentralClient =
    /// The content type the host posts with.
    [<Literal>]
    let FormContentType = "application/x-www-form-urlencoded"

    let private form (pairs: (string * string) list) =
        pairs |> List.map (fun (name, value) -> Uri.EscapeDataString name + "=" + Uri.EscapeDataString value) |> String.concat "&"

    let private same (a: string) (b: string) =
        CryptographicOperations.FixedTimeEquals(ReadOnlySpan(Encoding.UTF8.GetBytes a), ReadOnlySpan(Encoding.UTF8.GetBytes b))

    /// A sign-in the application has started and not finished.
    type Pending =
        { State: string
          Nonce: string
          Verifier: CodeVerifier
          CreatedAt: DateTimeOffset
          Retention: Retention }

    /// The authorization request for a sign-in, from 96 random bytes.
    let start (configuration: CentralConfiguration) (retention: Retention) (random: byte array) (now: DateTimeOffset) =
        if random.Length <> 96 then
            invalidArg (nameof random) "sign-in needs exactly 96 random bytes"

        match Pkce.verifierFrom random[32..63] with
        | Error() -> invalidArg (nameof random) "unusable verifier bytes"
        | Ok verifier ->
            let pending = { State = Pkce.base64Url random[0..31]; Nonce = Pkce.base64Url random[64..95]; Verifier = verifier; CreatedAt = now; Retention = retention }

            pending,
            configuration.Authority
            + "/oauth2/authorize?"
            + form
                [ "response_type", "code"
                  "client_id", configuration.ClientId
                  "redirect_uri", configuration.RedirectUri
                  "scope", "openid"
                  "state", pending.State
                  "nonce", pending.Nonce
                  "code_challenge", Pkce.challenge verifier
                  "code_challenge_method", "S256" ]

    let private encodePending (pending: Pending) =
        JsonWrite.render (
            JsonWrite.Object
                [ "state", JsonWrite.String pending.State
                  "nonce", JsonWrite.String pending.Nonce
                  "verifier", JsonWrite.String(Secret.reveal pending.Verifier)
                  "createdAt", JsonWrite.Number(pending.CreatedAt.ToUnixTimeSeconds())
                  "memory", JsonWrite.Bool(pending.Retention = MemoryOnly) ]
        )

    let private decodePending (text: string) =
        text
        |> JsonRead.object (fun root ->
            match
                JsonRead.string "state" root,
                JsonRead.string "nonce" root,
                JsonRead.string "verifier" root |> Option.bind (Pkce.parseVerifier >> Result.toOption),
                JsonRead.int64 "createdAt" root
            with
            | Some state, Some nonce, Some verifier, Some createdAt ->
                Some
                    { State = state
                      Nonce = nonce
                      Verifier = verifier
                      CreatedAt = DateTimeOffset.FromUnixTimeSeconds createdAt
                      Retention = (if JsonRead.bool "memory" root = Some true then MemoryOnly else SessionScoped) }
            | _ -> None)

    let private claimsOf (token: string) =
        match token.Split '.' with
        | [| _; payload; _ |] ->
            try
                let padded = payload.Replace('-', '+').Replace('_', '/')
                Some(Encoding.UTF8.GetString(Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '='))))
            with :? FormatException ->
                None
        | _ -> None

    /// The identity an ID token asserts, if it is this application's, from
    /// this authority, current, and answers this sign-in's nonce.
    let identityOf (configuration: CentralConfiguration) (nonce: string option) (now: DateTimeOffset) (idToken: string) : Identity option =
        claimsOf idToken
        |> Option.bind (
            JsonRead.object (fun claims ->
                let text name = JsonRead.string name claims

                match text "iss", text "aud", text "sub", JsonRead.int64 "exp" claims with
                | Some issuer, Some audience, Some subject, Some expires when
                    issuer = configuration.Authority
                    && audience = configuration.ClientId
                    && now.ToUnixTimeSeconds() < expires
                    && (nonce |> Option.forall (fun expected -> text "nonce" |> Option.exists (same expected)))
                    ->
                    Principal.parse subject
                    |> Option.bind (fun _ ->
                        match subject.Split(':', 2) with
                        | [| provider; id |] ->
                            Some
                                { Provider = ProviderId provider
                                  Subject = id
                                  Login = text "preferred_username" |> Option.defaultValue id
                                  Name = text "name"
                                  AuthenticatedAt = JsonRead.int64 "auth_time" claims |> Option.map DateTimeOffset.FromUnixTimeSeconds }
                        | _ -> None)
                | _ -> None)
        )

    /// How far a browser's clock may differ from the authority's (FID-REL-006).
    /// An ID token lives five minutes, so without it a clock that much ahead
    /// finds every new token already expired.
    let clockTolerance = TimeSpan.FromMinutes 5.

    /// The instant `expires`, an instant on the authority's clock, on this
    /// client's: `now` plus the time left when the ID token was issued.
    let private onThisClock (now: DateTimeOffset) (idToken: string) (expires: int64) =
        match claimsOf idToken |> Option.bind (JsonRead.object (JsonRead.int64 "iat")) with
        | Some issued -> now.AddSeconds(float (expires - issued))
        | None -> DateTimeOffset.FromUnixTimeSeconds expires

    /// The session a token response grants, and its ID token. `now` is when
    /// the response was asked for.
    let private granted (configuration: CentralConfiguration) (nonce: string option) (retention: Retention) (known: Identity option) (now: DateTimeOffset) (body: string) =
        body
        |> JsonRead.object (fun root ->
            match JsonRead.string "access_token" root, JsonRead.string "refresh_token" root, JsonRead.int64 "expires_in" root, JsonRead.int64 "refresh_expires_at" root, JsonRead.string "id_token" root with
            | Some access, Some refresh, Some expiresIn, Some refreshExpires, Some idToken when JsonRead.string "token_type" root = Some "Bearer" ->
                identityOf configuration nonce (now - clockTolerance) idToken
                // A refresh may not change who the session belongs to.
                |> Option.filter (fun identity -> known |> Option.forall (fun known -> known.Provider = identity.Provider && known.Subject = identity.Subject))
                |> Option.map (fun identity ->
                    { Grant =
                        { AccessToken = Secret.create access
                          AccessTokenExpiresAt = now.AddSeconds(float expiresIn)
                          RefreshToken = Secret.create refresh
                          RefreshTokenExpiresAt = onThisClock now idToken refreshExpires }
                      Identity = known |> Option.defaultValue identity
                      Retention = retention
                      Tenancy = None },
                    idToken)
            | _ -> None)

    /// How close to its expiry an access token is renewed. The authority's
    /// access tokens live minutes, so the margin is seconds.
    let renewMargin = TimeSpan.FromSeconds 30.

    let private decide (now: DateTimeOffset) (state: SessionState) (session: Session option) =
        match Tokens.decide now state session with
        | Tokens.Refresh current when current.Grant.AccessTokenExpiresAt - renewMargin > now -> Tokens.Use current.Grant.AccessToken
        | other -> other

    let private errorOf (body: string) = JsonRead.object (JsonRead.string "error") body

    /// A client for an application registered with the central authority.
    let create (configuration: CentralConfiguration) (ports: ClientPorts) : FidesClient =
        let key (name: string) = $"fides.{configuration.ClientId}.central.{name}"
        let message (event: string) = $"fides:{configuration.ClientId}:central:{event}"
        let mutable state = SignedOut
        let mutable session: Session option = None
        let mutable idToken: string option = None

        // A session lives in this tab only: each tab holds its own refresh
        // token, so tabs never race for one, and the central session is what
        // carries sign-in across tabs and restarts.
        let persist (current: Session) (token: string) =
            async {
                if current.Retention <> MemoryOnly then
                    do! ports.TabStorage.Write (key "session") (Codec.encodeSession current)
                    do! ports.TabStorage.Write (key "id") token
            }

        let forget () =
            async {
                session <- None
                idToken <- None
                do! ports.TabStorage.Remove(key "session")
                do! ports.TabStorage.Remove(key "id")
            }

        let adopt (current: Session) (token: string) =
            async {
                session <- Some current
                idToken <- Some token
                state <- SignedIn current.Identity
                do! persist current token
            }

        let renew: Async<Result<AccessToken, TokenUnavailable>> -> Async<Result<AccessToken, TokenUnavailable>> = SingleFlight.create ()

        let revoke (refreshToken: RefreshToken) =
            ports.PostToExchange "/oauth2/revoke" (form [ "client_id", configuration.ClientId; "token", Secret.reveal refreshToken ])

        // Whether the client still holds this session: a sign-out, or a newer
        // sign-in, may have come while its renewal was on its way. Each
        // session's refresh token is its own.
        let holds (current: Session) =
            session |> Option.exists (fun held -> held.Grant.RefreshToken = current.Grant.RefreshToken)

        let refresh (current: Session) =
            renew (
                async {
                    let now = ports.Now()

                    let! outcome =
                        ports.PostToExchange
                            "/oauth2/token"
                            (form [ "grant_type", "refresh_token"; "client_id", configuration.ClientId; "refresh_token", Secret.reveal current.Grant.RefreshToken ])

                    match outcome with
                    | _ when not (holds current) ->
                        // The answer is for a session that has ended: nothing
                        // of it is kept, and the token it brought is revoked.
                        match outcome with
                        | Responded { Status = 200; Body = body } ->
                            match JsonRead.object (JsonRead.string "refresh_token") body with
                            | Some issued ->
                                let! _ = revoke (Secret.create issued)
                                ()
                            | None -> ()
                        | _ -> ()

                        match decide (ports.Now()) state session with
                        | Tokens.Use token -> return Ok token
                        | Tokens.Unavailable reason -> return Error reason
                        | Tokens.Refresh _ -> return Error(TokenUnavailable.ProviderFailed(Protocol.code Protocol.ProviderUnavailable))
                    | Failed _ -> return Error(TokenUnavailable.ProviderFailed(Protocol.code Protocol.ProviderUnavailable))
                    | Responded { Status = 200; Body = body } ->
                        match granted configuration None current.Retention (Some current.Identity) now body with
                        | Some(renewed, token) ->
                            do! adopt renewed token
                            return Ok renewed.Grant.AccessToken
                        | None -> return Error(TokenUnavailable.ProviderFailed(Protocol.code Protocol.ProviderContractViolation))
                    | Responded { Status = 400; Body = body } when errorOf body = Some "invalid_grant" ->
                        // The session ended, or this token was used twice. The
                        // person signs in again; with a live central session
                        // that needs no credential.
                        do! forget ()
                        state <- Expired
                        return Error TokenUnavailable.Expired
                    | Responded _ -> return Error(TokenUnavailable.ProviderFailed(Protocol.code Protocol.ProviderUnavailable))
                }
            )

        let tokenFor (decision: Tokens.Decision) =
            async {
                match decision with
                | Tokens.Use token -> return Ok token
                | Tokens.Unavailable reason -> return Error reason
                | Tokens.Refresh current -> return! refresh current
            }

        let signOut (upstream: bool) =
            async {
                let current, hint = session, idToken
                do! forget ()
                state <- SignedOut
                ports.Broadcast(message "signed_out")

                match current, hint with
                | Some current, Some hint ->
                    // This application's own credentials end first, so they
                    // are gone even if the browser never reaches the authority.
                    let! revoked = revoke current.Grant.RefreshToken

                    do!
                        ports.Navigate(
                            configuration.Authority
                            + "/oauth2/logout?"
                            + form (
                                [ "id_token_hint", hint; "post_logout_redirect_uri", configuration.RedirectUri ]
                                @ (if upstream then [ "fides_revoke", "upstream" ] else [])
                            )
                        )

                    return
                        match revoked with
                        | Responded { Status = 200 } -> RevokedAtProvider
                        | _ -> RevocationFailed(Protocol.code Protocol.ProviderUnavailable)
                | _ -> return NothingToRevoke
            }

        { SignIn =
            fun retention ->
                async {
                    let pending, address = start configuration retention (ports.RandomBytes 96) (ports.Now())
                    do! ports.TabStorage.Write (key "pending") (encodePending pending)
                    state <- SigningIn
                    do! ports.Navigate address
                    return Ok()
                }
          CompleteCallback =
            fun query ->
                async {
                    let parameter name = query |> List.tryFind (fun (found, _) -> found = name) |> Option.map snd
                    let! stored = ports.TabStorage.Read(key "pending")
                    do! ports.TabStorage.Remove(key "pending")
                    let now = ports.Now()

                    let fail outcome =
                        async {
                            state <- SignedOut
                            return outcome
                        }

                    match stored |> Option.bind decodePending, parameter "state" with
                    | None, _
                    | _, None -> return! fail StateInvalid
                    | Some pending, Some returned when not (same pending.State returned) -> return! fail StateInvalid
                    // The response must name this authority (RFC 9207): one
                    // from any other issuer is not ours to redeem.
                    | Some _, Some _ when parameter "iss" <> Some configuration.Authority -> return! fail StateInvalid
                    | Some pending, Some _ when now - pending.CreatedAt > SignIn.pendingLifetime || now < pending.CreatedAt -> return! fail StateExpired
                    | Some pending, Some _ ->
                        match parameter "error", parameter "code" with
                        | Some _, _
                        | None, None -> return! fail ProviderDenied
                        | None, Some code ->
                            let! outcome =
                                ports.PostToExchange
                                    "/oauth2/token"
                                    (form
                                        [ "grant_type", "authorization_code"
                                          "client_id", configuration.ClientId
                                          "redirect_uri", configuration.RedirectUri
                                          "code", code
                                          "code_verifier", Secret.reveal pending.Verifier ])

                            match outcome with
                            | Failed _ -> return! fail (ExchangeRefused Protocol.ProviderUnavailable)
                            | Responded { Status = 200; Body = body } ->
                                match granted configuration (Some pending.Nonce) pending.Retention None now body with
                                | Some(granted, token) ->
                                    do! adopt granted token
                                    do! ports.ReplaceAddress configuration.RedirectUri
                                    return CompletedSignIn granted.Identity
                                | None -> return! fail (ExchangeRefused Protocol.ProviderContractViolation)
                            | Responded { Status = 400 } -> return! fail (ExchangeRefused Protocol.CodeRejected)
                            | Responded { Status = 401 } -> return! fail (ExchangeRefused Protocol.UnknownApplication)
                            | Responded _ -> return! fail (ExchangeRefused Protocol.ProviderUnavailable)
                }
          Restore =
            fun () ->
                async {
                    let! stored = ports.TabStorage.Read(key "session")
                    let! token = ports.TabStorage.Read(key "id")

                    match stored |> Option.bind Codec.decodeSession, token with
                    | Some found, Some token when found.Grant.RefreshTokenExpiresAt > ports.Now() ->
                        session <- Some found
                        idToken <- Some token
                        state <- SignedIn found.Identity
                    | Some _, _ ->
                        do! forget ()
                        state <- Expired
                    | None, _ -> ()

                    return state
                }
          State = fun () -> state
          TokenProvider = fun () -> tokenFor (decide (ports.Now()) state session)
          ReportUnauthorized =
            fun () ->
                async {
                    // The gateway refused the token: renew it, and if the
                    // session has ended the renewal says so.
                    let! _ = tokenFor (Tokens.afterUnauthorized (ports.Now()) session)
                    return ()
                }
          // Signing out ends the central session this application signed in
          // with: on a shared computer a sign-out that the next click silently
          // undoes would be a trap. If the browser holds another person's
          // session by now, the authority asks them first (FID-CEN-023). The
          // result comes before that, and says nothing about it.
          SignOut = fun () -> signOut false
          // And also withdraws the person's authorization of the GitHub App.
          SignOutEverywhere = fun () -> signOut true
          Receive =
            fun received ->
                async {
                    if received = message "signed_out" then
                        do! forget ()
                        state <- SignedOut
                }
          Tenancy = fun () -> None
          SwitchOrganization = fun _ -> async { return NotPermitted }
          OnOrganizationChanged = ignore }
