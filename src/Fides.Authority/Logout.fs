namespace Fides.Authority

open System
open Fides
open Fides.Effect
open Fides.Service

/// OpenID Connect RP-Initiated Logout (FID-CEN-010, FID-CEN-023). The
/// application's ID token names the session to end. The browser may hold
/// another one: the same person's ends with it, another person's only when
/// whoever holds the browser says so.
module Logout =
    /// Where the answer to the question is posted.
    [<Literal>]
    let ConfirmPath = "/oauth2/logout/confirm"

    /// What the browser holds beside the session the ID token names.
    type private Held =
        /// Nothing, that same session, or one that has run out.
        | NothingElse
        | SamePerson of Sessions.Live
        | OtherPerson of Sessions.Live
        /// The store did not answer: whose session it is, is not known.
        | NotKnown

    let private held (configuration: AuthorityConfiguration) (now: DateTimeOffset) (request: HostRequest) (sid: string) (subject: string option) : Effect<Held> =
        match Web.cookie Web.SessionCookie request |> Option.map Records.digest with
        | Some key when key <> sid ->
            Sessions.load configuration now key
            |> map (function
                | Sessions.Live live when Some live.Record.Subject = subject -> SamePerson live
                | Sessions.Live live -> OtherPerson live
                | Sessions.NoSession -> NothingElse
                | Sessions.StoreDown -> NotKnown)
        | _ -> Done NothingElse

    /// The link is empty, which is this page's own address: the page still
    /// repeats nothing from the request.
    let private unfinished headers client subject code : Oidc.Answer =
        Oidc.answer
            (Web.page 503 headers "Sign-out did not finish" "You may still be signed in to other Echelon applications. <a href=\"\">Try again</a>.")
            (Web.audit "logout" client subject code)

    /// Where the browser goes once nothing is left to do: back to the
    /// application, if the address is still registered, or to a page.
    let private finished (configuration: AuthorityConfiguration) status headers (clientId: string) (target: string) (state: string) (outcome: string) title message =
        let registered = configuration.Clients.TryFind clientId |> Option.exists (fun client -> List.contains target client.PostLogoutRedirectUris)

        if registered then
            { Web.redirect headers (Web.withQuery target ([ if state <> "" then "state", state ] @ [ "fides_logout", outcome ])) with Status = status }
        else
            Web.page 200 headers title message

    let private signedOut configuration status headers clientId target state outcome =
        finished configuration status headers clientId target state outcome "Signed out" "You are signed out of every Echelon application in this browser."

    /// Withdraws the person's authorization of the GitHub App.
    let private withdraw (configuration: AuthorityConfiguration) (keys: Sessions.Keys) (live: Sessions.Live) : Effect<string> =
        effect {
            let! secret = readSecret configuration.Upstream.ClientSecret

            match secret, Records.openGrant keys.Sealing live.Key live.Record.Grant with
            | Ok secret, Some grant ->
                let credentials = { ClientId = configuration.Upstream.ClientId; ClientSecret = secret }
                let! revoked = Provider.revokeGrant configuration.Upstream.Provider credentials grant.AccessToken
                return (if revoked.IsOk then "upstream_revoked" else "upstream_revocation_failed")
            | _ -> return "upstream_revocation_failed"
        }

    /// Withdraws it with the first session that can. With none left to try,
    /// nothing was withdrawn here, and the answer does not say it was.
    let rec private withdrawWithAny configuration keys (sessions: Sessions.Live list) : Effect<string> =
        match sessions with
        | [] -> Done "upstream_revocation_failed"
        | live :: rest ->
            withdraw configuration keys live
            |> bind (function
                | "upstream_revoked" as revoked -> Done revoked
                | _ -> withdrawWithAny configuration keys rest)

    /// Asks the person whose session the browser holds whether it ends too.
    /// The page names their own account and the application, and says nothing
    /// of who else had signed in. `None` when the question could not be kept.
    let private ask (configuration: AuthorityConfiguration) (now: DateTimeOffset) (status: int) (title: string) (question: Records.Question) : Effect<HostResponse option> =
        effect {
            let! random = random 32
            let ticket = Pkce.base64Url random

            match! store (StoreCreate("signout:" + Records.digest ticket, Records.encodeQuestion question, now + configuration.Lifetimes.PendingSignIn)) with
            | Stored ->
                let account = Web.text question.Login
                let application = configuration.Clients.TryFind question.ClientId |> Option.map _.Name |> Option.defaultValue question.ClientId |> Web.text

                return
                    Some(
                        Web.question
                            status
                            title
                            $"{application} has signed out a different account. This browser is signed in to Echelon as <strong>{account}</strong>. Do you want to sign <strong>{account}</strong> out of every Echelon application in this browser too?"
                            ConfirmPath
                            ticket
                            [ "yes", $"Yes, sign out {account}"; "no", $"No, keep {account} signed in" ]
                    )
            | _ -> return None
        }

    /// `GET /oauth2/logout`: ends the central session the ID token hint
    /// names, and with it every application's credentials. The hint is
    /// required: it proves the request comes from an application that person
    /// signed in to, so another site cannot sign them out (CSRF). It proves
    /// nothing about anyone else, so another person's session in this browser
    /// is asked about, not ended. `fides_revoke=upstream` also withdraws the
    /// authorization of the GitHub App, of the hint's person only. When a
    /// session could not be ended the answer is 503, never "signed out". The
    /// application has already forgotten the session by then, so the page
    /// carries its own retry.
    let logout (configuration: AuthorityConfiguration) (request: HostRequest) (query: string) : Oidc.Answer =
        let refuse code =
            Oidc.answer (Web.page 400 [] "Sign-out could not be completed" "Return to the application and sign out from there.") (Web.audit "logout" None None code)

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
                            let subject = claims.TryFind "sub"
                            let! now = now
                            let! session = Sessions.load configuration now sid
                            let! held = held configuration now request sid subject
                            let clear = [ Web.clearCookie Web.SessionCookie ]
                            let unfinished headers = unfinished headers (Some client.ClientId) subject "store_unavailable"

                            // The browser's own session first. Until it has
                            // ended its cookie stays: without it, trying again
                            // would no longer find the session.
                            let! browserEnded =
                                match held with
                                | SamePerson live -> Sessions.tryEnding live.Key
                                | NotKnown -> Done false
                                | NothingElse
                                | OtherPerson _ -> Done true

                            if not browserEnded then
                                return! unfinished []
                            else
                                let! ended =
                                    match session with
                                    | Sessions.StoreDown -> Done false
                                    | _ -> Sessions.tryEnding sid

                                // Cleared even when the application's session lives
                                // on, so that this browser cannot sign in silently;
                                // never when the cookie is another person's.
                                let headers = match held with OtherPerson _ -> [] | _ -> clear

                                if not ended then
                                    return! unfinished headers
                                else
                                    // The browser's session is the later sign-in, so its token goes first.
                                    let theirs =
                                        [ match held with SamePerson live -> live | _ -> ()
                                          match session with Sessions.Live live -> live | _ -> () ]

                                    let! outcome =
                                        if get "fides_revoke" = "upstream" then withdrawWithAny configuration keys theirs else Done "signed_out"

                                    match held with
                                    | OtherPerson live ->
                                        let! question =
                                            ask
                                                configuration
                                                now
                                                200
                                                "Sign out of this browser too?"
                                                { ClientId = client.ClientId
                                                  Target = target
                                                  State = get "state"
                                                  Outcome = outcome
                                                  Session = live.Key
                                                  Subject = live.Record.Subject
                                                  Login = live.Record.Login }

                                        match question with
                                        | Some page -> return page, Web.audit "logout" (Some client.ClientId) subject "confirmation_asked"
                                        | None -> return! unfinished []
                                    | _ ->
                                        return
                                            signedOut configuration 302 headers client.ClientId target (get "state") outcome,
                                            Web.audit "logout" (Some client.ClientId) subject outcome
                        | _ -> return! refuse "logout_target_invalid"
            }

    /// `POST /oauth2/logout/confirm`: the answer. It counts once, from the
    /// authority's own page, in the browser that holds the session the
    /// question was about. Another site can neither read the ticket nor send
    /// the cookie with a post (`SameSite=Lax`).
    let confirm (configuration: AuthorityConfiguration) (request: HostRequest) : Oidc.Answer =
        let refuse code =
            Oidc.answer
                (Web.page 400 [] "This question is closed" "It was already answered, or it has expired. This answer changed nothing. To sign out, return to the application and sign out from there.")
                (Web.audit "logout.confirm" None None code)

        let form = if Oidc.isForm request then Web.pairs request.Body else None
        let get (name: string) = form |> Option.bind (Map.tryFind name) |> Option.defaultValue ""
        let choice = get "answer"

        if Web.crossSite configuration.Issuer request then
            refuse "cross_site"
        elif choice <> "yes" && choice <> "no" then
            refuse "invalid_request"
        else
            effect {
                // Taken, not read: a question is answered once.
                match! store (StoreTake("signout:" + Records.digest (get "ticket"))) with
                | StoreFailed ->
                    return
                        Web.page 503 [] "Your answer was not received" "Nothing was changed. Go back and answer again.",
                        Web.audit "logout.confirm" None None "store_unavailable"
                | Found value ->
                    match Records.decodeQuestion value, Web.cookie Web.SessionCookie request with
                    | Some question, Some cookie when Records.same question.Session (Records.digest cookie) ->
                        let account = Web.text question.Login
                        let audit outcome = Web.audit "logout.confirm" (Some question.ClientId) (Some question.Subject) outcome

                        // 303: what follows a post is a plain visit.
                        if choice = "no" then
                            return
                                finished configuration 303 [] question.ClientId question.Target question.State question.Outcome "You were not signed out" $"This browser's Echelon sign-in as <strong>{account}</strong> was left as it was.",
                                audit "session_kept"
                        else
                            match! Sessions.tryEnding question.Session with
                            | true ->
                                return
                                    signedOut configuration 303 [ Web.clearCookie Web.SessionCookie ] question.ClientId question.Target question.State question.Outcome,
                                    audit "signed_out"
                            | false ->
                                // The cookie stays, so that the answer can be given again.
                                let! now = now
                                let! again = ask configuration now 503 "Sign-out did not finish" question

                                return
                                    again
                                    |> Option.defaultValue (Web.page 503 [] "Sign-out did not finish" $"This browser may still be signed in to Echelon as <strong>{account}</strong>. Go back and try again."),
                                    audit "store_unavailable"
                    | _ -> return! refuse "session_mismatch"
                | _ -> return! refuse "ticket_invalid"
            }
