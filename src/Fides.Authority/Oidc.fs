namespace Fides.Authority

open System
open Fides
open Fides.Effect
open Fides.Service

/// The OpenID Connect provider (FID-CEN-002 to FID-CEN-007, FID-CEN-009):
/// authorization code flow with PKCE for public clients, one upstream
/// callback, refresh-token rotation, revocation and logout.
module Oidc =
    type Answer = Effect<HostResponse * AuditRecord>

    let private answer response audit : Answer = Done(response, audit)

    let private token (bytes: byte array) = Pkce.base64Url bytes

    /// OpenID Provider metadata (OpenID Connect Discovery 1.0).
    let discovery (configuration: AuthorityConfiguration) =
        let at (path: string) = JsonWrite.String(configuration.Issuer + path)
        let list (values: string list) = JsonWrite.Array(values |> List.map JsonWrite.String)

        JsonWrite.Object
            [ "issuer", JsonWrite.String configuration.Issuer
              "authorization_endpoint", at "/oauth2/authorize"
              "token_endpoint", at "/oauth2/token"
              "userinfo_endpoint", at "/oauth2/userinfo"
              "jwks_uri", at "/oauth2/jwks"
              "revocation_endpoint", at "/oauth2/revoke"
              "end_session_endpoint", at "/oauth2/logout"
              "response_types_supported", list [ "code" ]
              "response_modes_supported", list [ "query" ]
              "grant_types_supported", list [ "authorization_code"; "refresh_token" ]
              "subject_types_supported", list [ "public" ]
              "id_token_signing_alg_values_supported", list [ Jose.Algorithm ]
              "scopes_supported", list [ "openid" ]
              "token_endpoint_auth_methods_supported", list [ "none" ]
              "code_challenge_methods_supported", list [ "S256" ]
              "claims_supported", list [ "sub"; "iss"; "aud"; "exp"; "iat"; "auth_time"; "nonce"; "sid"; "preferred_username"; "name" ]
              "authorization_response_iss_parameter_supported", JsonWrite.Bool true ]

    let private wellFormed (maximum: int) (value: string) =
        value.Length <= maximum && value |> Seq.forall (fun c -> c >= ' ' && c <= '~')

    /// Sends the browser back to the application with an authorization
    /// response; `iss` names this authority (RFC 9207).
    let private back (configuration: AuthorityConfiguration) (redirectUri: string) (state: string) (headers: (string * string) list) (parameters: (string * string) list) =
        Web.redirect headers (Web.withQuery redirectUri (parameters @ [ if state <> "" then "state", state ] @ [ "iss", configuration.Issuer ]))

    let private issueCode (configuration: AuthorityConfiguration) (now: DateTimeOffset) (headers: (string * string) list) (code: Records.Code) (state: string) (subject: string) : Answer =
        effect {
            let! random = random 32
            let value = token random

            match! store (StoreCreate("code:" + Records.digest value, Records.encodeCode code, now + configuration.Lifetimes.AuthorizationCode)) with
            | Stored ->
                return
                    back configuration code.RedirectUri state headers [ "code", value ],
                    Web.audit "authorize" (Some code.ClientId) (Some subject) "code_issued"
            | _ ->
                return
                    back configuration code.RedirectUri state headers [ "error", "temporarily_unavailable" ],
                    Web.audit "authorize" (Some code.ClientId) (Some subject) "store_unavailable"
        }

    /// `GET /oauth2/authorize`. Nothing is sent to an address until the
    /// client and its exact redirect URI are known to be registered.
    let authorize (configuration: AuthorityConfiguration) (request: HostRequest) (query: string) : Answer =
        let refuse (code: string) =
            answer (Web.page 400 [] "Sign-in could not start" "This sign-in link is not valid. Return to the application and try again.") (Web.audit "authorize" None None code)

        match Web.pairs query with
        | None -> refuse "invalid_request"
        | Some parameters ->
            let get (name: string) = parameters.TryFind name |> Option.defaultValue ""

            match configuration.Clients.TryFind(get "client_id") with
            | None -> refuse "client_unknown"
            | Some client when not (List.contains (get "redirect_uri") client.RedirectUris) -> refuse "redirect_uri_mismatch"
            | Some client ->
                let state = get "state"
                let redirectUri = get "redirect_uri"

                let fail (code: string) =
                    // The state is echoed only when it is plain printable text.
                    let state = if wellFormed 512 state then state else ""
                    answer (back configuration redirectUri state [] [ "error", code ]) (Web.audit "authorize" (Some client.ClientId) None code)

                let scopes = (get "scope").Split(' ', StringSplitOptions.RemoveEmptyEntries) |> Array.toList
                let challenge = get "code_challenge"
                let prompt = get "prompt"

                if not (wellFormed 512 state) || not (wellFormed 512 (get "nonce")) then
                    fail "invalid_request"
                elif get "response_type" <> "code" then
                    fail "unsupported_response_type"
                elif parameters.ContainsKey "request" || parameters.ContainsKey "request_uri" then
                    fail "request_not_supported"
                elif not (List.contains "openid" scopes) || scopes |> List.exists (fun scope -> scope <> "openid") then
                    fail "invalid_scope"
                // PKCE is required, and only S256: `plain` or no challenge is a downgrade.
                elif get "code_challenge_method" <> "S256" || challenge.Length <> 43 || not (challenge |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '-' || c = '_')) then
                    fail "invalid_request"
                elif prompt <> "" && prompt <> "none" && prompt <> "login" then
                    fail "invalid_request"
                else
                    effect {
                        let! now = now
                        let! session = Sessions.ofRequest configuration now request

                        let recent (live: Sessions.Live) =
                            match Int64.TryParse(get "max_age") with
                            | true, seconds when seconds >= 0L -> now - live.Record.AuthenticatedAt <= TimeSpan.FromSeconds(float seconds)
                            | _ -> not (parameters.ContainsKey "max_age")

                        match session with
                        | Sessions.StoreDown -> return! fail "temporarily_unavailable"
                        | Sessions.Live live when prompt <> "login" && recent live ->
                            let! live = Sessions.touch now live

                            return!
                                issueCode
                                    configuration
                                    now
                                    []
                                    { ClientId = client.ClientId; RedirectUri = redirectUri; Nonce = get "nonce"; Challenge = challenge; Session = live.Key }
                                    state
                                    live.Record.Subject
                        | _ when prompt = "none" -> return! fail "login_required"
                        | _ ->
                            let! random = random 96
                            let upstreamState = token random[0..31]

                            // One flow cookie serves every tab that is signing in.
                            let flow =
                                match Web.cookie Web.FlowCookie request with
                                | Some existing when existing.Length = 43 -> existing
                                | _ -> token random[64..95]

                            match Pkce.verifierFrom random[32..63] with
                            | Error() -> return! fail "server_error"
                            | Ok verifier ->
                                let pending: Records.Pending =
                                    { ClientId = client.ClientId
                                      RedirectUri = redirectUri
                                      State = state
                                      Nonce = get "nonce"
                                      Challenge = challenge
                                      Verifier = Secret.reveal verifier
                                      Flow = Records.digest flow }

                                match! store (StoreCreate("pending:" + upstreamState, Records.encodePending pending, now + configuration.Lifetimes.PendingSignIn)) with
                                | Stored ->
                                    let upstream =
                                        configuration.Upstream.Provider.AuthorizationUrl
                                            { ClientId = configuration.Upstream.ClientId
                                              RedirectUri = Registry.callback configuration
                                              State = upstreamState
                                              CodeChallenge = Pkce.challenge verifier }

                                    return
                                        Web.redirect [ Web.setCookie Web.FlowCookie flow configuration.Lifetimes.PendingSignIn ] upstream,
                                        Web.audit "authorize" (Some client.ClientId) None "upstream_started"
                                | _ -> return! fail "temporarily_unavailable"
                    }

    /// `GET /oauth2/callback`: the one address GitHub sends anyone back to.
    let callback (configuration: AuthorityConfiguration) (request: HostRequest) (query: string) : Answer =
        let refuse (code: string) =
            answer (Web.page 400 [] "Sign-in could not finish" "This sign-in has expired or was not started in this browser. Return to the application and sign in again.") (Web.audit "callback" None None code)

        match Web.pairs query with
        | None -> refuse "invalid_request"
        | Some parameters ->
            let get (name: string) = parameters.TryFind name |> Option.defaultValue ""
            let state = get "state"

            if state.Length <> 43 || not (state |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '-' || c = '_')) then
                refuse "state_invalid"
            else
                effect {
                    // Taken, not read: a callback address works once.
                    match! store (StoreTake("pending:" + state)) with
                    | Found value ->
                        match Records.decodePending value, Web.cookie Web.FlowCookie request with
                        | Some pending, Some flow when Records.same pending.Flow (Records.digest flow) ->
                            let fail (code: string) : Answer =
                                answer (back configuration pending.RedirectUri pending.State [] [ "error", code ]) (Web.audit "callback" (Some pending.ClientId) None code)

                            if get "code" = "" || parameters.ContainsKey "error" then
                                return! fail "access_denied"
                            else
                                let! now = now
                                let! keys = Sessions.keys configuration
                                let! secret = readSecret configuration.Upstream.ClientSecret

                                match keys, secret, Pkce.parseVerifier pending.Verifier with
                                | Ok keys, Ok secret, Ok verifier ->
                                    let credentials = { ClientId = configuration.Upstream.ClientId; ClientSecret = secret }
                                    let provider = configuration.Upstream.Provider
                                    let! grant = Provider.exchangeCode provider credentials (Secret.create (get "code")) verifier (Registry.callback configuration)

                                    match grant with
                                    | Error Unavailable -> return! fail "temporarily_unavailable"
                                    | Error _ -> return! fail "access_denied"
                                    | Ok grant ->
                                        match! Provider.identify provider grant.AccessToken with
                                        | Error Unavailable -> return! fail "temporarily_unavailable"
                                        | Error _ -> return! fail "access_denied"
                                        | Ok identity ->
                                            // Whatever session the browser brought is ended, never adopted.
                                            let! () =
                                                match Web.cookie Web.SessionCookie request with
                                                | Some previous -> Sessions.ending (Records.digest previous)
                                                | None -> Done()

                                            match! Sessions.start configuration keys now identity grant with
                                            | Error() -> return! fail "temporarily_unavailable"
                                            | Ok(cookie, live) ->
                                                return!
                                                    issueCode
                                                        configuration
                                                        now
                                                        [ Web.setCookie Web.SessionCookie cookie configuration.Lifetimes.SessionAbsolute ]
                                                        { ClientId = pending.ClientId
                                                          RedirectUri = pending.RedirectUri
                                                          Nonce = pending.Nonce
                                                          Challenge = pending.Challenge
                                                          Session = live.Key }
                                                        pending.State
                                                        live.Record.Subject
                                | _ -> return! fail "server_error"
                        | _ -> return! refuse "flow_mismatch"
                    | StoreFailed -> return! refuse "store_unavailable"
                    | _ -> return! refuse "state_invalid"
                }

    /// The CORS headers for a script calling from a registered application.
    let private corsFor (configuration: AuthorityConfiguration) (request: HostRequest) =
        match Web.origin request with
        | Some origin when (Registry.clientOfOrigin configuration origin).IsSome -> Web.cors origin
        | _ -> []

    let private accessToken (configuration: AuthorityConfiguration) (keys: Sessions.Keys) (now: DateTimeOffset) (clientId: string) (live: Sessions.Live) =
        Jose.sign
            keys.Signing
            Jose.AccessTokenType
            now
            configuration.Lifetimes.AccessToken
            { Issuer = configuration.Issuer
              Audience = Registry.gatewayAudience configuration
              Subject = live.Record.Subject
              Other = [ Jose.claim "client_id" (clientId); Jose.claim "sid" (live.Key); Jose.claim "scope" ("openid") ] }

    let private idToken (configuration: AuthorityConfiguration) (keys: Sessions.Keys) (now: DateTimeOffset) (clientId: string) (nonce: string) (live: Sessions.Live) =
        Jose.sign
            keys.Signing
            Jose.IdTokenType
            now
            configuration.Lifetimes.IdToken
            { Issuer = configuration.Issuer
              Audience = clientId
              Subject = live.Record.Subject
              Other =
                [ Jose.claim "auth_time" (live.Record.AuthenticatedAt.ToUnixTimeSeconds())
                  Jose.claim "sid" (live.Key)
                  Jose.claim "preferred_username" (live.Record.Login)
                  Jose.claim "name" (live.Record.Name)
                  if nonce <> "" then
                      Jose.claim "nonce" (nonce) ] }

    /// Issues an application its credentials for a session: a short access
    /// token, an ID token and a refresh token of the given family. None of
    /// them is a GitHub credential (FID-CEN-007). Also says whether they were
    /// issued: without its refresh token stored, nothing is.
    let private issueTokens configuration (keys: Sessions.Keys) (now: DateTimeOffset) cors (clientId: string) (nonce: string) (family: string) (live: Sessions.Live) : Effect<(HostResponse * AuditRecord) * bool> =
        effect {
            let! random = random 32
            let refresh = token random
            let record: Records.Refresh = { ClientId = clientId; Session = live.Key; Family = family }
            // A refresh token lives as long as its session could.
            match! store (StoreCreate("refresh:" + Records.digest refresh, Records.encodeRefresh record, live.Record.EndsAt)) with
            | Stored ->
                return
                    (Web.json
                        200
                        cors
                        (JsonWrite.Object
                            [ "access_token", JsonWrite.String(accessToken configuration keys now clientId live)
                              "token_type", JsonWrite.String "Bearer"
                              "expires_in", JsonWrite.Number(int64 configuration.Lifetimes.AccessToken.TotalSeconds)
                              "id_token", JsonWrite.String(idToken configuration keys now clientId nonce live)
                              "refresh_token", JsonWrite.String refresh
                              "refresh_expires_at", JsonWrite.Number(live.Record.EndsAt.ToUnixTimeSeconds())
                              "scope", JsonWrite.String "openid" ]),
                     Web.audit "token" (Some clientId) (Some live.Record.Subject) "issued"),
                    true
            | _ -> return (Web.oauthError 503 cors "temporarily_unavailable", Web.audit "token" (Some clientId) None "store_unavailable"), false
        }

    let private isForm (request: HostRequest) =
        Service.header "Content-Type" request
        |> Option.exists (fun value -> value.Split(';').[0].Trim().Equals("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))

    /// Ends a refresh-token family: every token descended from one sign-in
    /// of one application.
    let private endFamily (family: string) = store (StoreDelete("family:" + family)) |> map ignore

    /// `POST /oauth2/token`.
    let token' (configuration: AuthorityConfiguration) (request: HostRequest) : Answer =
        let cors = corsFor configuration request
        let refuse status code = answer (Web.oauthError status cors code) (Web.audit "token" None None code)

        match (if isForm request then Web.pairs request.Body else None) with
        | None -> refuse 400 "invalid_request"
        | Some form ->
            let get (name: string) = form.TryFind name |> Option.defaultValue ""

            match configuration.Clients.TryFind(get "client_id") with
            | None -> refuse 401 "invalid_client"
            // A script on another application's origin may not redeem this client's grants.
            | Some client when (Web.origin request |> Option.exists (fun origin -> not (List.contains origin (Registry.origins client)))) -> refuse 401 "invalid_client"
            | Some client ->
                let invalid (code: string) : Answer =
                    answer (Web.oauthError 400 cors "invalid_grant") (Web.audit "token" (Some client.ClientId) None code)

                // `restore` puts back the credential that was taken when the
                // request fails for a passing reason, so that an outage costs
                // the application nothing but a retry.
                let withSession (restore: StoreOp) (sessionKey: string) (next: Sessions.Keys -> DateTimeOffset -> Sessions.Live -> Answer) : Answer =
                    let unavailable () : Answer =
                        effect {
                            let! _ = store restore
                            return! refuse 503 "temporarily_unavailable"
                        }

                    effect {
                        let! now = now
                        let! keys = Sessions.keys configuration
                        let! session = Sessions.load configuration now sessionKey

                        match keys, session with
                        | Ok keys, Sessions.Live live ->
                            // GitHub is asked again when its token has run out,
                            // so an authorization revoked there ends here too.
                            match! Sessions.grant configuration keys now live with
                            | Sessions.Granted(_, live) ->
                                let! live = Sessions.touch now live
                                return! next keys now live
                            | Sessions.Ended -> return! invalid "session_ended"
                            | Sessions.Busy
                            | Sessions.Down -> return! unavailable ()
                        | Error(), _
                        | _, Sessions.StoreDown -> return! unavailable ()
                        | _, Sessions.NoSession -> return! invalid "session_ended"
                    }

                match get "grant_type" with
                | "authorization_code" ->
                    let digest = Records.digest (get "code")

                    effect {
                        match! store (StoreTake("code:" + digest)) with
                        | Found value ->
                            match Records.decodeCode value, Pkce.parseVerifier (get "code_verifier") with
                            | Some code, Ok verifier when
                                code.ClientId = client.ClientId
                                && code.RedirectUri = get "redirect_uri"
                                && Records.same code.Challenge (Pkce.challenge verifier)
                                ->
                                return!
                                    withSession (StoreDelete("code:" + digest)) code.Session (fun keys now live ->
                                        effect {
                                            let! random = random 16
                                            let family = token random
                                            let! _ = store (StoreCreate("family:" + family, live.Key, live.Record.EndsAt))
                                            // Remembered so that a second use of the code ends what the first obtained.
                                            let! _ = store (StorePut("spent:" + digest, family, now + TimeSpan.FromMinutes 10.))
                                            return! issueTokens configuration keys now cors client.ClientId code.Nonce family live |> map fst
                                        })
                            | _ -> return! invalid "code_mismatch"
                        | StoreFailed -> return! refuse 503 "temporarily_unavailable"
                        | _ ->
                            match! store (StoreGet("spent:" + digest)) with
                            | Found family ->
                                let! () = endFamily family
                                return! invalid "code_replayed"
                            | _ -> return! invalid "code_unknown"
                    }
                | "refresh_token" ->
                    let digest = Records.digest (get "refresh_token")

                    effect {
                        // Taken, not read: of two uses of one token, one wins.
                        match! store (StoreTake("refresh:" + digest)) with
                        | Found value ->
                            match Records.decodeRefresh value with
                            | Some refresh when refresh.ClientId = client.ClientId ->
                                let restore = StoreCreate("refresh:" + digest, value, DateTimeOffset.MaxValue)

                                match! store (StoreGet("family:" + refresh.Family)) with
                                | Found session when session = refresh.Session ->
                                    return!
                                        withSession restore refresh.Session (fun keys now live ->
                                            effect {
                                                let! answer, issued = issueTokens configuration keys now cors client.ClientId "" refresh.Family live

                                                // Marked as spent only once its successor exists. Without one
                                                // it is put back unmarked, so that a retry is not taken for reuse.
                                                let! _ =
                                                    store (
                                                        if issued then
                                                            StorePut("rotated:" + digest, refresh.Family, live.Record.EndsAt)
                                                        else
                                                            StoreCreate("refresh:" + digest, value, live.Record.EndsAt)
                                                    )

                                                return answer
                                            })
                                | StoreFailed ->
                                    let! _ = store restore
                                    return! refuse 503 "temporarily_unavailable"
                                | _ -> return! invalid "family_ended"
                            | Some refresh ->
                                // Another application presented it: the token is spent and its family ends.
                                let! () = endFamily refresh.Family
                                return! invalid "client_mismatch"
                            | None -> return! invalid "refresh_unknown"
                        | StoreFailed -> return! refuse 503 "temporarily_unavailable"
                        | _ ->
                            // A token that was already rotated is being used
                            // again: it leaked, or two tabs raced. Either way
                            // the family ends and the application signs in
                            // again through the central session.
                            match! store (StoreGet("rotated:" + digest)) with
                            | Found family ->
                                let! () = endFamily family
                                return! invalid "refresh_reused"
                            | _ -> return! invalid "refresh_unknown"
                    }
                | _ -> refuse 400 "unsupported_grant_type"

    /// `POST /oauth2/revoke` (RFC 7009): an application signs out locally by
    /// ending its own refresh-token family. The central session stays.
    let revoke (configuration: AuthorityConfiguration) (request: HostRequest) : Answer =
        let cors = corsFor configuration request
        let ok outcome = answer (Web.json 200 cors (JsonWrite.Object [])) (Web.audit "revoke" None None outcome)

        match (if isForm request then Web.pairs request.Body else None) with
        | None -> answer (Web.oauthError 400 cors "invalid_request") (Web.audit "revoke" None None "invalid_request")
        | Some form ->
            match configuration.Clients.TryFind(form.TryFind "client_id" |> Option.defaultValue "") with
            | None -> answer (Web.oauthError 401 cors "invalid_client") (Web.audit "revoke" None None "invalid_client")
            | Some client ->
                effect {
                    match! store (StoreTake("refresh:" + Records.digest (form.TryFind "token" |> Option.defaultValue ""))) with
                    | Found value ->
                        match Records.decodeRefresh value with
                        | Some refresh when refresh.ClientId = client.ClientId ->
                            let! () = endFamily refresh.Family
                            return! ok "revoked"
                        | _ -> return! ok "not_this_clients"
                    // Not known to be revoked: the application may try again (RFC 7009 section 2.2.1).
                    | StoreFailed -> return Web.oauthError 503 cors "temporarily_unavailable", Web.audit "revoke" (Some client.ClientId) None "store_unavailable"
                    // An unknown token is not an error (RFC 7009 section 2.2).
                    | _ -> return! ok "unknown"
                }

    /// The verified claims of an access token and its live session.
    type Caller =
        { Client: Client
          Session: Sessions.Live
          Keys: Sessions.Keys
          Now: DateTimeOffset }

    type CallerRefusal =
        | NotAuthenticated
        | Unavailable

    /// Who is calling with a bearer access token: the token must be ours,
    /// current and for the gateway, its client still registered, and its
    /// session still live. A token whose session has ended is refused at
    /// once, whatever its own expiry says (FID-CEN-009).
    let caller (configuration: AuthorityConfiguration) (request: HostRequest) : Effect<Result<Caller, CallerRefusal>> =
        effect {
            let! now = now
            let! keys = Sessions.keys configuration

            match keys, Web.bearer request with
            | Error(), _ -> return Error Unavailable
            | _, None -> return Error NotAuthenticated
            | Ok keys, Some bearer ->
                match Jose.verify keys.Signing Jose.AccessTokenType configuration.Issuer [ Registry.gatewayAudience configuration ] (Jose.CurrentAt now) bearer with
                | Error() -> return Error NotAuthenticated
                | Ok claims ->
                    match claims.TryFind "client_id" |> Option.bind configuration.Clients.TryFind, claims.TryFind "sid", claims.TryFind "sub" with
                    | Some client, Some sid, Some subject ->
                        match! Sessions.load configuration now sid with
                        | Sessions.Live live when live.Record.Subject = subject ->
                            let! live = Sessions.touch now live
                            return Ok { Client = client; Session = live; Keys = keys; Now = now }
                        | Sessions.StoreDown -> return Error Unavailable
                        | _ -> return Error NotAuthenticated
                    | _ -> return Error NotAuthenticated
        }

    let private challengeHeader = [ "WWW-Authenticate", "Bearer" ]

    /// `GET /oauth2/userinfo`.
    let userinfo (configuration: AuthorityConfiguration) (request: HostRequest) : Answer =
        let cors = corsFor configuration request

        effect {
            match! caller configuration request with
            | Ok caller ->
                return
                    Web.json
                        200
                        cors
                        (JsonWrite.Object
                            [ "sub", JsonWrite.String caller.Session.Record.Subject
                              "preferred_username", JsonWrite.String caller.Session.Record.Login
                              "name", JsonWrite.String caller.Session.Record.Name ]),
                    Web.audit "userinfo" (Some caller.Client.ClientId) (Some caller.Session.Record.Subject) "ok"
            | Error NotAuthenticated -> return Web.oauthError 401 (cors @ challengeHeader) "invalid_token", Web.audit "userinfo" None None "invalid_token"
            | Error Unavailable -> return Web.oauthError 503 cors "temporarily_unavailable", Web.audit "userinfo" None None "unavailable"
        }

    /// `GET /oauth2/logout` (OpenID Connect RP-Initiated Logout): ends the
    /// central session, and with it every application's credentials. The ID
    /// token hint is required: it proves the request comes from an
    /// application the person signed in to, so another site cannot sign
    /// them out (CSRF). `fides_revoke=upstream` also withdraws the person's
    /// authorization of the GitHub App. When the session could not be ended
    /// the answer is 503, never "signed out". The application has already
    /// forgotten the session by then, so the page carries its own retry.
    let logout (configuration: AuthorityConfiguration) (request: HostRequest) (query: string) : Answer =
        let refuse code =
            answer (Web.page 400 [] "Sign-out could not be completed" "Return to the application and sign out from there.") (Web.audit "logout" None None code)

        // The link is empty, which is this page's own address: the page still
        // repeats nothing from the request.
        let unfinished headers client subject code : Answer =
            answer
                (Web.page 503 headers "Sign-out did not finish" "You may still be signed in to other Echelon applications. <a href=\"\">Try again</a>.")
                (Web.audit "logout" client subject code)

        match Web.pairs query with
        | None -> refuse "invalid_request"
        | Some parameters ->
            let get (name: string) = parameters.TryFind name |> Option.defaultValue ""

            effect {
                let! keys = Sessions.keys configuration

                match keys with
                | Error() -> return! unfinished [] None None "unavailable"
                | Ok keys ->
                    let clients = configuration.Clients |> Map.toList |> List.map fst

                    match Jose.verify keys.Signing Jose.IdTokenType configuration.Issuer clients Jose.AnyAge (get "id_token_hint") with
                    | Error() -> return! refuse "hint_invalid"
                    | Ok claims ->
                        let client = claims.TryFind "aud" |> Option.bind configuration.Clients.TryFind
                        let target = get "post_logout_redirect_uri"

                        match client, claims.TryFind "sid" with
                        | Some client, Some sid when target = "" || List.contains target client.PostLogoutRedirectUris ->
                            let! now = now
                            let! session = Sessions.load configuration now sid

                            let! ended =
                                match session with
                                | Sessions.StoreDown -> Done false
                                | _ -> Sessions.tryEnding sid

                            // Cleared even when the session lives on, so that this browser cannot sign in silently.
                            let headers = [ Web.clearCookie Web.SessionCookie ]

                            if not ended then
                                return! unfinished headers (Some client.ClientId) (claims.TryFind "sub") "store_unavailable"
                            else
                                let! upstream =
                                    match session, get "fides_revoke" with
                                    | Sessions.Live live, "upstream" ->
                                        effect {
                                            let! secret = readSecret configuration.Upstream.ClientSecret

                                            match secret, Records.openGrant keys.Sealing live.Key live.Record.Grant with
                                            | Ok secret, Some grant ->
                                                let credentials = { ClientId = configuration.Upstream.ClientId; ClientSecret = secret }
                                                let! revoked = Provider.revokeGrant configuration.Upstream.Provider credentials grant.AccessToken
                                                return (if revoked.IsOk then "upstream_revoked" else "upstream_revocation_failed")
                                            | _ -> return "upstream_revocation_failed"
                                        }
                                    | _ -> Done "signed_out"

                                let response =
                                    if target = "" then
                                        Web.page 200 headers "Signed out" "You are signed out of every Echelon application in this browser."
                                    else
                                        Web.redirect headers (Web.withQuery target ([ if get "state" <> "" then "state", get "state" ] @ [ "fides_logout", upstream ]))

                                return response, Web.audit "logout" (Some client.ClientId) (claims.TryFind "sub") upstream
                        | _ -> return! refuse "logout_target_invalid"
            }
