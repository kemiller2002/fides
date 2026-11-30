namespace Fides

open System
open System.Security.Cryptography
open System.Text

/// The organization an application session is acting in, as the exchange
/// states it: the configured tenant and a proof only the exchange can make.
/// This is data on the wire. The exchange never takes one from a request;
/// it takes only a `PresentedTenant`, which it verifies (FID-DATA-003).
type ActiveTenant = { Tenant: Tenant; Proof: string }

/// What a person's session knows about organizations (FID-ORG-002): every
/// organization they actively belong to that the application serves, and the
/// one they are acting in, if any. Membership is derived from the provider
/// with the person's own token each time the exchange answers; Fides stores
/// none (DF-FIDES-2026-0011).
type TenantView =
    { Memberships: Membership list
      Active: ActiveTenant option }

/// What a client presents back at a refresh: the organization it believes is
/// active and the proof it was given. Untrusted text until verified.
type PresentedTenant = { Claimed: string; Proof: string }

/// The trusted tenant context. Only `Tenancy.activate` makes one, and only
/// from a person's provider-derived memberships and the operator's tenant
/// configuration: no request text, URL segment or body field can build it
/// (FID-DATA-003, FID-ORG-007).
type TenantContext = private { Principal: Principal; Tenant: Tenant }

module TenantContext =
    let organization (context: TenantContext) = context.Tenant.Organization
    let repositories (context: TenantContext) = context.Tenant.Repositories
    let principal (context: TenantContext) = context.Principal

module Tenancy =
    /// The organizations this person may act in: those the provider reports
    /// as active memberships that the application's operator configured as
    /// tenants. Nothing outside either list is eligible (FID-ORG-002).
    let eligible (application: Application) (reported: Membership list) : Membership list =
        reported
        |> List.filter (fun m -> application.Tenants |> List.exists (fun t -> t.Organization = m.Organization))
        |> List.distinctBy _.Organization

    /// The trusted context for one organization, or `None` unless the person
    /// is an eligible member of it. The repositories are the operator's, never
    /// the request's.
    let activate (application: Application) (principal: Principal) (eligible: Membership list) (organization: OrganizationKey) : TenantContext option =
        if eligible |> List.exists (fun m -> m.Organization = organization) then
            application.Tenants
            |> List.tryFind (fun t -> t.Organization = organization)
            |> Option.map (fun tenant -> { Principal = principal; Tenant = tenant })
        else
            None

    let private utf8 (value: string) = Encoding.UTF8.GetBytes value

    /// The key a proof is made with: derived from a binding key and the
    /// provider client id, under a purpose of its own so that a tag made for a
    /// grant binding can never be a tenant proof (DF-FIDES-2026-0018). The
    /// client secret is not an input: rotating it leaves proofs valid.
    let private derive (key: BindingKey) (credentials: ClientCredentials) =
        HMACSHA256.HashData(utf8 (Secret.reveal key), utf8 ("fides-tenant-context-v2\n" + credentials.ClientId))

    let private tagWith (key: BindingKey) (credentials: ClientCredentials) (Fides.ApplicationId application) (principal: Principal) (organization: OrganizationKey) =
        HMACSHA256.HashData(derive key credentials, utf8 (String.Join("\n", [| application; Principal.value principal; OrganizationKey.value organization |])))
        |> Pkce.base64Url

    /// The context as the exchange hands it out, proved with the current
    /// binding key. The proof binds the application, the person and the
    /// organization under a key only the exchange holds, so a context cannot
    /// be moved to another person, another application or another
    /// organization.
    let sign (keys: GrantBinding.BindingKeys) (credentials: ClientCredentials) (application: Fides.ApplicationId) (context: TenantContext) : ActiveTenant =
        { Tenant = context.Tenant
          Proof = tagWith keys.Current credentials application context.Principal context.Tenant.Organization }

    /// The organization a client presented, if the proof is the exchange's for
    /// this application and person, made with the current or the previous
    /// binding key. A tampered organization, a proof from another person or
    /// application, a proof made under a key no longer held, or no proof at
    /// all is `None`. Whether the person still belongs to it is a separate,
    /// live question. Every accepted key is tried, so the time taken does not
    /// say which one matched.
    let verify (keys: GrantBinding.BindingKeys) (credentials: ClientCredentials) (application: Fides.ApplicationId) (principal: Principal) (presented: PresentedTenant) : OrganizationKey option =
        OrganizationKey.parse presented.Claimed
        |> Option.filter (fun organization ->
            (keys.Current :: Option.toList keys.Previous)
            |> List.map (fun key -> CryptographicOperations.FixedTimeEquals(utf8 (tagWith key credentials application principal organization), utf8 presented.Proof))
            |> List.fold (||) false)

    /// A session's view: its eligible memberships and active tenant.
    let view (eligible: Membership list) (active: ActiveTenant option) : TenantView =
        { Memberships = eligible; Active = active }

    /// What the exchange presents for a view's active tenant, to be sent back.
    let presented (view: TenantView) : PresentedTenant option =
        view.Active |> Option.map (fun a -> { Claimed = OrganizationKey.value a.Tenant.Organization; Proof = a.Proof })

    /// A user-supplied organization (a URL segment, a query value, a form
    /// field) is a request, never a fact: it is accepted as a candidate only
    /// when it names one of the person's memberships, and anything else is
    /// refused here, before any request goes anywhere (FID-ORG-007,
    /// FID-DATA-003). It still has to be switched to through the exchange.
    let requested (view: TenantView) (text: string) : Result<OrganizationKey, unit> =
        match OrganizationKey.parse text with
        | Some organization when view.Memberships |> List.exists (fun m -> m.Organization = organization) -> Ok organization
        | _ -> Error()

    /// Whether a repository belongs to the active tenant. With no active
    /// tenant nothing is permitted (FID-DATA-004).
    let permits (view: TenantView) (repository: RepositoryName) : bool =
        match view.Active with
        | Some active -> active.Tenant.Repositories |> List.contains repository
        | None -> false
