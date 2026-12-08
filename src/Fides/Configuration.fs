namespace Fides

open System

/// Identifies a registered application, such as `chrona-production`.
type ApplicationId = ApplicationId of string

/// One tenant of a multi-organization application (DF-FIDES-2026-0011): an
/// organization, by its immutable id, and the repositories that hold its data
/// and no other tenant's (FID-DATA-004). The repository set comes from the
/// operator's configuration only, never from a request (FID-DATA-003).
type Tenant =
    { Organization: OrganizationKey
      Repositories: RepositoryName list }

/// An application registered with Fides as an OAuth client (FID-TB-003).
type Application =
    { Id: ApplicationId
      Provider: ProviderId
      /// Exact origins (`scheme://host[:port]`) allowed to call the exchange.
      Origins: string list
      /// Exact redirect URIs, compared by ordinal equality.
      RedirectUris: string list
      /// If set, sign-in and every refresh require the token to read this
      /// repository (FID-TB-004, FID-AUZ-008).
      RequiredRepository: RepositoryName option
      /// The name of the provider client (for GitHub, the App) the
      /// application signs in through (FID-DATA-006).
      Client: string
      /// The data-isolation domain the application belongs to. One provider
      /// client serves exactly one domain (FID-DATA-006, DF-FIDES-2026-0016).
      IsolationDomain: string
      /// The organizations this application serves, each with its own
      /// repositories. Empty means a single-tenant application: no
      /// organization context is derived (FID-ORG-002).
      Tenants: Tenant list }

/// The exchange's OAuth client at one provider. The secret is a reference
/// into the host's secret store, never the secret itself.
type ProviderClient =
    { Provider: ProviderId
      ClientId: string
      ClientSecret: SecretReference }

/// Whether the exchange still accepts a refresh token issued before grants
/// were bound to applications (protocol 1.x), and a revocation that carries
/// no bound refresh token. `Refuse` is the default (FID-AUZ-009).
type UnboundGrants =
    | Refuse
    | Accept

/// What serving the sealed refresh cookie (wire `/v2`, WI-0064) needs. A
/// deployment without it serves `/v1` only.
type CookieConfiguration =
    { /// The secret-store reference of the sealing keys. A reference, never the key.
      SealingKey: SecretReference
      /// The exchange's own origin, which an application must share a site
      /// with for the browser to send it the cookie.
      ExchangeOrigin: string }

/// Everything the exchange needs besides the request. It holds no secret.
type Configuration =
    { Applications: Map<ApplicationId, Application>
      /// Provider clients by name. A `providers` entry is a client named
      /// after its provider.
      Clients: Map<string, ProviderClient>
      UnboundGrants: UnboundGrants
      /// The secret-store reference of the grant-binding keys (WI-0051). A
      /// reference, never the key.
      BindingKey: SecretReference
      /// The sealed refresh cookie, when the deployment serves `/v2`.
      Cookies: CookieConfiguration option
      /// How long one exchange request may take, end to end
      /// (FIDES-LAMBDA-TIMEOUT). `ExchangeBudget.defaults` when the document
      /// gives none.
      Budget: ExchangeBudget
      Catalog: ProviderCatalog }

/// Reads and validates the operator's configuration document.
module Configuration =
    let private absolute (value: string) =
        match Uri.TryCreate(value, UriKind.Absolute) with
        | true, NonNull uri -> Some uri
        | _ -> None

    let private isLoopback (uri: Uri) =
        uri.Scheme = "http" && (uri.Host = "localhost" || uri.Host = "127.0.0.1" || uri.Host = "[::1]")

    let private acceptableScheme allowLoopback (uri: Uri) =
        uri.Scheme = "https" || (allowLoopback && isLoopback uri)

    /// An origin is `scheme://host[:port]` exactly as a browser sends it: no
    /// path, query, fragment, userinfo or trailing slash.
    let validOrigin allowLoopback (value: string) =
        match absolute value with
        | Some uri ->
            acceptableScheme allowLoopback uri
            && uri.UserInfo = ""
            && uri.PathAndQuery = "/"
            && uri.Fragment = ""
            && value = uri.GetLeftPart(UriPartial.Authority)
        | None -> false

    /// A redirect URI is absolute https (or loopback http when allowed), with
    /// no fragment, no userinfo and no wildcard.
    let validRedirectUri allowLoopback (value: string) =
        match absolute value with
        | Some uri ->
            acceptableScheme allowLoopback uri
            && uri.UserInfo = ""
            && uri.Fragment = ""
            && not (value.Contains '*')
            && not (value.Contains '#')
        | None -> false

    /// Suffixes under which unrelated parties host sites: two hosts below one
    /// are different sites, so the registrable domain is one label further.
    /// A short fixed list, not the public suffix list; a suffix missing from
    /// it makes `v2` too permissive for that host only in the sense that the
    /// browser, which has the full list, still withholds the cookie.
    let private sharedSuffixes =
        [ "cloudfront.net"; "amazonaws.com"; "github.io"; "githubusercontent.com"; "herokuapp.com"; "vercel.app"; "netlify.app"
          "pages.dev"; "workers.dev"; "azurewebsites.net"; "web.app"; "firebaseapp.com"; "appspot.com"; "onrender.com"; "fly.dev"
          "co.uk"; "org.uk"; "ac.uk"; "com.au"; "co.nz"; "co.jp"; "com.br" ]

    /// The site a host belongs to: its registrable domain, approximated.
    /// `localhost` and addresses are their own sites.
    let site (host: string) =
        let host = host.ToLowerInvariant().TrimEnd('.')
        let labels = host.Split('.')

        let isAddress = host.StartsWith "[" || (labels.Length = 4 && labels |> Array.forall (fun l -> l.Length > 0 && l |> Seq.forall Char.IsAsciiDigit))

        if labels.Length < 2 || isAddress then
            host
        else
            let depth =
                if sharedSuffixes |> List.exists (fun suffix -> host = suffix || host.EndsWith("." + suffix)) then 3 else 2

            String.Join(".", labels |> Array.rev |> Array.truncate depth |> Array.rev)

    let private hostOf (origin: string) =
        match absolute origin with
        | Some uri -> Some uri.Host
        | None -> None

    /// Whether every origin of the application is on the exchange's site, so
    /// the browser will send the application the exchange's cookie. Ports and
    /// schemes do not matter to a site's identity here: the cookie is
    /// `Secure` and the exchange's own scheme is checked on its own.
    let sameSite (cookies: CookieConfiguration) (application: Application) =
        match hostOf cookies.ExchangeOrigin with
        | None -> false
        | Some exchange -> application.Origins |> List.forall (fun origin -> hostOf origin |> Option.exists (fun host -> site host = site exchange))

    /// Whether `/v2` is served to the application: the deployment holds a
    /// sealing key and the application shares the exchange's site.
    let servesCookies (configuration: Configuration) (application: Application) =
        configuration.Cookies |> Option.exists (fun cookies -> sameSite cookies application)

    let private validId (value: string) =
        value.Length > 0
        && value.Length <= 64
        && value |> Seq.forall (fun c -> Char.IsAsciiLetterLower c || Char.IsAsciiDigit c || c = '-')

    /// The tenants of an application: each an organization's numeric id and
    /// its repositories, as `owner/name` only, so a folder inside a repository
    /// can never stand for a tenant (FID-DATA-004).
    let private tenants (at: string) (provider: string) (element: System.Text.Json.JsonElement) =
        let one (item: System.Text.Json.JsonElement) =
            let text =
                JsonRead.int64 "organization" item
                |> Option.map string
                |> Option.orElse (JsonRead.string "organization" item)
                |> Option.defaultValue ""

            let names = JsonRead.strings "repositories" item |> Option.defaultValue []
            let parsed = names |> List.map RepositoryName.parse

            match OrganizationKey.create (ProviderId provider) text with
            | None -> Error [ $"{at}: a tenant's organization must be the provider's numeric organization id, not a name" ]
            | Some _ when names.IsEmpty -> Error [ $"{at}: tenant '{text}' needs at least one repository" ]
            | Some _ when parsed |> List.exists Result.isError ->
                Error [ $"{at}: tenant '{text}' repositories must each be owner/name, never a folder inside a repository" ]
            | Some key -> Ok { Organization = key; Repositories = parsed |> List.choose Result.toOption |> List.distinct }

        match JsonRead.array "tenants" element with
        | None -> Ok []
        | Some items ->
            match items |> List.map one |> List.partition Result.isOk with
            | oks, [] -> Ok(oks |> List.choose Result.toOption)
            | _, errors -> Error(errors |> List.collect (function Error e -> e | Ok _ -> []))

    /// A repository belongs to one organization, in every application: two
    /// tenants never share data, and one organization listed twice would give
    /// it two repository sets (FID-DATA-004).
    let private tenantOverlaps (applications: Application list) =
        let organizationName (key: OrganizationKey) = OrganizationKey.value key

        let all = applications |> List.collect (fun a -> a.Tenants |> List.map (fun t -> a.Id, t))

        let twice =
            all
            |> List.countBy (fun (ApplicationId a, t) -> a, t.Organization)
            |> List.filter (fun (_, n) -> n > 1)
            |> List.map (fun ((a, key), _) -> $"application '{a}' lists organization {organizationName key} twice")

        let shared =
            all
            |> List.collect (fun (_, t) -> t.Repositories |> List.map (fun r -> RepositoryName.value r, t.Organization))
            |> List.distinct
            |> List.groupBy fst
            |> List.filter (fun (_, owners) -> owners.Length > 1)
            |> List.map (fun (repository, owners) ->
                let names = owners |> List.map (snd >> organizationName) |> String.concat ", "
                $"repository {repository} is listed for several organizations ({names}); one repository serves one tenant")

        twice @ shared

    let private application allowLoopback (catalog: ProviderCatalog) (clients: Map<string, ProviderClient>) element =
        let id = JsonRead.string "id" element |> Option.defaultValue ""
        let provider = JsonRead.string "provider" element |> Option.defaultValue ""
        let clientName = JsonRead.string "client" element |> Option.defaultValue provider
        let domain = JsonRead.string "isolationDomain" element |> Option.defaultValue clientName
        let origins = JsonRead.strings "origins" element |> Option.defaultValue []
        let redirects = JsonRead.strings "redirectUris" element |> Option.defaultValue []
        let required = JsonRead.string "requiredRepository" element
        let at = if id = "" then "an application" else $"application '{id}'"
        let tenantList = tenants at provider element

        let problems =
            [ if not (validId id) then $"{at}: id must be 1-64 characters of a-z, 0-9 and -"
              if not (catalog.ContainsKey(ProviderId provider)) then $"{at}: provider '{provider}' is not available"
              else
                  match clients.TryFind clientName with
                  | None when clientName = provider -> $"{at}: provider '{provider}' has no client configured"
                  | None -> $"{at}: client '{clientName}' is not configured"
                  | Some client when client.Provider <> ProviderId provider -> $"{at}: client '{clientName}' is not a '{provider}' client"
                  | Some _ -> ()
              if not (validId domain) then $"{at}: isolationDomain must be 1-64 characters of a-z, 0-9 and -"
              if origins.IsEmpty then $"{at}: at least one origin is required"
              for o in origins do
                  if not (validOrigin allowLoopback o) then $"{at}: origin '{o}' is not an exact https origin"
              if redirects.IsEmpty then $"{at}: at least one redirect URI is required"
              for r in redirects do
                  if not (validRedirectUri allowLoopback r) then $"{at}: redirect URI '{r}' is not an absolute https URI without fragment"
              match required |> Option.map RepositoryName.parse with
              | Some(Error()) -> $"{at}: requiredRepository must be owner/name"
              | _ -> () ]
            @ (match tenantList with
               | Error found -> found
               | Ok _ -> [])

        match problems, required |> Option.map RepositoryName.parse with
        | [], (None | Some(Ok _) as repository) ->
            Ok
                { Id = ApplicationId id
                  Provider = ProviderId provider
                  Origins = origins
                  RedirectUris = redirects
                  RequiredRepository =
                    match repository with
                    | Some(Ok name) -> Some name
                    | _ -> None
                  Client = clientName
                  IsolationDomain = domain
                  Tenants = tenantList |> Result.defaultValue [] }
        | problems, _ -> Error problems

    let private clientFrom (at: string) (name: string) (provider: string) (element: System.Text.Json.JsonElement) =
        match JsonRead.string "clientId" element, JsonRead.string "clientSecret" element with
        | Some id, Some reference when id.Length > 0 && reference.Length > 0 && provider.Length > 0 ->
            Ok(name, { Provider = ProviderId provider; ClientId = id; ClientSecret = SecretReference reference })
        | _ -> Error [ $"{at}: provider, clientId and clientSecret (a secret-store reference) are required" ]

    /// A `providers` entry: the provider's default client, named after it.
    let private providerClient (name: string, element) = clientFrom $"provider '{name}'" name name element

    /// A `clients` entry: a named client, such as one GitHub App per application.
    let private namedClient (name: string, element) =
        let provider = JsonRead.string "provider" element |> Option.defaultValue ""

        if validId name then clientFrom $"client '{name}'" name provider element
        else Error [ $"client '{name}': a client name must be 1-64 characters of a-z, 0-9 and -" ]

    /// One provider client serves one isolation domain: two applications in
    /// different domains never share a client, even under two names
    /// (FID-DATA-006).
    let private isolationProblems (clients: Map<string, ProviderClient>) (applications: Application list) =
        applications
        |> List.groupBy (fun a -> let c = clients[a.Client] in c.Provider, c.ClientId)
        |> List.choose (fun (_, sharing) ->
            match sharing |> List.map _.IsolationDomain |> List.distinct |> List.sort with
            | [] | [ _ ] -> None
            | domains ->
                let names = sharing |> List.map (fun a -> let (ApplicationId id) = a.Id in id) |> String.concat ", "
                let across = String.concat ", " domains
                Some $"applications {names} share one provider client across isolation domains {across}; one client serves one isolation domain")

    let private collect (results: Result<'a, string list> list) =
        let values = results |> List.choose (function Ok v -> Some v | Error _ -> None)
        let errors = results |> List.collect (function Error e -> e | Ok _ -> [])
        if errors.IsEmpty then Ok values else Error errors

    /// Parses the configuration document. Every problem is reported, not just
    /// the first. The document holds secret references, never secrets.
    ///
    /// A multi-organization application lists its `tenants` (DF-FIDES-2026-0011):
    /// `{"organization": 9919, "repositories": ["acme/data", "acme/admin"]}`,
    /// the organization by its numeric id (FID-ORG-001) and each repository as
    /// `owner/name`; no repository serves two organizations (FID-DATA-004).
    ///
    /// ```json
    /// { "allowLoopback": false,
    ///   "bindingKey": "arn:aws:secretsmanager:...",
    ///   "providers": { "github": { "clientId": "Iv23...", "clientSecret": "arn:aws:secretsmanager:..." } },
    ///   "applications": [ { "id": "chrona-production", "provider": "github",
    ///                       "origins": ["https://chrona.example"],
    ///                       "redirectUris": ["https://chrona.example/auth/callback"],
    ///                       "requiredRepository": "owner/name" } ] }
    /// ```
    ///
    /// A provider client per application (FID-DATA-006) is a named entry in
    /// `clients` (`{"chrona": {"provider": "github", "clientId": ..., "clientSecret": ...}}`)
    /// that an application names with `"client": "chrona"`. An application
    /// without `client` uses its provider's `providers` entry. Its
    /// `isolationDomain` defaults to the client's name, so applications that
    /// share a client are one domain (DF-FIDES-2026-0016); a client shared by
    /// two declared domains is refused. `unboundGrants` (`refuse`, the
    /// default, or `accept`) says whether protocol 1.x refresh tokens and
    /// revocations without a bound refresh token are still accepted.
    /// `bindingKey` is required: the secret-store reference of the keys that
    /// sign grant bindings (`GrantBinding.BindingKeys`). `sealingKey` and
    /// `exchangeOrigin` are optional and given together: they switch on wire
    /// `/v2`, the sealed refresh cookie (`CookieSeal.SealingKeys`), for the
    /// applications on the exchange's own site. `exchangeBudget` is optional
    /// (`{"totalMs": 12000, "revocationReserveMs": 3000, "providerCallMs":
    /// 10000}`, each member defaulting to `ExchangeBudget.defaults`): one
    /// request's whole time, the end of it kept for revoking an issued token,
    /// and the longest single provider call. The host checks `totalMs`
    /// against its own timeout.
    let parse (catalog: ProviderCatalog) (document: string) : Result<Configuration, string list> =
        let read root =
            let allowLoopback = JsonRead.bool "allowLoopback" root |> Option.defaultValue false
            let fromProviders = JsonRead.members "providers" root |> Option.defaultValue [] |> List.map providerClient
            let fromClients = JsonRead.members "clients" root |> Option.defaultValue [] |> List.map namedClient

            let unbound =
                match JsonRead.string "unboundGrants" root with
                | None
                | Some "refuse" -> Ok Refuse
                | Some "accept" -> Ok Accept
                | Some _ -> Error [ "unboundGrants must be \"refuse\" or \"accept\"" ]

            let bindingKey =
                match JsonRead.string "bindingKey" root with
                | Some reference when reference.Length > 0 -> Ok(SecretReference reference)
                | _ -> Error [ "bindingKey (a secret-store reference to the grant-binding keys) is required" ]

            let cookies =
                match JsonRead.string "sealingKey" root, JsonRead.string "exchangeOrigin" root with
                | None, None -> Ok None
                | Some reference, Some origin when reference.Length > 0 && validOrigin allowLoopback origin ->
                    Ok(Some { SealingKey = SecretReference reference; ExchangeOrigin = origin })
                | _ ->
                    Error [ "sealingKey (a secret-store reference to the cookie sealing keys) and exchangeOrigin (the exchange's own https origin) are given together, or neither" ]

            let budget =
                let defaults = ExchangeBudget.defaults

                match JsonRead.child "exchangeBudget" root with
                | None when JsonRead.has "exchangeBudget" root -> Error [ "exchangeBudget must be an object" ]
                | None -> Ok defaults
                | Some element ->
                    let millis name (fallback: TimeSpan) =
                        match JsonRead.int64 name element with
                        | Some value -> Ok(TimeSpan.FromMilliseconds(float value))
                        | None when JsonRead.has name element -> Error [ $"exchangeBudget.{name} must be a whole number of milliseconds" ]
                        | None -> Ok fallback

                    match millis "totalMs" defaults.Total, millis "revocationReserveMs" defaults.RevocationReserve, millis "providerCallMs" defaults.PerCall with
                    | Ok total, Ok reserve, Ok perCall ->
                        let budget = { Total = total; RevocationReserve = reserve; PerCall = perCall }

                        match ExchangeBudget.problems budget with
                        | [] -> Ok budget
                        | problems -> Error problems
                    | total, reserve, perCall ->
                        Error([ total; reserve; perCall ] |> List.collect (function Error e -> e | Ok _ -> []))

            match collect (fromProviders @ fromClients), unbound, bindingKey, cookies, budget with
            | Error e, _, _, _, _
            | _, Error e, _, _, _
            | _, _, Error e, _, _
            | _, _, _, Error e, _
            | _, _, _, _, Error e -> Some(Error e)
            | Ok clients, Ok unbound, Ok bindingKey, Ok cookies, Ok budget ->
                let twice =
                    clients |> List.countBy fst |> List.filter (fun (_, n) -> n > 1) |> List.map (fun (name, _) -> $"client '{name}' is defined twice")

                let clientMap = Map.ofList clients

                let applications =
                    JsonRead.array "applications" root
                    |> Option.defaultValue []
                    |> List.map (application allowLoopback catalog clientMap)
                    |> collect

                match twice, applications with
                | _ :: _, _ -> Some(Error twice)
                | _, Error e -> Some(Error e)
                | _, Ok [] -> Some(Error [ "at least one application is required" ])
                | _, Ok applications ->
                    let duplicates =
                        applications
                        |> List.countBy _.Id
                        |> List.filter (fun (_, n) -> n > 1)
                        |> List.map (fun (ApplicationId id, _) -> $"application '{id}' is registered twice")

                    match duplicates @ isolationProblems clientMap applications @ tenantOverlaps applications with
                    | [] ->
                        Some(
                            Ok
                                { Applications = applications |> List.map (fun a -> a.Id, a) |> Map.ofList
                                  Clients = clientMap
                                  UnboundGrants = unbound
                                  BindingKey = bindingKey
                                  Cookies = cookies
                                  Budget = budget
                                  Catalog = catalog }
                        )
                    | problems -> Some(Error problems)

        JsonRead.object read document
        |> Option.defaultValue (Error [ "the configuration is not a JSON object" ])
