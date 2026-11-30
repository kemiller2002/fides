namespace Fides

open System
open System.Security.Cryptography
open System.Text

/// What kind of principal a credential belongs to. It mirrors Arca 0.7's
/// `IdentityKind` (`User`, `Bot`, `Installation`) case for case (FID-SVC-001,
/// DF-FIDES-2026-0014).
[<RequireQualifiedAccess>]
type PrincipalKind =
    | User
    | Bot
    | Installation

module PrincipalKind =
    let code (kind: PrincipalKind) =
        match kind with
        | PrincipalKind.User -> "user"
        | PrincipalKind.Bot -> "bot"
        | PrincipalKind.Installation -> "installation"

/// A non-human principal: a bot or an App installation (FID-SVC-001). It is a
/// different type from a person's `Principal`, and its text can never equal
/// one: `github-installation:42` and `github-bot:7`, where a person is
/// `github:583231` (`Principal.create` refuses a provider id that would spell
/// one).
type ServicePrincipal = private ServicePrincipal of PrincipalKind * ProviderId * id: string

module ServicePrincipal =
    let private suffix (kind: PrincipalKind) =
        match kind with
        | PrincipalKind.Installation -> Some "-installation"
        | PrincipalKind.Bot -> Some "-bot"
        | PrincipalKind.User -> None

    let private numeric (id: string) =
        id.Length > 0 && id.Length <= 18 && id[0] <> '0' && id |> Seq.forall Char.IsAsciiDigit

    /// The service principal for a provider's numeric installation or bot id;
    /// `None` for the kind `User` (a person is a `Principal`), a provider id
    /// that is not letters, digits and `_`, or an id that is not a positive
    /// integer without leading zeros.
    let create (kind: PrincipalKind) (ProviderId provider as providerId) (id: string) =
        let clean = provider.Length > 0 && provider |> Seq.forall (fun c -> Char.IsAsciiLetterOrDigit c || c = '_')

        match suffix kind with
        | Some _ when clean && numeric id -> Some(ServicePrincipal(kind, providerId, id))
        | _ -> None

    /// `Installation` or `Bot`; never `User`.
    let kind (ServicePrincipal(kind, _, _)) = kind

    let provider (ServicePrincipal(_, provider, _)) = provider

    /// `github-installation:42`. Stable, safe to store, log and compare.
    let value (ServicePrincipal(kind, ProviderId provider, id)) =
        provider + (suffix kind |> Option.defaultValue "") + ":" + id

    let parse (text: string) =
        match text.IndexOf ':' with
        | i when i > 0 ->
            let head, id = text.Substring(0, i), text.Substring(i + 1)

            [ PrincipalKind.Installation; PrincipalKind.Bot ]
            |> List.tryPick (fun kind ->
                suffix kind
                |> Option.filter head.EndsWith
                |> Option.bind (fun s -> create kind (ProviderId(head.Substring(0, head.Length - s.Length))) id))
        | _ -> None

module PrincipalText =
    /// The kind of principal a principal text names: a service principal's
    /// own kind, `User` for a person's `<provider>:<subject>`, and `None` for
    /// text that is neither.
    let kind (text: string) =
        match ServicePrincipal.parse text with
        | Some service -> Some(ServicePrincipal.kind service)
        | None -> Principal.parse text |> Option.map (fun _ -> PrincipalKind.User)

/// How much a permission lets a service do.
[<RequireQualifiedAccess>]
type PermissionLevel =
    | Read
    | Write

module PermissionLevel =
    let code level =
        match level with
        | PermissionLevel.Read -> "read"
        | PermissionLevel.Write -> "write"

    let parse text =
        match text with
        | "read" -> Some PermissionLevel.Read
        | "write" -> Some PermissionLevel.Write
        | _ -> None

    /// Whether `held` covers `needed`: write covers read, never the reverse.
    let covers (held: PermissionLevel) (needed: PermissionLevel) = held = needed || held = PermissionLevel.Write

/// What an installation token reaches: the repositories it names and the
/// permissions, by GitHub's permission names (`contents`, `issues`, ...). A
/// scope always names repositories; "every repository of the installation" is
/// not expressible (FID-SVC-003).
type Scope =
    { Repositories: Set<RepositoryName>
      Permissions: Map<string, PermissionLevel> }

/// Why a requested scope is not acceptable. Each is decided before GitHub is
/// called.
type ScopeRefusal =
    | NoRepositories
    | NoPermissions
    | MalformedPermission of name: string
    | RepositoryNotDeclared of RepositoryName
    | PermissionNotDeclared of name: string
    | PermissionBroaderThanDeclared of name: string
    | RepositoryOutsideInstallation of RepositoryName

module Scope =
    let private wellFormed (name: string) =
        name.Length > 0 && name.Length <= 64 && name |> Seq.forall (fun c -> (c >= 'a' && c <= 'z') || c = '_')

    /// A scope from repository names and `(permission, level)` pairs; the
    /// problems found when it cannot stand on its own.
    let create (repositories: RepositoryName list) (permissions: (string * PermissionLevel) list) =
        let problems =
            [ if repositories.IsEmpty then NoRepositories
              if permissions.IsEmpty then NoPermissions
              yield!
                  permissions
                  |> List.filter (fun (name, _) -> not (wellFormed name))
                  |> List.map (fst >> MalformedPermission) ]

        if problems.IsEmpty then
            Ok
                { Repositories = Set.ofList repositories
                  Permissions = Map.ofList permissions }
        else
            Error problems

    /// Everything in `requested` that `declared` does not cover; empty when
    /// the request is within the declared need (FID-SVC-003).
    let excess (declared: Scope) (requested: Scope) =
        [ yield!
              requested.Repositories
              |> Set.filter (declared.Repositories.Contains >> not)
              |> Set.toList
              |> List.map RepositoryNotDeclared
          yield!
              requested.Permissions
              |> Map.toList
              |> List.choose (fun (name, level) ->
                  match Map.tryFind name declared.Permissions with
                  | None -> Some(PermissionNotDeclared name)
                  | Some held when PermissionLevel.covers held level -> None
                  | Some _ -> Some(PermissionBroaderThanDeclared name)) ]

    let private permissionsJson (permissions: Map<string, PermissionLevel>) =
        JsonWrite.Object(permissions |> Map.toList |> List.map (fun (name, level) -> name, JsonWrite.String(PermissionLevel.code level)))

    let repositoryNames (scope: Scope) = scope.Repositories |> Set.toList |> List.map RepositoryName.value

    /// The scope as audit data: sorted repository names and permission pairs.
    let describe (scope: Scope) =
        repositoryNames scope, scope.Permissions |> Map.toList |> List.map (fun (n, l) -> n, PermissionLevel.code l)

    /// The `access_tokens` request body: repository names (without owner) and
    /// permissions, in a stable order.
    let requestBody (scope: Scope) =
        let names = scope.Repositories |> Set.toList |> List.map (RepositoryName.value >> fun v -> v.Substring(v.IndexOf '/' + 1))

        JsonWrite.render (
            JsonWrite.Object
                [ "repositories", JsonWrite.Array(names |> List.map JsonWrite.String)
                  "permissions", permissionsJson scope.Permissions ]
        )

/// An operation a service performs, with the scope it declared it needs. A
/// token request is checked against it before GitHub is called (FID-SVC-003).
type Operation = private { Name: string; Declared: Scope }

module Operation =
    /// The operation `name` declares `need`. The name is what audit records
    /// show, so it is restricted to a short, log-safe form.
    let create (name: string) (need: Scope) =
        let safe (c: char) = Char.IsAsciiLetterOrDigit c || "-_.:".Contains c

        if name.Length >= 1 && name.Length <= 64 && Seq.forall safe name then
            Some { Name = name; Declared = need }
        else
            None

    let name (operation: Operation) = operation.Name
    let declared (operation: Operation) = operation.Declared

/// The identifiers of a GitHub App installation, with the owner (user or
/// organization login) whose repositories it covers.
type InstallationRef =
    { AppId: string
      InstallationId: int64
      Owner: string }

/// What a service's own runtime holds to act as the installation: the App's
/// private key (from the runtime's secret store, FID-SVC-002) and which
/// installation it acts as.
type ServiceIdentity =
    private
        { Installation: InstallationRef
          Key: AppPrivateKey
          Principal: ServicePrincipal }

module ServiceIdentity =
    /// The identity for an installation and the App's private key; `None`
    /// when the App id or owner is empty or the installation id is not a
    /// positive integer.
    let create (installation: InstallationRef) (key: AppPrivateKey) =
        let present (text: string) = text.Length > 0 && text |> Seq.forall (fun c -> not (Char.IsWhiteSpace c || Char.IsControl c))

        if present installation.AppId && present installation.Owner then
            ServicePrincipal.create PrincipalKind.Installation GitHub.id (string installation.InstallationId)
            |> Option.map (fun principal ->
                { Installation = installation
                  Key = key
                  Principal = principal })
        else
            None

    /// The installation's principal, `github-installation:<id>`.
    let principal (identity: ServiceIdentity) = identity.Principal
    let installation (identity: ServiceIdentity) = identity.Installation
    let key (identity: ServiceIdentity) = identity.Key

/// A minted installation token with exactly what it reaches. It is the only way
/// to hold an installation token, and it names the principal, so every action
/// performed with it can be attributed (FID-SVC-004).
[<StructuredFormatDisplay("{Display}")>]
type InstallationGrant =
    { Token: InstallationToken
      ExpiresAt: DateTimeOffset
      Principal: ServicePrincipal
      Operation: string
      Scope: Scope }

    member this.Display = $"installation grant for {ServicePrincipal.value this.Principal} ({this.Operation})"
    override this.ToString() = this.Display

/// Why a token was not minted. The first group is decided before GitHub is
/// called.
type MintRefusal =
    /// The requested scope is wider than the operation declared (FID-SVC-003), or the repositories
    /// are not the installation's owner's.
    | ScopeRefused of ScopeRefusal list
    /// The private key is not a usable RSA key.
    | KeyUnusable
    /// GitHub rejected the App's signed JWT: wrong key, wrong App id or a clock too far off.
    | KeyRejected
    /// GitHub does not know the installation (removed, suspended or the wrong id).
    | InstallationUnknown
    /// GitHub refused the requested repositories or permissions for this installation.
    | ProviderRefusedScope
    /// GitHub issued a token reaching more than was requested; it was discarded.
    | ScopeWidened
    /// Outage, timeout or rate limit.
    | Unavailable
    | ContractViolation of string

module MintRefusal =
    /// A stable, secret-free code for audit and logs.
    let code (refusal: MintRefusal) =
        match refusal with
        | ScopeRefused _ -> "scope_refused"
        | KeyUnusable -> "key_unusable"
        | KeyRejected -> "key_rejected"
        | InstallationUnknown -> "installation_unknown"
        | ProviderRefusedScope -> "provider_refused_scope"
        | ScopeWidened -> "scope_widened"
        | Unavailable -> "provider_unavailable"
        | ContractViolation _ -> "provider_contract_violation"

/// What a service did, attributed to its principal, and nothing secret
/// (FID-SVC-004): the record has no field a token could occupy.
type ServiceAuditRecord =
    { Principal: ServicePrincipal
      Operation: string
      Action: string
      Repositories: string list
      Permissions: (string * string) list
      Outcome: string
      At: DateTimeOffset }

/// A result together with the audit record of the action that produced it.
type ServiceAudited<'a> = { Result: 'a; Audit: ServiceAuditRecord }

module ServiceAudit =
    /// The action a service performed with a grant, attributed to the grant's
    /// principal. Services record each action they take with the same shape
    /// as the contract records token requests.
    let performed (grant: InstallationGrant) (action: string) (outcome: string) (at: DateTimeOffset) =
        let repositories, permissions = Scope.describe grant.Scope

        { ServiceAuditRecord.Principal = grant.Principal
          Operation = grant.Operation
          Action = action
          Repositories = repositories
          Permissions = permissions
          Outcome = outcome
          At = at }

    /// The audit log line: the principal and its kind, the operation, the
    /// action, the scope, the outcome, the time and the correlation id.
    let line (correlation: string) (record: ServiceAuditRecord) =
        JsonWrite.render (
            JsonWrite.Object
                [ "principal", JsonWrite.String(ServicePrincipal.value record.Principal)
                  "principalKind", JsonWrite.String(PrincipalKind.code (ServicePrincipal.kind record.Principal))
                  "operation", JsonWrite.String record.Operation
                  "action", JsonWrite.String record.Action
                  "repositories", JsonWrite.Array(record.Repositories |> List.map JsonWrite.String)
                  "permissions", JsonWrite.Object(record.Permissions |> List.map (fun (n, l) -> n, JsonWrite.String l))
                  "outcome", JsonWrite.String record.Outcome
                  "at", JsonWrite.String(record.At.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"))
                  "correlationId", JsonWrite.String correlation ]
        )

/// The signed JWT that authenticates the App itself to GitHub (RS256, at most
/// ten minutes, issuer = the App id).
module AppJwt =
    /// How far before `now` the token is dated, for clock skew.
    let skew = TimeSpan.FromSeconds 60.

    /// Lifetime after `now`; GitHub allows at most ten minutes in total.
    let lifetime = TimeSpan.FromMinutes 9.

    let private base64Url (bytes: byte[]) =
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')

    let private part (value: JsonWrite.Value) = value |> JsonWrite.render |> Encoding.UTF8.GetBytes |> base64Url

    /// The JWT for `appId` at `now`, or `None` when the key is not a usable
    /// PEM-encoded RSA key.
    let sign (key: AppPrivateKey) (appId: string) (now: DateTimeOffset) =
        let header = part (JsonWrite.Object [ "alg", JsonWrite.String "RS256"; "typ", JsonWrite.String "JWT" ])

        let payload =
            part (
                JsonWrite.Object
                    [ "iat", JsonWrite.Number((now - skew).ToUnixTimeSeconds())
                      "exp", JsonWrite.Number((now + lifetime).ToUnixTimeSeconds())
                      "iss", JsonWrite.String appId ]
            )

        try
            use rsa = RSA.Create()
            rsa.ImportFromPem(Secret.reveal key)

            let signature =
                rsa.SignData(Encoding.UTF8.GetBytes(header + "." + payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)

            Some(header + "." + payload + "." + base64Url signature)
        with
        | :? CryptographicException
        | :? ArgumentException -> None

/// Installation tokens (FID-SVC-001..004, DF-FIDES-2026-0014 option A). This
/// module is separate from the public exchange: it is compiled after it, and
/// the exchange cannot reference it. Nothing here runs in the browser-facing
/// exchange; a service's own runtime runs it (for example through
/// `Fides.Hosting.Runtime.run`) with the App's private key from its own secret
/// store.
module ServiceToken =
    /// A token with this little time left is not handed out and is minted
    /// afresh (FID-SVC-003).
    let refreshMargin = TimeSpan.FromMinutes 5.

    let private apiHeaders (endpoints: GitHub.Endpoints) =
        [ "Accept", "application/vnd.github+json"
          "X-GitHub-Api-Version", "2022-11-28"
          "User-Agent", endpoints.UserAgent ]

    /// `POST /app/installations/{id}/access_tokens` for exactly `scope`,
    /// authenticated with the App's JWT.
    let request (endpoints: GitHub.Endpoints) (installation: InstallationRef) (jwt: string) (scope: Scope) : ProviderRequest =
        { Method = "POST"
          Url = endpoints.ApiUrl + "/app/installations/" + string installation.InstallationId + "/access_tokens"
          Headers = ("Authorization", "Bearer " + jwt) :: apiHeaders endpoints
          Body = Json(Scope.requestBody scope) }

    /// The scope the request may ask for: it must be within the operation's
    /// declared need and inside the installation's owner. Decided with no I/O.
    let check (installation: InstallationRef) (operation: Operation) (requested: Scope) =
        let outside =
            requested.Repositories
            |> Set.toList
            |> List.filter (fun repository ->
                not (RepositoryName.value repository |> fun v -> v.StartsWith(installation.Owner + "/", StringComparison.OrdinalIgnoreCase)))
            |> List.map RepositoryOutsideInstallation

        Scope.excess (Operation.declared operation) requested @ outside

    let private readScope (root: System.Text.Json.JsonElement) =
        let permissions =
            JsonRead.members "permissions" root
            |> Option.map (
                List.choose (fun (name, value) ->
                    if value.ValueKind = System.Text.Json.JsonValueKind.String then
                        value.GetString() |> Option.ofObj |> Option.bind PermissionLevel.parse |> Option.map (fun l -> name, l)
                    else
                        None)
            )
            |> Option.defaultValue []

        let repositories =
            JsonRead.array "repositories" root
            |> Option.map (
                List.choose (JsonRead.string "full_name" >> Option.bind (RepositoryName.parse >> Result.toOption))
            )

        match JsonRead.string "repository_selection" root, repositories with
        | Some "selected", Some repositories -> Some(Set.ofList repositories, Map.ofList permissions)
        | _ -> None

    /// Reads GitHub's answer. A token that reaches more than was requested is
    /// refused and dropped, not handed on (FID-SVC-003).
    let read (installation: InstallationRef) (requested: Scope) (operation: string) (principal: ServicePrincipal) (received: DateTimeOffset) (outcome: HttpOutcome) =
        match outcome with
        | Failed _ -> Error Unavailable
        | Responded { Status = 401 } -> Error KeyRejected
        | Responded { Status = 404 } -> Error InstallationUnknown
        | Responded { Status = 403 }
        | Responded { Status = 422 } -> Error ProviderRefusedScope
        | Responded response when response.Status = 429 || response.Status >= 500 -> Error Unavailable
        | Responded response when response.Status <> 201 -> Error(ContractViolation $"access_tokens answered {response.Status}")
        | Responded response ->
            let parse root =
                match JsonRead.string "token" root, JsonRead.string "expires_at" root, readScope root with
                | Some token, Some expires, Some(repositories, permissions) when token.Length > 0 ->
                    match DateTimeOffset.TryParse(expires, Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.AssumeUniversal) with
                    | true, expiresAt when expiresAt > received ->
                        let granted = { Repositories = repositories; Permissions = permissions }

                        let wider =
                            not (Set.isSubset repositories requested.Repositories)
                            || permissions
                               |> Map.exists (fun name level ->
                                   match Map.tryFind name requested.Permissions with
                                   | Some held -> not (PermissionLevel.covers held level)
                                   | None -> true)

                        if wider || repositories.IsEmpty then
                            Some(Error ScopeWidened)
                        else
                            Some(
                                Ok
                                    { InstallationGrant.Token = Secret.create token
                                      ExpiresAt = expiresAt
                                      Principal = principal
                                      Operation = operation
                                      Scope = granted }
                            )
                    | _ -> Some(Error(ContractViolation "token expiry is missing or already past"))
                | _ -> Some(Error(ContractViolation "access_tokens response is incomplete"))

            JsonRead.object parse response.Body
            |> Option.defaultValue (Error(ContractViolation "access_tokens response is not a JSON object"))

    /// Mints an installation token for `requested`, an effect the service's
    /// own runtime runs. Refused before GitHub is called when the scope is
    /// wider than the operation declared, and audited whatever the outcome
    /// (FID-SVC-003, FID-SVC-004). No result holds a token on failure.
    let mint
        (endpoints: GitHub.Endpoints)
        (identity: ServiceIdentity)
        (operation: Operation)
        (requested: Scope)
        : Effect<ServiceAudited<Result<InstallationGrant, MintRefusal>>> =
        let principal = ServiceIdentity.principal identity
        let installation = ServiceIdentity.installation identity

        let audited now (result: Result<InstallationGrant, MintRefusal>) =
            let repositories, permissions = Scope.describe requested

            let record: ServiceAuditRecord =
                { Principal = principal
                  Operation = Operation.name operation
                  Action = "mint_installation_token"
                  Repositories = repositories
                  Permissions = permissions
                  Outcome =
                    match result with
                    | Ok _ -> "minted"
                    | Error refusal -> MintRefusal.code refusal
                  At = now }

            { Result = result; Audit = record }

        Effect.effect {
            let! now = Effect.now

            match check installation operation requested with
            | _ :: _ as problems -> return audited now (Error(ScopeRefused problems))
            | [] ->
                match AppJwt.sign (ServiceIdentity.key identity) installation.AppId now with
                | None -> return audited now (Error KeyUnusable)
                | Some jwt ->
                    let! outcome = Effect.send (request endpoints installation jwt requested)
                    let! received = Effect.now

                    return
                        read installation requested (Operation.name operation) principal received outcome
                        |> audited received
        }

/// Presenting a bearer string as a service credential (FID-SVC-001). Typed
/// code cannot confuse a person's `AccessToken` with an `InstallationToken`;
/// this guard is for the untyped edge, where a service's configuration or
/// environment hands over a string.
module ServiceCredential =
    type Refusal =
        | UserToServerToken
        | UserRefreshToken
        | PersonalAccessToken
        | NotAnInstallationToken

    /// An installation token, GitHub's documented `ghs_` form; a person's
    /// user-to-server token (`ghu_`), refresh token (`ghr_`) and personal
    /// access tokens (`ghp_`, `github_pat_`) are refused and named.
    let accept (bearer: string) : Result<InstallationToken, Refusal> =
        let starts (prefix: string) = bearer.StartsWith(prefix, StringComparison.Ordinal)

        if starts "ghs_" && bearer.Length > 4 && bearer |> Seq.forall (fun c -> not (Char.IsWhiteSpace c || Char.IsControl c)) then
            Ok(Secret.create bearer)
        elif starts "ghu_" then Error UserToServerToken
        elif starts "ghr_" then Error UserRefreshToken
        elif starts "ghp_" || starts "github_pat_" then Error PersonalAccessToken
        else Error NotAnInstallationToken

/// Installation tokens are held only until shortly before they expire, and
/// only for the exact scope they were minted for (FID-SVC-003). Pure: callers
/// hold the cache value.
type TokenCache = private TokenCache of Map<string * Scope, InstallationGrant>

module TokenCache =
    let empty = TokenCache Map.empty

    let private key (grant: InstallationGrant) = ServicePrincipal.value grant.Principal, grant.Scope

    /// Keeps a grant; every expired grant is dropped as it is stored.
    let store (now: DateTimeOffset) (grant: InstallationGrant) (TokenCache entries) =
        entries
        |> Map.filter (fun _ g -> g.ExpiresAt > now)
        |> Map.add (key grant) grant
        |> TokenCache

    /// A grant for exactly this principal and scope with more than the refresh
    /// margin left. A token for a wider scope is never returned for a narrower
    /// request, and an expired token is never returned.
    let find (now: DateTimeOffset) (principal: ServicePrincipal) (scope: Scope) (TokenCache entries) =
        Map.tryFind (ServicePrincipal.value principal, scope) entries
        |> Option.filter (fun g -> g.ExpiresAt - now > ServiceToken.refreshMargin)

    let count (TokenCache entries) = entries.Count
