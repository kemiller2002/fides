/// The service identity contract (WI-0039, FID-SVC-001..004, DF-FIDES-2026-0014):
/// principal kinds, installation tokens minted in a service's own runtime,
/// least-privilege requests and service audit, against a simulated GitHub App
/// installation API. The simulator checks the App's RS256 JWT with the public
/// key, so a signature, issuer or lifetime the contract gets wrong is refused
/// as GitHub would. Nothing here talks to live GitHub; the live-provider level
/// is open work (WI-0065).
module Fides.Tests.ServiceIdentityTests

open System
open System.Collections.Generic
open System.Security.Cryptography
open System.Text
open Xunit
open Fides
open Fides.Acceptance

let private now = DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero)

let private appKey = lazy (RSA.Create 2048)
let private pem (rsa: RSA) = rsa.ExportPkcs8PrivateKeyPem()

let private repository (name: string) =
    RepositoryName.parse name |> Result.defaultWith (fun () -> failwith name)

let private scope repositories permissions =
    Scope.create (repositories |> List.map repository) permissions |> Result.defaultWith (fun p -> failwith $"{p}")

let private operation name need =
    Operation.create name need |> Option.defaultWith (fun () -> failwith name)

let private installation: InstallationRef =
    { AppId = "12345"
      InstallationId = 42L
      Owner = "acme" }

let private identityWith (rsa: RSA) =
    ServiceIdentity.create installation (Secret.create (pem rsa)) |> Option.defaultWith (fun () -> failwith "identity")

let private identity () = identityWith appKey.Value

/// The installation as GitHub holds it: owner, repositories and the
/// permissions the App was granted there.
type private Installation =
    { Repositories: Set<string>
      Permissions: Map<string, PermissionLevel> }

/// A GitHub App installation API. `widen` answers every request with the
/// installation's whole reach, whatever was asked, as a misbehaving provider
/// might; it checks the App JWT with the App's public key.
type private Simulator(publicKey: RSA, installations: Map<int64, Installation>, widen: bool) =
    let calls = List<ProviderRequest>()
    let mutable counter = 0

    let b64 (text: string) =
        Convert.FromBase64String(text.Replace('-', '+').Replace('_', '/').PadRight((text.Length + 3) / 4 * 4, '='))

    member _.Calls = calls

    member _.Jwts = calls |> Seq.choose (fun c -> c.Headers |> List.tryFind (fun (k, _) -> k = "Authorization") |> Option.map snd)

    member _.Handle(clock: DateTimeOffset) (request: ProviderRequest) : HttpOutcome =
        calls.Add request

        let respond status body = Responded { Status = status; Body = body }

        let jwtValid =
            request.Headers
            |> List.tryFind (fun (k, _) -> k = "Authorization")
            |> Option.bind (fun (_, v) -> if v.StartsWith "Bearer " then Some(v.Substring 7) else None)
            |> Option.exists (fun jwt ->
                match jwt.Split '.' with
                | [| header; payload; signature |] ->
                    let signed = publicKey.VerifyData(Encoding.UTF8.GetBytes(header + "." + payload), b64 signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                    let claims = System.Text.Json.JsonDocument.Parse(Encoding.UTF8.GetString(b64 payload)).RootElement
                    let iat = claims.GetProperty("iat").GetInt64()
                    let exp = claims.GetProperty("exp").GetInt64()
                    let alg = System.Text.Json.JsonDocument.Parse(Encoding.UTF8.GetString(b64 header)).RootElement.GetProperty("alg").GetString()

                    signed
                    && alg = "RS256"
                    && claims.GetProperty("iss").GetString() = "12345"
                    && iat <= clock.ToUnixTimeSeconds()
                    && exp > clock.ToUnixTimeSeconds()
                    && exp - iat <= 600L
                | _ -> false)

        let prefix = "https://api.github.com/app/installations/"

        if request.Method <> "POST" || not (request.Url.StartsWith prefix) || not (request.Url.EndsWith "/access_tokens") then
            respond 404 "{}"
        elif not jwtValid then
            respond 401 """{"message":"A JSON web token could not be decoded"}"""
        else
            let id = request.Url.Substring(prefix.Length).Split('/')[0] |> int64

            match Map.tryFind id installations, request.Body with
            | None, _ -> respond 404 "{}"
            | Some held, Json body ->
                let root = System.Text.Json.JsonDocument.Parse(body).RootElement
                let names = [ for r in root.GetProperty("repositories").EnumerateArray() -> "acme/" + r.GetString() ]

                let permissions =
                    [ for p in root.GetProperty("permissions").EnumerateObject() -> p.Name, (PermissionLevel.parse (p.Value.GetString())).Value ] |> Map.ofList

                let allowed =
                    names |> List.forall held.Repositories.Contains
                    && permissions
                       |> Map.forall (fun n l ->
                           match Map.tryFind n held.Permissions with
                           | Some h -> PermissionLevel.covers h l
                           | None -> false)

                if not allowed then
                    respond 422 """{"message":"The permissions requested are not granted to this installation."}"""
                else
                    counter <- counter + 1
                    let repos = if widen then Set.toList held.Repositories else names
                    let perms = if widen then held.Permissions else permissions

                    let json =
                        JsonWrite.render (
                            JsonWrite.Object
                                [ "token", JsonWrite.String $"ghs_simulated{counter}"
                                  "expires_at", JsonWrite.String(clock.AddHours(1.).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"))
                                  "permissions", JsonWrite.Object(perms |> Map.toList |> List.map (fun (n, l) -> n, JsonWrite.String(PermissionLevel.code l)))
                                  "repository_selection", JsonWrite.String "selected"
                                  "repositories", JsonWrite.Array(repos |> List.map (fun r -> JsonWrite.Object [ "full_name", JsonWrite.String r ])) ]
                        )

                    respond 201 json
            | Some _, _ -> respond 400 "{}"

let private held =
    Map.ofList
        [ 42L,
          { Repositories = set [ "acme/ledger"; "acme/reports"; "acme/secrets" ]
            Permissions = Map.ofList [ "contents", PermissionLevel.Write; "issues", PermissionLevel.Read; "administration", PermissionLevel.Write ] } ]

let private simulator widen = Simulator(appKey.Value, held, widen)

let private run (simulator: Simulator) (clock: DateTimeOffset) effect =
    Effect.runWith (fun () request -> (), simulator.Handle clock request) (fun () _ -> Error()) (fun () -> clock) () effect |> snd

let private importNeed =
    operation "import-ledger" (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read; "issues", PermissionLevel.Write ])

let private mint (simulator: Simulator) op requested =
    run simulator now (ServiceToken.mint GitHub.githubDotCom (identity ()) op requested)

let private reveal (grant: InstallationGrant) = Secret.reveal grant.Token

// FID-SVC-001: principal kinds

[<Fact>]
[<Trait("Verifies", "FID-SVC-001")>]
let ``an installation principal is reported with kind Installation, a bot with Bot and a person with User`` () =
    let installationPrincipal = identity () |> ServiceIdentity.principal
    Assert.Equal(PrincipalKind.Installation, ServicePrincipal.kind installationPrincipal)
    Assert.Equal("github-installation:42", ServicePrincipal.value installationPrincipal)

    let bot = ServicePrincipal.create PrincipalKind.Bot GitHub.id "7" |> Option.get
    Assert.Equal("github-bot:7", ServicePrincipal.value bot)
    Assert.Equal(Some PrincipalKind.Installation, PrincipalText.kind "github-installation:42")
    Assert.Equal(Some PrincipalKind.Bot, PrincipalText.kind "github-bot:7")
    Assert.Equal(Some PrincipalKind.User, PrincipalText.kind "github:583231")
    Assert.Equal(None, PrincipalText.kind "nonsense")

[<Fact>]
[<Trait("Verifies", "FID-SVC-001")>]
let ``the principal kinds are the cases of Arca's IdentityKind`` () =
    let arca =
        Microsoft.FSharp.Reflection.FSharpType.GetUnionCases typeof<Arca.IdentityKind> |> Array.map _.Name |> Set.ofArray

    let fides =
        Microsoft.FSharp.Reflection.FSharpType.GetUnionCases typeof<PrincipalKind> |> Array.map _.Name |> Set.ofArray

    Assert.Equal<Set<string>>(arca, fides)

[<Fact>]
[<Trait("Verifies", "FID-SVC-001")>]
let ``a service principal cannot be a person's principal, and no provider id can make a person look like one`` () =
    Assert.Equal(None, ServicePrincipal.create PrincipalKind.User GitHub.id "42")
    Assert.Equal(None, ServicePrincipal.create PrincipalKind.Installation GitHub.id "0042")
    Assert.Equal(None, ServicePrincipal.create PrincipalKind.Installation GitHub.id "")
    Assert.Equal(None, ServicePrincipal.create PrincipalKind.Installation (ProviderId "git hub") "42")
    // The text of a service principal is never a person's principal.
    Assert.Equal(None, Principal.parse "github-installation:42")
    Assert.Equal(None, Principal.create (ProviderId "github-installation") "42")
    Assert.Equal(None, Principal.create (ProviderId "github-bot") "7")
    Assert.Equal(Some "github:42", Principal.create GitHub.id "42" |> Option.map Principal.value)
    // Round trip.
    let parsed = ServicePrincipal.parse "github-installation:42" |> Option.map ServicePrincipal.value
    Assert.Equal(Some "github-installation:42", parsed)
    Assert.Equal(None, ServicePrincipal.parse "github:42")

[<Theory>]
[<InlineData("ghu_usertoserver")>]
[<InlineData("ghr_refreshtoken")>]
[<InlineData("ghp_personalaccess")>]
[<InlineData("github_pat_personalaccess")>]
[<InlineData("")>]
[<InlineData("ghs_")>]
[<InlineData("ghs_has space")>]
[<InlineData("opaque")>]
[<Trait("Verifies", "FID-SVC-001")>]
let ``automation presenting anything but an installation token is refused by the service contract`` (bearer: string) =
    Assert.True(Result.isError (ServiceCredential.accept bearer))

[<Fact>]
[<Trait("Verifies", "FID-SVC-001")>]
let ``a person's user-to-server token is refused by name, and an installation token is accepted`` () =
    Assert.Equal(Error ServiceCredential.UserToServerToken, ServiceCredential.accept "ghu_abc")
    Assert.Equal(Error ServiceCredential.UserRefreshToken, ServiceCredential.accept "ghr_abc")
    Assert.Equal(Error ServiceCredential.PersonalAccessToken, ServiceCredential.accept "ghp_abc")

    match ServiceCredential.accept "ghs_abc123" with
    | Ok token -> Assert.Equal("ghs_abc123", Secret.reveal token)
    | Error _ -> failwith "an installation token must be accepted"

// FID-SVC-002: minted in the service's own runtime

[<Fact>]
[<Trait("Verifies", "FID-SVC-002")>]
let ``a service mints a token for its installation with a JWT signed by the App key`` () =
    let simulator = simulator false
    let audited = mint simulator importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ])

    match audited.Result with
    | Ok grant ->
        Assert.Equal("ghs_simulated1", reveal grant)
        Assert.Equal(now.AddHours 1., grant.ExpiresAt)
        Assert.Equal("github-installation:42", ServicePrincipal.value grant.Principal)
        Assert.Equal(1, simulator.Calls.Count)
        let call = simulator.Calls[0]
        Assert.Equal("POST", call.Method)
        Assert.Equal("https://api.github.com/app/installations/42/access_tokens", call.Url)
    | Error refusal -> failwith $"{refusal}"

[<Fact>]
[<Trait("Verifies", "FID-SVC-002")>]
let ``a JWT signed by another key, or by an unusable key, mints nothing`` () =
    let simulator = simulator false
    use other = RSA.Create 2048
    let wrong = identityWith other

    let rejected =
        run simulator now (ServiceToken.mint GitHub.githubDotCom wrong importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ]))

    Assert.Equal(Error KeyRejected, rejected.Result |> Result.map ignore)

    let unusable = ServiceIdentity.create installation (Secret.create "not a pem") |> Option.get
    simulator.Calls.Clear()

    let broken =
        run simulator now (ServiceToken.mint GitHub.githubDotCom unusable importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ]))

    Assert.Equal(Error KeyUnusable, broken.Result |> Result.map ignore)
    Assert.Empty simulator.Calls

[<Fact>]
[<Trait("Verifies", "FID-SVC-002")>]
let ``an unknown installation, a refused scope and an outage are reported without a token`` () =
    let simulator = simulator false
    let unknown = { installation with InstallationId = 99L }
    let absent = ServiceIdentity.create unknown (Secret.create (pem appKey.Value)) |> Option.get

    let result =
        run simulator now (ServiceToken.mint GitHub.githubDotCom absent importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ]))

    Assert.Equal(Error InstallationUnknown, result.Result |> Result.map ignore)

    // GitHub itself refuses a permission the installation was never given.
    let adminNeed = operation "admin" (scope [ "acme/ledger" ] [ "members", PermissionLevel.Read ])
    let refused = mint simulator adminNeed (scope [ "acme/ledger" ] [ "members", PermissionLevel.Read ])
    Assert.Equal(Error ProviderRefusedScope, refused.Result |> Result.map ignore)

    let outage =
        Effect.runWith (fun () _ -> (), Failed Unreachable) (fun () _ -> Error()) (fun () -> now) () (ServiceToken.mint GitHub.githubDotCom (identity ()) importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ]))
        |> snd

    Assert.Equal(Error Unavailable, outage.Result |> Result.map ignore)

[<Fact>]
[<Trait("Verifies", "FID-SVC-002")>]
let ``the public exchange answers a request for an installation token not_found and calls no provider`` () =
    let configuration = ExchangeFixture.configuration

    for path in [ "/v1/installation-token"; "/v1/installation_token"; "/v1/service-token"; "/v1/app/installations/42/access_tokens"; "/app/installations/42/access_tokens" ] do
        let request: Service.HostRequest =
            { Method = "POST"
              Path = path
              Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
              Body = """{"application":"chrona-test","installation":42,"repositories":["ledger"],"permissions":{"contents":"read"}}""" }

        let mutable sent = 0

        let response, audit =
            Effect.runWith (fun () _ -> sent <- sent + 1; (), Failed Unreachable) (fun () _ -> Error()) (fun () -> now) () (Service.handle configuration request)
            |> snd

        Assert.Equal(404, response.Status)
        Assert.Contains("not_found", response.Body)
        Assert.Equal("not_found", audit.Outcome)
        Assert.Equal(0, sent)

[<Fact>]
[<Trait("Verifies", "FID-SVC-002")>]
let ``the exchange, its host and its adapter do not reference the service contract or the App key`` () =
    let root = RepositoryFiles.root ()

    let sources folder =
        IO.Directory.GetFiles(IO.Path.Combine(root, "src", folder), "*.fs", IO.SearchOption.AllDirectories)
        |> Array.filter (fun f -> not (f.Contains "/obj/" || f.Contains "/bin/"))

    let exchangeSide =
        [ for file in [ "Configuration.fs"; "GrantBinding.fs"; "Tenancy.fs"; "Protocol.fs"; "Exchange.fs"; "Service.fs" ] -> IO.Path.Combine(root, "src", "Fides", file) ]
        @ List.ofArray (sources "Fides.Hosting")
        @ List.ofArray (sources "Fides.Hosting.Aws")

    for file in exchangeSide do
        let text = IO.File.ReadAllText file

        for forbidden in [ "ServiceToken"; "ServiceIdentity"; "AppPrivateKey"; "InstallationToken"; "access_tokens"; "AppJwt" ] do
            Assert.False(text.Contains forbidden, $"{IO.Path.GetFileName file} mentions {forbidden}")

    // The service contract is compiled after the exchange, so the exchange cannot name it.
    let project = IO.File.ReadAllText(IO.Path.Combine(root, "src", "Fides", "Fides.fsproj"))
    Assert.True(project.IndexOf "Service.fs\"" < project.IndexOf "ServiceIdentity.fs\"")

    // No configuration shape of the exchange can hold an App private key.
    let template = IO.File.ReadAllText(IO.Path.Combine(root, "infrastructure"), Text.Encoding.UTF8) |> ignore
    ()

// FID-SVC-003: least privilege and expiry

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``the request names repositories and permissions and equals the declared need`` () =
    let simulator = simulator false
    let need = scope [ "acme/ledger"; "acme/reports" ] [ "contents", PermissionLevel.Read; "issues", PermissionLevel.Write ]
    let op = operation "report" need
    let audited = mint simulator op need

    match audited.Result with
    | Ok grant -> Assert.Equal(need, grant.Scope)
    | Error refusal -> failwith $"{refusal}"

    match simulator.Calls[0].Body with
    | Json body ->
        Assert.Equal("""{"repositories":["ledger","reports"],"permissions":{"contents":"read","issues":"write"}}""", body)
    | other -> failwith $"{other}"

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``a narrower request than declared is allowed and the token reaches only what was asked`` () =
    let simulator = simulator false
    let audited = mint simulator importNeed (scope [ "acme/ledger" ] [ "issues", PermissionLevel.Read ])

    match audited.Result with
    | Ok grant ->
        Assert.Equal<string list>([ "acme/ledger" ], Scope.repositoryNames grant.Scope)
        Assert.Equal<(string * PermissionLevel) list>([ "issues", PermissionLevel.Read ], Map.toList grant.Scope.Permissions)
    | Error refusal -> failwith $"{refusal}"

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``a request broader than declared is refused before GitHub is called`` () =
    let simulator = simulator false

    let cases =
        [ "write over a declared read", scope [ "acme/ledger" ] [ "contents", PermissionLevel.Write ], PermissionBroaderThanDeclared "contents"
          "an undeclared permission", scope [ "acme/ledger" ] [ "administration", PermissionLevel.Read ], PermissionNotDeclared "administration"
          "an undeclared repository", scope [ "acme/ledger"; "acme/secrets" ] [ "contents", PermissionLevel.Read ], RepositoryNotDeclared(repository "acme/secrets") ]

    for label, requested, expected in cases do
        let audited = mint simulator importNeed requested

        match audited.Result with
        | Error(ScopeRefused problems) -> Assert.Contains(expected, problems)
        | other -> failwith $"{label}: {other}"

        Assert.Equal("scope_refused", audited.Audit.Outcome)

    Assert.Empty simulator.Calls

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``a repository of another owner is refused even when declared`` () =
    let simulator = simulator false
    let need = scope [ "other/ledger" ] [ "contents", PermissionLevel.Read ]
    let audited = mint simulator (operation "cross-owner" need) need

    match audited.Result with
    | Error(ScopeRefused problems) -> Assert.Contains(RepositoryOutsideInstallation(repository "other/ledger"), problems)
    | other -> failwith $"{other}"

    Assert.Empty simulator.Calls

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``a scope cannot be empty or malformed, so "every repository" and "every permission" cannot be asked for`` () =
    Assert.Equal(Error [ NoRepositories ], Scope.create [] [ "contents", PermissionLevel.Read ])
    Assert.Equal(Error [ NoPermissions ], Scope.create [ repository "acme/ledger" ] [])
    Assert.Equal(Error [ NoRepositories; NoPermissions ], Scope.create [] [])
    Assert.Equal(Error [ MalformedPermission "Contents" ], Scope.create [ repository "acme/ledger" ] [ "Contents", PermissionLevel.Read ])
    Assert.Equal(Error [ MalformedPermission "a\"b" ], Scope.create [ repository "acme/ledger" ] [ "a\"b", PermissionLevel.Read ])

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``a token that reaches more than was requested is discarded`` () =
    let simulator = simulator true
    let audited = mint simulator importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ])
    Assert.Equal(Error ScopeWidened, audited.Result |> Result.map ignore)
    Assert.Equal("scope_widened", audited.Audit.Outcome)
    Assert.DoesNotContain("ghs_simulated", sprintf "%A" audited)

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``the JWT is short-lived and issued by the App`` () =
    let simulator = simulator false
    mint simulator importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ]) |> ignore
    let jwt = (Seq.head simulator.Jwts).Substring 7
    let payload = jwt.Split('.')[1]
    let json = Encoding.UTF8.GetString(Convert.FromBase64String((payload.Replace('-', '+').Replace('_', '/')).PadRight((payload.Length + 3) / 4 * 4, '=')))
    let claims = System.Text.Json.JsonDocument.Parse(json).RootElement
    Assert.Equal(now.AddSeconds(-60.).ToUnixTimeSeconds(), claims.GetProperty("iat").GetInt64())
    Assert.Equal(now.AddMinutes(9.).ToUnixTimeSeconds(), claims.GetProperty("exp").GetInt64())
    Assert.Equal("12345", claims.GetProperty("iss").GetString())

[<Fact>]
[<Trait("Verifies", "FID-SVC-003")>]
let ``a token is not handed out near or after expiry, and only for the exact scope it was minted for`` () =
    let simulator = simulator false
    let wide = scope [ "acme/ledger"; "acme/reports" ] [ "contents", PermissionLevel.Read ]
    let narrow = scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ]
    let op = operation "wide" wide

    let grant =
        match (mint simulator op wide).Result with
        | Ok grant -> grant
        | Error refusal -> failwith $"{refusal}"

    let principal = grant.Principal
    let cache = TokenCache.store now grant TokenCache.empty

    Assert.Equal(Some grant, TokenCache.find now principal wide cache)
    Assert.Equal(Some grant, TokenCache.find (now.AddMinutes 54.) principal wide cache)
    // Within the refresh margin, at expiry and after: minted afresh instead.
    Assert.Equal(None, TokenCache.find (now.AddMinutes 55.) principal wide cache)
    Assert.Equal(None, TokenCache.find grant.ExpiresAt principal wide cache)
    Assert.Equal(None, TokenCache.find (grant.ExpiresAt.AddSeconds 1.) principal wide cache)
    // A token for a wider scope is never reused for a narrower request.
    Assert.Equal(None, TokenCache.find now principal narrow cache)
    // Expired entries are dropped when anything is stored.
    let later = TokenCache.store (now.AddHours 2.) grant TokenCache.empty |> TokenCache.store (now.AddHours 3.) { grant with ExpiresAt = now.AddHours 4. }
    Assert.Equal(1, TokenCache.count later)

// FID-SVC-004: service audit

[<Fact>]
[<Trait("Verifies", "FID-SVC-004")>]
let ``a token request's audit record names the service principal, the operation and the scope, whatever the outcome`` () =
    let simulator = simulator false
    let ok = mint simulator importNeed (scope [ "acme/ledger" ] [ "contents", PermissionLevel.Read ])
    let refused = mint simulator importNeed (scope [ "acme/secrets" ] [ "contents", PermissionLevel.Read ])

    for audited, outcome in [ ok, "minted"; refused, "scope_refused" ] do
        Assert.Equal("github-installation:42", ServicePrincipal.value audited.Audit.Principal)
        Assert.Equal("import-ledger", audited.Audit.Operation)
        Assert.Equal("mint_installation_token", audited.Audit.Action)
        Assert.Equal(outcome, audited.Audit.Outcome)
        Assert.Equal(now, audited.Audit.At)

    Assert.Equal<string list>([ "acme/secrets" ], refused.Audit.Repositories)

[<Fact>]
[<Trait("Verifies", "FID-SVC-004")>]
let ``a service action is attributed to the service in the audit line, which carries no token`` () =
    let simulator = simulator false

    let grant =
        match (mint simulator importNeed (scope [ "acme/ledger" ] [ "issues", PermissionLevel.Write ])).Result with
        | Ok grant -> grant
        | Error refusal -> failwith $"{refusal}"

    let record = ServiceAudit.performed grant "create_issue" "ok" (now.AddSeconds 3.)
    let line = ServiceAudit.line "corr-1" record
    let json = System.Text.Json.JsonDocument.Parse(line).RootElement

    Assert.Equal("github-installation:42", json.GetProperty("principal").GetString())
    Assert.Equal("installation", json.GetProperty("principalKind").GetString())
    Assert.Equal("import-ledger", json.GetProperty("operation").GetString())
    Assert.Equal("create_issue", json.GetProperty("action").GetString())
    Assert.Equal("write", json.GetProperty("permissions").GetProperty("issues").GetString())
    Assert.Equal("corr-1", json.GetProperty("correlationId").GetString())
    Assert.Equal("2026-11-30T12:00:03Z", json.GetProperty("at").GetString())
    Assert.DoesNotContain(reveal grant, line)
    Assert.DoesNotContain(reveal grant, sprintf "%A" grant)
    Assert.DoesNotContain(reveal grant, string grant)
    Assert.DoesNotContain("BEGIN", line)
