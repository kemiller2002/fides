namespace Fides

open System

/// Identifies an identity provider, such as `github`.
type ProviderId = ProviderId of string

/// What a provider can do. A provider declares its capabilities so that
/// callers can depend on them explicitly (FID-PRV-001).
type ProviderCapability =
    /// Authorization-code flow with PKCE S256.
    | AuthorizationCodeWithPkce
    /// Access tokens expire and come with a refresh token.
    | ExpiringTokens
    /// Refresh tokens can be exchanged for a new pair.
    | RefreshTokens
    /// Tokens can be revoked through the provider.
    | Revocation
    /// The provider can tell whether a token can read a repository.
    | RepositoryAccess
    /// The provider can list the organizations the token's person belongs to
    /// (FID-ORG-002). Membership is the provider's fact, read with the
    /// person's own token and never asserted by a client.
    | OrganizationMemberships
    /// The provider can revoke the person's whole grant for the client, which
    /// ends every token the person holds for it (FID-SES-010).
    | GrantRevocation

/// The one key applications use for a person: provider-qualified, as
/// `<provider>:<subject>` (FID-IDN-003). Two providers never collide, a login
/// rename keeps it, and a reused login with a new subject yields a new one.
/// Nothing but the provider and the provider's stable subject goes into it;
/// in particular never an e-mail address or a display name (FID-IDN-006).
type Principal = private Principal of string

module Principal =
    /// The principal for a provider's subject; `None` when either part is
    /// empty, the provider contains `:` or either contains whitespace or
    /// control characters, so the text always splits back into the same two parts.
    let create (ProviderId provider) (subject: string) =
        let clean (part: string) = part.Length > 0 && part |> Seq.forall (fun c -> not (Char.IsWhiteSpace c || Char.IsControl c))

        // `<provider>-installation:<id>` and `<provider>-bot:<id>` are service
        // principals (FID-SVC-001); a person's provider id can never spell one.
        let reserved =
            [ "-installation"; "-bot" ] |> List.exists (fun suffix -> provider.EndsWith(suffix, StringComparison.Ordinal))

        if clean provider && not (provider.Contains ':') && not reserved && clean subject then
            Some(Principal(provider + ":" + subject))
        else
            None

    /// `github:583231`. Stable, safe to store, log and compare.
    let value (Principal text) = text

    let parse (text: string) =
        match text.IndexOf ':' with
        | i when i > 0 -> create (ProviderId(text.Substring(0, i))) (text.Substring(i + 1))
        | _ -> None

/// The one key applications use for an organization (FID-ORG-001): the
/// provider's immutable numeric organization id, provider-qualified, as
/// `<provider>-org:<id>` (`github-org:9919`). Never the organization's name,
/// which can change and be registered again by someone else.
type OrganizationKey = private OrganizationKey of string

module OrganizationKey =
    let private numeric (id: string) =
        id.Length > 0 && id.Length <= 18 && id[0] <> '0' && id |> Seq.forall Char.IsAsciiDigit

    /// The key for a provider's numeric organization id; `None` when the id is
    /// not a positive integer without leading zeros, or the provider could not
    /// split back out of the text.
    let create (ProviderId provider) (id: string) =
        let clean = provider.Length > 0 && provider |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '_')

        if clean && numeric id then Some(OrganizationKey(provider + "-org:" + id)) else None

    /// `github-org:9919`. Stable, safe to store, log and compare.
    let value (OrganizationKey text) = text

    /// Whether the key is a `provider` organization's.
    let isOf (ProviderId provider) (OrganizationKey text) = text.StartsWith(provider + "-org:", StringComparison.Ordinal)

    let parse (text: string) =
        match text.IndexOf "-org:" with
        | i when i > 0 -> create (ProviderId(text.Substring(0, i))) (text.Substring(i + 5))
        | _ -> None

/// One organization the person belongs to, as the provider reports it for the
/// person's token. `Login` is for display only and is never a key
/// (FID-ORG-001); identity and membership stay separate (FID-ORG-002).
type Membership =
    { Organization: OrganizationKey
      Login: string }

/// Who the person is, as the provider reports it for a token (FID-PRV-003).
/// `Subject` is the provider's stable account id; `Login` is for display.
/// `AuthenticatedAt` is when the person last signed in interactively, on the
/// reader's own clock; `None` means unknown, which a reader must treat as not
/// recent (FID-IDN-010). A provider never sets it.
type Identity =
    { Provider: ProviderId
      Subject: string
      Login: string
      Name: string option
      AuthenticatedAt: DateTimeOffset option }

module Identity =
    /// The key applications use for this person (FID-IDN-003). A provider
    /// contract violation (empty subject) has no principal.
    let principal (identity: Identity) = Principal.create identity.Provider identity.Subject

    /// Whether the person authenticated within `maxAge` before `now`
    /// (FID-IDN-010). Fails closed: an unknown time, a time in the future and
    /// a non-positive `maxAge` are all not recent. Fides cannot detect a
    /// recovered or taken-over provider account (FID-IDN-008); applications
    /// needing that assurance require recent authentication.
    let authenticatedWithin (maxAge: TimeSpan) (now: DateTimeOffset) (identity: Identity) =
        match identity.AuthenticatedAt with
        | Some at -> maxAge > TimeSpan.Zero && at <= now && now - at <= maxAge
        | None -> false

/// Tokens the provider issued, with absolute expiry instants.
type TokenGrant =
    { AccessToken: AccessToken
      AccessTokenExpiresAt: DateTimeOffset
      RefreshToken: RefreshToken
      RefreshTokenExpiresAt: DateTimeOffset }

/// The exchange's OAuth client credentials for one provider.
type ClientCredentials =
    { ClientId: string
      ClientSecret: ClientSecret }

/// What the client sends the person to the provider with.
type AuthorizationRequest =
    { ClientId: string
      RedirectUri: string
      State: string
      CodeChallenge: string }

/// A repository the provider hosts, as `owner/name`.
type RepositoryName = private RepositoryName of string

module RepositoryName =
    let private valid (part: string) =
        part.Length > 0
        && part.Length <= 100
        && part <> "."
        && part <> ".."
        && part |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '-' || c = '_' || c = '.')

    /// `owner/name` with GitHub's characters only, so it can never alter the
    /// path it is placed in.
    let parse (value: string) =
        match value.Split '/' with
        | [| owner; name |] when valid owner && valid name -> Ok(RepositoryName value)
        | _ -> Error()

    let value (RepositoryName name) = name

/// Whether a token can read a repository.
type RepositoryAccessResult =
    | Readable
    | NotReadable

/// How a provider answered, once interpreted. Provider text never passes
/// through: only these cases leave the provider module.
type ProviderRefusal =
    /// The code was wrong, expired, already used or did not match the verifier.
    | CodeRejected
    /// The refresh token was revoked, expired or already used.
    | RefreshRejected
    /// The access token is no longer accepted.
    | TokenRejected
    /// The provider rejected the exchange's own client credentials.
    | ClientCredentialsRejected
    /// The provider failed, timed out or rate-limited.
    | Unavailable
    /// The provider answered in a shape Fides does not accept.
    | ContractViolation of reason: string

/// An identity provider: pure functions that build its requests and read its
/// responses (FID-PRV-001). Running the requests is the host's job.
type IdentityProvider =
    { Id: ProviderId
      Capabilities: Set<ProviderCapability>
      /// What the provider's authentication proves (DF-FIDES-2026-0007). A
      /// provider must state it before it is added.
      Proves: string list
      AuthorizationUrl: AuthorizationRequest -> string
      CodeExchange: ClientCredentials -> AuthorizationCode -> CodeVerifier -> string -> ProviderRequest
      Refresh: ClientCredentials -> RefreshToken -> ProviderRequest
      /// Reads a token response received at the given instant.
      ReadTokenGrant: DateTimeOffset -> HttpOutcome -> Result<TokenGrant, ProviderRefusal>
      IdentityRequest: AccessToken -> ProviderRequest
      ReadIdentity: HttpOutcome -> Result<Identity, ProviderRefusal>
      Revocation: ClientCredentials -> AccessToken -> ProviderRequest
      ReadRevocation: HttpOutcome -> Result<unit, ProviderRefusal>
      /// Revokes the whole grant of the access token's person for the client.
      /// Only a provider with the `GrantRevocation` capability is asked to.
      GrantRevocationRequest: ClientCredentials -> AccessToken -> ProviderRequest
      /// Reads the answer. Only a confirmed revocation is `Ok`: a grant the
      /// provider cannot find is not reported as revoked.
      ReadGrantRevocation: HttpOutcome -> Result<unit, ProviderRefusal>
      RepositoryAccessRequest: AccessToken -> RepositoryName -> ProviderRequest
      ReadRepositoryAccess: HttpOutcome -> Result<RepositoryAccessResult, ProviderRefusal>
      /// The organizations the token's person actively belongs to. Pending
      /// invitations are not memberships.
      MembershipsRequest: AccessToken -> ProviderRequest
      ReadMemberships: HttpOutcome -> Result<Membership list, ProviderRefusal> }

/// How a provider request is sent: `Effect.send`, or within a time budget
/// (`Deadline.flow`, `Deadline.revocation`).
type Transport = ProviderRequest -> Effect<HttpOutcome>

/// Provider operations as effects, the same for every provider. Each has a
/// `Via` form that sends through a given transport, such as one bounded by
/// the request's time budget (FIDES-LAMBDA-TIMEOUT).
module Provider =
    open Effect

    let private withNow (transport: Transport) (read: DateTimeOffset -> HttpOutcome -> 'a) request =
        effect {
            let! outcome = transport request
            let! now = now
            return read now outcome
        }

    /// Exchange an authorization code for tokens.
    let exchangeCodeVia (transport: Transport) (provider: IdentityProvider) credentials code verifier redirectUri =
        provider.CodeExchange credentials code verifier redirectUri |> withNow transport provider.ReadTokenGrant

    /// Exchange a refresh token for a new pair.
    let refreshVia (transport: Transport) (provider: IdentityProvider) credentials refreshToken =
        provider.Refresh credentials refreshToken |> withNow transport provider.ReadTokenGrant

    /// Resolve who the token belongs to.
    let identifyVia (transport: Transport) (provider: IdentityProvider) accessToken =
        provider.IdentityRequest accessToken |> transport |> map provider.ReadIdentity

    /// Revoke a token at the provider.
    let revokeVia (transport: Transport) (provider: IdentityProvider) credentials accessToken =
        provider.Revocation credentials accessToken |> transport |> map provider.ReadRevocation

    /// Revoke the whole grant the token belongs to at the provider.
    let revokeGrantVia (transport: Transport) (provider: IdentityProvider) credentials accessToken =
        provider.GrantRevocationRequest credentials accessToken |> transport |> map provider.ReadGrantRevocation

    /// Whether the token can read a repository.
    let repositoryAccessVia (transport: Transport) (provider: IdentityProvider) accessToken repository =
        provider.RepositoryAccessRequest accessToken repository |> transport |> map provider.ReadRepositoryAccess

    /// The organizations the token's person belongs to, asked of the provider
    /// with the person's own token alone (FID-ORG-002, FID-DATA-008).
    let membershipsVia (transport: Transport) (provider: IdentityProvider) accessToken =
        provider.MembershipsRequest accessToken |> transport |> map provider.ReadMemberships

    let exchangeCode provider = exchangeCodeVia send provider
    let refresh provider = refreshVia send provider
    let identify provider = identifyVia send provider
    let revoke provider = revokeVia send provider
    let revokeGrant provider = revokeGrantVia send provider
    let repositoryAccess provider = repositoryAccessVia send provider
    let memberships provider = membershipsVia send provider

/// The providers an exchange or client can use, by id. Adding a provider adds
/// an entry here and changes nothing in the applications (FID-PRV-004).
type ProviderCatalog = Map<ProviderId, IdentityProvider>

module ProviderCatalog =
    let ofList (providers: IdentityProvider list) : ProviderCatalog =
        providers |> List.map (fun p -> p.Id, p) |> Map.ofList

    let tryFind (id: ProviderId) (catalog: ProviderCatalog) = catalog.TryFind id
