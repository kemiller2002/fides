namespace Fides

open Fides.Protocol

/// The code-for-token exchange: pure, stateless and cloud-agnostic
/// (FID-EXC-001..005, DF-FIDES-2026-0001, DF-FIDES-2026-0004). It validates
/// everything it can before the provider is called, and returns either the
/// whole result or a typed refusal, never a partial session.
module Exchange =
    /// What a caller asks the exchange to do, as it arrived on the wire.
    type Operation =
        | ExchangeCode of TokenRequest
        | RefreshTokens of RefreshRequest
        | RevokeToken of RevokeRequest
        | SwitchOrganization of SwitchRequest
        /// Protocol 2.3: revoke the person's whole grant (FID-SES-010).
        | RevokeGrant of RevokeRequest

    /// `TenantView option` is `None` for an application with no tenants.
    type Outcome =
        | SignedIn of TokenGrant * Identity * TenantView option
        | Refreshed of TokenGrant * TenantView option
        | Switched of TenantView
        | Revoked
        | GrantRevoked

    /// An outcome with the person it concerned, when the exchange had
    /// established who that was before it answered: the audit record names
    /// the principal of a refusal that came after identification too
    /// (FID-OPS-007). `None` before identity, and for operations that carry
    /// only tokens.
    type Audited =
        { Result: Result<Outcome, Refusal>
          Principal: Principal option }

    let private anonymous (result: Result<Outcome, Refusal>) = { Result = result; Principal = None }

    let private withPrincipal (principal: Principal option) (answer: Effect<Result<Outcome, Refusal>>) =
        Effect.map (fun result -> { Result = result; Principal = principal }) answer

    /// Which call a provider refusal came from; the same provider answer means
    /// different things at different steps.
    type private Step =
        | CodeStep
        | RefreshStep
        | IdentityStep
        | RepositoryStep
        | MembershipStep
        | RevocationStep
        | GrantStep

    let private refusalFor (step: Step) (refusal: ProviderRefusal) =
        match step, refusal with
        | _, Unavailable -> ProviderUnavailable
        | _, ClientCredentialsRejected -> ConfigurationUnavailable
        | CodeStep, ProviderRefusal.CodeRejected -> Refusal.CodeRejected
        | RefreshStep, ProviderRefusal.RefreshRejected -> Refusal.RefreshRejected
        | (IdentityStep | RepositoryStep | MembershipStep | GrantStep), TokenRejected -> IdentityRevoked
        | _ -> ProviderContractViolation

    /// The registered application, if the request names one.
    let registered (configuration: Configuration) (application: string) =
        configuration.Applications.TryFind(ApplicationId application)

    /// The origin must be exactly one of the application's registered origins
    /// (FID-HOST-005).
    let originAllowed (application: Application) (origin: string option) =
        match origin with
        | Some origin -> application.Origins |> List.contains origin
        | None -> false

    /// The redirect URI must be exactly one of the application's registered
    /// URIs: ordinal equality, no normalisation (FID-TB-003).
    let redirectAllowed (application: Application) (redirectUri: string) =
        application.RedirectUris |> List.exists (fun registered -> System.String.Equals(registered, redirectUri, System.StringComparison.Ordinal))

    let private check condition refusal = if condition then Ok() else Error refusal

    let private validated (configuration: Configuration) origin name =
        match registered configuration name with
        | None -> Error UnknownApplication
        | Some application ->
            check (originAllowed application origin) OriginNotAllowed
            |> Result.bind (fun () ->
                // The application's own provider client (FID-DATA-006).
                match configuration.Catalog.TryFind application.Provider, configuration.Clients.TryFind application.Client with
                | Some provider, Some client when client.Provider = application.Provider -> Ok(application, provider, client)
                | _ -> Error ConfigurationUnavailable)

    open Effect

    /// Reads the provider client secret and the grant-binding keys. Either
    /// being unavailable, or the keys being unusable, is
    /// `configuration_unavailable`; neither value is ever reported.
    let private withCredentials (configuration: Configuration) (client: ProviderClient) (next: GrantBinding.BindingKeys -> ClientCredentials -> Effect<Audited>) =
        effect {
            match! readSecret client.ClientSecret with
            | Error() -> return anonymous (Error ConfigurationUnavailable)
            | Ok secret ->
                match! readSecret configuration.BindingKey with
                | Error() -> return anonymous (Error ConfigurationUnavailable)
                | Ok keys ->
                    match GrantBinding.parseKeys (Secret.reveal keys) with
                    | Error() -> return anonymous (Error ConfigurationUnavailable)
                    | Ok keys -> return! next keys { ClientId = client.ClientId; ClientSecret = secret }
        }

    /// A provider, and the deadline its calls must meet in this request
    /// (FIDES-LAMBDA-TIMEOUT). The provider flow's calls share the budget less
    /// the revocation reserve; a revocation may use the reserve too, so a
    /// token issued just before the flow's time ran out is still revoked
    /// before the host could stop the request.
    type private Link = { Provider: IdentityProvider; Deadline: Deadline }

    let private exchangeCode link = Provider.exchangeCodeVia (Deadline.flow link.Deadline) link.Provider
    let private refresh link = Provider.refreshVia (Deadline.flow link.Deadline) link.Provider
    let private identify link = Provider.identifyVia (Deadline.flow link.Deadline) link.Provider
    let private repositoryAccess link = Provider.repositoryAccessVia (Deadline.flow link.Deadline) link.Provider
    let private memberships link = Provider.membershipsVia (Deadline.flow link.Deadline) link.Provider
    let private revoke link = Provider.revokeVia (Deadline.revocation link.Deadline) link.Provider
    let private revokeGrant link = Provider.revokeGrantVia (Deadline.revocation link.Deadline) link.Provider

    /// Revokes a token the exchange will not return, then refuses. A token that
    /// is not handed out must not stay usable. Revocation is best effort: its
    /// own failure does not change the refusal.
    let private discard link credentials token refusal =
        revoke link credentials token |> map (fun _ -> Error refusal)

    /// Accepts a token only while it can read the application's required
    /// repository, checked with the user's token alone (FID-TB-004,
    /// FID-DATA-008). A token that is refused is revoked, not returned.
    let private requireRepository (application: Application) link credentials (grant: TokenGrant) (accepted: Result<'a, Refusal>) =
        effect {
            match application.RequiredRepository with
            | None -> return accepted
            | Some repository ->
                match! repositoryAccess link grant.AccessToken repository with
                | Ok Readable -> return accepted
                | Ok NotReadable -> return! discard link credentials grant.AccessToken RepositoryAccessDenied
                | Error refusal -> return! discard link credentials grant.AccessToken (refusalFor RepositoryStep refusal)
        }

    /// What a caller wants of the person's tenancy.
    type private Want =
        /// Sign-in: the only eligible organization is active, else none.
        | Default
        /// Refresh: the tenant the client presented, if any.
        | Keep of PresentedTenant option
        /// A switch to the organization the person asked for.
        | Switch of OrganizationKey

    /// The person's tenancy, derived now from the provider with their own token
    /// alone (FID-ORG-002, FID-DATA-008): their active memberships, narrowed to
    /// the organizations the operator configured, and the active tenant. A
    /// presented organization is verified and then checked against those
    /// memberships; failing either denies (FID-ORG-007, FID-DATA-003). No
    /// repository of any organization is contacted. An application without
    /// tenants has no tenancy.
    let private tenancy (application: Application) link keys credentials (token: AccessToken) (principal: Principal option) (want: Want) =
        match application.Tenants, principal with
        | [], _ -> Done(Ok None)
        | _, None -> Done(Error ProviderContractViolation)
        | _, Some principal ->
            effect {
                match! memberships link token with
                | Error refusal -> return Error(refusalFor MembershipStep refusal)
                | Ok reported ->
                    let eligible = Tenancy.eligible application reported

                    let activeFor organization =
                        Tenancy.activate application principal eligible organization
                        |> Option.map (Tenancy.sign keys credentials application.Id)

                    let viewOf eligible active = Ok(Some(Tenancy.view eligible active))

                    match eligible, want with
                    | [], _ -> return Error OrganizationAccessDenied
                    | _, Switch organization ->
                        match activeFor organization with
                        | Some active -> return viewOf eligible (Some active)
                        | None -> return Error OrganizationAccessDenied
                    | [ only ], (Default | Keep None) -> return viewOf eligible (activeFor only.Organization)
                    | _, (Default | Keep None) -> return viewOf eligible None
                    | _, Keep(Some presented) ->
                        match Tenancy.verify keys credentials application.Id principal presented with
                        | None -> return Error TenantContextInvalid
                        // A membership that ended since leaves no active tenant:
                        // nothing carries over from the organization left.
                        | Some organization -> return viewOf eligible (activeFor organization)
            }

    /// The person's principal, resolved again only when the application has
    /// tenants to bind a context to.
    let private principalFor (application: Application) link (token: AccessToken) =
        match application.Tenants with
        | [] -> Done(Ok None)
        | _ -> identify link token |> map (Result.map Identity.principal)

    /// Accepts a token only while it can read the required repository and the
    /// person still belongs to an organization the application serves. A
    /// token that is refused is revoked, not returned.
    let private admitted (application: Application) link keys credentials (grant: TokenGrant) principal (want: Want) (build: TenantView option -> 'a) =
        effect {
            match! requireRepository application link credentials grant (Ok()) with
            | Error refusal -> return Error refusal
            | Ok() ->
                match! tenancy application link keys credentials grant.AccessToken principal want with
                | Ok view -> return Ok(build view)
                | Error refusal -> return! discard link credentials grant.AccessToken refusal
        }

    let private signIn (application: Application) link keys credentials (request: TokenRequest) verifier =
        effect {
            match! exchangeCode link credentials (Secret.create request.Code) verifier request.RedirectUri with
            | Error refusal -> return anonymous (Error(refusalFor CodeStep refusal))
            | Ok grant ->
                match! identify link grant.AccessToken with
                | Error refusal ->
                    return! withPrincipal None (discard link credentials grant.AccessToken (refusalFor IdentityStep refusal))
                | Ok identity ->
                    let bound = GrantBinding.bind keys credentials application.Id grant
                    let principal = Identity.principal identity

                    return!
                        withPrincipal
                            principal
                            (admitted application link keys credentials grant principal Default (fun view -> SignedIn(bound, identity, view)))
        }

    /// Refreshes a grant only through the application that issued it
    /// (FID-AUZ-009), and keeps it only while it can still read the required
    /// repository (FID-AUZ-008). A token not bound to the application is
    /// refused as `refresh_rejected` before the provider is called.
    let private renew (configuration: Configuration) (application: Application) link keys credentials (request: RefreshRequest) =
        match GrantBinding.refreshable configuration.UnboundGrants keys credentials application.Id request.RefreshToken with
        | None -> Done(anonymous (Error Refusal.RefreshRejected))
        | Some refreshToken ->
            effect {
                match! refresh link credentials refreshToken with
                | Error refusal -> return anonymous (Error(refusalFor RefreshStep refusal))
                | Ok grant ->
                    let bound = GrantBinding.bind keys credentials application.Id grant

                    match! principalFor application link grant.AccessToken with
                    | Error refusal ->
                        return! withPrincipal None (discard link credentials grant.AccessToken (refusalFor IdentityStep refusal))
                    | Ok principal ->
                        return!
                            withPrincipal
                                principal
                                (admitted application link keys credentials grant principal (Keep request.Tenant) (fun view -> Refreshed(bound, view)))
            }

    /// Revokes an access token only for the application it was issued
    /// through (FID-AUZ-009).
    let private revokeBound (configuration: Configuration) (application: Application) link keys credentials (request: RevokeRequest) =
        if GrantBinding.revocable configuration.UnboundGrants keys credentials application.Id request.AccessToken request.RefreshToken then
            revoke link credentials (Secret.create request.AccessToken)
            |> map (Result.map (fun () -> Revoked) >> Result.mapError (refusalFor RevocationStep))
            |> withPrincipal None
        else
            Done(anonymous (Error GrantNotBound))

    /// Revokes the person's whole grant at the provider (FID-SES-010,
    /// DF-FIDES-2026-0012). It ends every token the person holds for the
    /// provider client, in every application sharing it, so it is allowed only
    /// with a bound access token and refresh token pair this application
    /// issued: anything else is refused as `grant_not_bound` before the
    /// provider is called. Stateless: nothing is recorded here.
    let private revokeWholeGrant (application: Application) link keys credentials (request: RevokeRequest) =
        match request.RefreshToken with
        | Some refreshToken when GrantBinding.owns keys credentials application.Id request.AccessToken refreshToken ->
            if link.Provider.Capabilities.Contains GrantRevocation then
                revokeGrant link credentials (Secret.create request.AccessToken)
                |> map (Result.map (fun () -> GrantRevoked) >> Result.mapError (refusalFor GrantStep))
                |> withPrincipal None
            else
                Done(anonymous (Error ConfigurationUnavailable))
        | _ -> Done(anonymous (Error GrantNotBound))

    /// Switches the organization the person acts in. The person's memberships
    /// are derived afresh from the provider with the access token, which must
    /// belong to this application's grant; an organization the person is not a
    /// member of, or the application does not serve, is denied without any
    /// repository being contacted (FID-ORG-003, FID-ORG-007).
    let private switch (configuration: Configuration) (application: Application) link keys credentials (request: SwitchRequest) =
        match OrganizationKey.parse request.Organization with
        | _ when application.Tenants.IsEmpty -> Done(anonymous (Error OrganizationAccessDenied))
        | _ when not (GrantBinding.revocable configuration.UnboundGrants keys credentials application.Id request.AccessToken request.RefreshToken) ->
            Done(anonymous (Error GrantNotBound))
        | None -> Done(anonymous (Error MalformedRequest))
        | Some organization when not (OrganizationKey.isOf application.Provider organization) -> Done(anonymous (Error MalformedRequest))
        | Some organization ->
            let token = Secret.create request.AccessToken

            effect {
                match! identify link token with
                | Error refusal -> return anonymous (Error(refusalFor IdentityStep refusal))
                | Ok identity ->
                    let principal = Identity.principal identity

                    match! tenancy application link keys credentials token principal (Switch organization) with
                    | Ok(Some view) -> return { Result = Ok(Switched view); Principal = principal }
                    | Ok None -> return { Result = Error OrganizationAccessDenied; Principal = principal }
                    | Error refusal -> return { Result = Error refusal; Principal = principal }
            }

    /// Runs one operation whose provider calls must meet `deadline`.
    let private runBy (deadline: Deadline) (configuration: Configuration) (origin: string option) (operation: Operation) : Effect<Audited> =
        let link provider = { Provider = provider; Deadline = deadline }

        match operation with
        | ExchangeCode request ->
            let prepared =
                validated configuration origin request.Application
                |> Result.bind (fun (application, provider, client) ->
                    check (redirectAllowed application request.RedirectUri) RedirectUriNotAllowed
                    |> Result.bind (fun () -> Pkce.parseVerifier request.CodeVerifier |> Result.mapError (fun () -> InvalidCodeVerifier))
                    |> Result.map (fun verifier -> application, provider, client, verifier))

            match prepared with
            | Error refusal -> Done(anonymous (Error refusal))
            | Ok(application, provider, client, verifier) ->
                withCredentials configuration client (fun keys credentials -> signIn application (link provider) keys credentials request verifier)
        | RefreshTokens request ->
            match validated configuration origin request.Application with
            | Error refusal -> Done(anonymous (Error refusal))
            | Ok(application, provider, client) ->
                withCredentials configuration client (fun keys credentials -> renew configuration application (link provider) keys credentials request)
        | RevokeToken request ->
            match validated configuration origin request.Application with
            | Error refusal -> Done(anonymous (Error refusal))
            | Ok(application, provider, client) ->
                withCredentials configuration client (fun keys credentials -> revokeBound configuration application (link provider) keys credentials request)
        | SwitchOrganization request ->
            match validated configuration origin request.Application with
            | Error refusal -> Done(anonymous (Error refusal))
            | Ok(application, provider, client) ->
                withCredentials configuration client (fun keys credentials -> switch configuration application (link provider) keys credentials request)
        | RevokeGrant request ->
            match validated configuration origin request.Application with
            | Error refusal -> Done(anonymous (Error refusal))
            | Ok(application, provider, client) ->
                withCredentials configuration client (fun keys credentials -> revokeWholeGrant application (link provider) keys credentials request)

    /// Runs one operation and says whom it concerned. `origin` is the
    /// request's `Origin` header. The request's time budget starts now and
    /// bounds every provider call it makes (FIDES-LAMBDA-TIMEOUT).
    let runAudited (configuration: Configuration) (origin: string option) (operation: Operation) : Effect<Audited> =
        Effect.now |> Effect.bind (fun started -> runBy (Deadline.start configuration.Budget started) configuration origin operation)

    /// Runs one operation. `origin` is the request's `Origin` header.
    let run (configuration: Configuration) (origin: string option) (operation: Operation) : Effect<Result<Outcome, Refusal>> =
        runAudited configuration origin operation |> Effect.map _.Result
