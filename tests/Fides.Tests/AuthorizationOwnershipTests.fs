/// Authorization ownership and data authority (WI-0032). Fides authenticates
/// and owns no authorization decision (FID-AUZ-001); the GitHub App asks for
/// the least it needs and the hosting guide says so (FID-AUZ-010); GitHub's
/// repository permission is the data authority (FID-DATA-002); and the
/// principal Fides supplies reaches the commit (FID-DATA-007). The enforcement
/// inventory of the consuming applications is a document, checked here only
/// for the shape it promises.
module Fides.Tests.AuthorizationOwnershipTests

open System
open System.IO
open System.Reflection
open System.Text.Json
open System.Text.RegularExpressions
open Xunit
open Fides
open Fides.Acceptance.GitHubSimulator
open Fides.Tests.FakeBrowser
open Fides.Tests.Adversarial.ArcaHarness
open Fides.Acceptance.Scenarios

let private declared () =
    RequirementsTraceability.declaredRequirements (RepositoryFiles.read "docs/requirements/FIDES-REQUIREMENTS.md")

// ---------------------------------------------------------------------------
// FID-AUZ-001: the ownership table.

/// The rows of the first table under `heading`: each row's cells, trimmed.
let tableRows (heading: string) (text: string) =
    let start = text.IndexOf heading

    if start < 0 then
        []
    else
        text.Substring(start + heading.Length).Split('\n')
        |> Array.skipWhile (fun line -> not (line.StartsWith "|"))
        |> Array.takeWhile (fun line -> line.StartsWith "|")
        |> Array.skip 2
        |> Array.map (fun line -> line.Trim().Trim('|').Split('|') |> Array.map _.Trim() |> List.ofArray)
        |> List.ofArray

/// The decision records `DF-FIDES-2026-NNNN` a document cites.
let citedDecisions (text: string) =
    Regex.Matches(text, @"DF-FIDES-2026-\d{4}") |> Seq.map _.Value |> Set.ofSeq

let private decisionFile (id: string) =
    Directory.EnumerateFiles(Path.Combine(RepositoryFiles.root (), "research", "decisions"), id + "--*.md") |> Seq.tryHead

let private frontMatter (field: string) (text: string) =
    Regex.Match(text, $@"^{field}: (.*)$", RegexOptions.Multiline) |> fun m -> if m.Success then m.Groups[1].Value.Trim() else ""

/// What is wrong with an ownership table; empty when every decision kind has
/// an owner, an enforcement point and declared requirements.
let ownershipFindings (existing: Set<string>) (text: string) =
    let rows = tableRows "## 2. Ownership table" text

    [ if rows.Length < 8 then $"the ownership table has {rows.Length} rows"
      for row in rows do
          match row with
          | [ kind; owner; enforcement; _; requirements ] ->
              if owner = "" then $"'{kind}' has no owner"
              if enforcement = "" then $"'{kind}' has no enforcement point"
              let ids = RequirementsTraceability.namedRequirements requirements

              // `FID-SVC-*` names a whole family; the family must have declared members.
              let families = Regex.Matches(requirements, @"FID-([A-Z]+)-\*") |> Seq.map _.Groups[1].Value |> List.ofSeq

              if ids.IsEmpty && families.IsEmpty then $"'{kind}' names no requirement"

              for family in families do
                  if not (existing |> Set.exists (fun id -> id.StartsWith $"FID-{family}-")) then $"'{kind}' names the family FID-{family}-*, which has no declared requirement"

              for id in Set.difference ids existing do
                  $"'{kind}' names {id}, which is not declared"
          | other -> $"a row has {other.Length} cells, not 5" ]

/// A decision the document cites that is not in force: not found, or
/// superseded without the document naming what superseded it.
let decisionFindings (readDecision: string -> string option) (text: string) =
    let cited = citedDecisions text

    [ for id in cited do
          match readDecision id with
          | None -> $"{id} is cited but has no record"
          | Some record ->
              match frontMatter "status" record with
              | "accepted" -> ()
              | "superseded" ->
                  let successors = citedDecisions (frontMatter "superseded_by" record)

                  if successors.IsEmpty || Set.intersect successors cited |> Set.isEmpty then
                      $"{id} is superseded and the document does not cite its successor"
              | status -> $"{id} is {status}, not accepted" ]

[<Fact>]
[<Trait("Verifies", "FID-AUZ-001")>]
let ``every decision kind in the ownership table has an owner, an enforcement point and declared requirements, under accepted decisions`` () =
    let document = RepositoryFiles.read "docs/architecture/AUTHORIZATION-OWNERSHIP.md"
    Assert.True((ownershipFindings (declared ()) document).IsEmpty, String.Join("; ", ownershipFindings (declared ()) document))
    Assert.Empty(decisionFindings (fun id -> decisionFile id |> Option.map File.ReadAllText) document)
    Assert.Contains("DF-FIDES-2026-0010", citedDecisions document)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-001")>]
let ``a table row without an owner, an enforcement point or a declared requirement, and a superseded decision, are reported`` () =
    let row (kind: string) (owner: string) (enforcement: string) (requirements: string) =
        $"| {kind} | {owner} | {enforcement} | No | {requirements} |\n"

    let header = "## 2. Ownership table\n\n| Decision kind | Owner | Enforcement point | Bypassable | Requirements |\n|---|---|---|---|---|\n"
    let good = [ 1..8 ] |> List.map (fun n -> row $"kind {n}" "GitHub" "GitHub API" "FID-TB-004") |> String.concat ""
    let existing = set [ "FID-TB-004" ]
    Assert.Empty(ownershipFindings existing (header + good))

    Assert.Equal<string list>([ "'x' has no owner" ], ownershipFindings existing (header + good + row "x" "" "API" "FID-TB-004"))
    Assert.Equal<string list>([ "'x' has no enforcement point" ], ownershipFindings existing (header + good + row "x" "App" "" "FID-TB-004"))
    Assert.Equal<string list>([ "'x' names FID-TB-099, which is not declared" ], ownershipFindings existing (header + good + row "x" "App" "API" "FID-TB-004, FID-TB-099"))
    Assert.Equal<string list>([ "'x' names no requirement" ], ownershipFindings existing (header + good + row "x" "App" "API" "none"))
    Assert.Empty(ownershipFindings existing (header + good + row "x" "App" "API" "FID-TB-*"))
    Assert.Equal<string list>([ "'x' names the family FID-ZZ-*, which has no declared requirement" ], ownershipFindings existing (header + good + row "x" "App" "API" "FID-ZZ-*"))

    let records =
        Map.ofList
            [ "DF-FIDES-2026-0001", "status: superseded\nsuperseded_by: [DF-FIDES-2026-0002]\n"
              "DF-FIDES-2026-0002", "status: accepted\n"
              "DF-FIDES-2026-0003", "status: proposed\n" ]

    let read id = records.TryFind id
    Assert.Equal<string list>([ "DF-FIDES-2026-0001 is superseded and the document does not cite its successor" ], decisionFindings read "DF-FIDES-2026-0001")
    Assert.Empty(decisionFindings read "DF-FIDES-2026-0001 and DF-FIDES-2026-0002")
    Assert.Equal<string list>([ "DF-FIDES-2026-0003 is proposed, not accepted" ], decisionFindings read "DF-FIDES-2026-0003")
    Assert.Equal<string list>([ "DF-FIDES-2026-0009 is cited but has no record" ], decisionFindings read "DF-FIDES-2026-0009")

/// Names that would make a type or member an authorization decision API.
let private decisionNames = set [ "permit"; "deny"; "authorize"; "authorise"; "isallowed"; "ispermitted"; "permits"; "canperform" ]

let private normalise (name: string) =
    let trimmed =
        [ "get_"; "New"; "Is" ]
        |> List.fold (fun (n: string) prefix -> if n.StartsWith(prefix, StringComparison.Ordinal) && n.Length > prefix.Length then n.Substring prefix.Length else n) name

    trimmed.ToLowerInvariant()

/// The one public function that is named like a decision and is not one:
/// `Tenancy.permits` says whether a repository belongs to the active tenant
/// (FID-DATA-004). It takes a tenant view and a repository, never a principal,
/// an action or a role; GitHub still decides access. A second function of
/// that name, or this one taking more, is not covered by this entry.
let private tenantScope = set [ "Fides.Tenancy.permits" ]

/// The public names that look like an authorization decision API, or a
/// request that asks "may this principal do this action to this resource".
let decisionApiFindings (surface: (string * string list) list) =
    [ for typeName, members in surface do
          for name in typeName :: members do
              if decisionNames.Contains(normalise name) && not (tenantScope.Contains $"{typeName}.{name}") then $"{typeName}.{name}"

          let lowered = members |> List.map (fun m -> (normalise m))

          if List.contains "principal" lowered && List.contains "action" lowered && List.contains "resource" lowered then
              $"{typeName} asks principal, action and resource" ]

let private surfaceOf (assembly: Assembly) =
    assembly.GetExportedTypes()
    |> Array.map (fun t ->
        let members =
            t.GetMembers(BindingFlags.Public ||| BindingFlags.Static ||| BindingFlags.Instance ||| BindingFlags.DeclaredOnly)
            |> Array.map _.Name
            |> List.ofArray

        t.FullName |> Option.ofObj |> Option.defaultValue t.Name, members)
    |> List.ofArray

[<Fact>]
[<Trait("Verifies", "FID-AUZ-001")>]
let ``no public type or function of the Fides packages is an authorization decision API`` () =
    let assemblies =
        [ typeof<Principal>.Assembly; typeof<Fides.Client.FidesClient>.Assembly; Assembly.Load "Fides.Arca" ]

    let surface = assemblies |> List.collect surfaceOf
    Assert.True(surface.Length > 50, "the reflection saw almost nothing")
    Assert.True((decisionApiFindings surface).IsEmpty, String.Join("; ", decisionApiFindings surface))

[<Fact>]
[<Trait("Verifies", "FID-AUZ-001")>]
let ``a type that offers a decision, or asks principal, action and resource, would be found`` () =
    Assert.Equal<string list>([ "Policy.Authorize" ], decisionApiFindings [ "Policy", [ "Authorize"; "ToString" ] ])
    Assert.Equal<string list>([ "Fides.Other.permits" ], decisionApiFindings [ "Fides.Other", [ "permits" ] ])
    Assert.Empty(decisionApiFindings [ "Fides.Tenancy", [ "permits" ] ])
    Assert.Equal<string list>([ "Decision.NewDeny" ], decisionApiFindings [ "Decision", [ "NewDeny" ] ])
    Assert.Equal<string list>([ "Request asks principal, action and resource" ], decisionApiFindings [ "Request", [ "get_Principal"; "get_Action"; "get_Resource" ] ])
    Assert.Empty(decisionApiFindings [ "Identity", [ "get_Principal"; "get_Login" ] ])

// ---------------------------------------------------------------------------
// FID-AUZ-010: the GitHub App's permissions, in the guide and in the script.

/// `contents` -> `write` pairs the hosting guide's repository-permissions row states.
let guidePermissions (guide: string) =
    let row = guide.Split('\n') |> Array.tryFind (fun line -> line.StartsWith "| Repository permissions |")

    match row with
    | None -> Map.empty
    | Some line ->
        Regex.Matches(line, @"\*\*([A-Za-z ]+): (Read and write|Read-only|Read)\*\*")
        |> Seq.map (fun m -> m.Groups[1].Value.Trim().ToLowerInvariant(), (if m.Groups[2].Value = "Read and write" then "write" else "read"))
        |> Map.ofSeq

/// Whether the guide says the App has no organization or account permissions.
let guideStatesNoAccountPermissions (guide: string) =
    guide.Split('\n') |> Array.exists (fun line -> line.StartsWith "| Organization and account permissions | None |")

/// The permissions the deployment script's App manifest requests.
let manifestPermissions (script: string) =
    let m = Regex.Match(script, @"""default_permissions"":\{([^}]*)\}")

    if m.Success then
        Regex.Matches(m.Groups[1].Value, @"""([a-z_]+)"":""([a-z]+)""") |> Seq.map (fun p -> p.Groups[1].Value, p.Groups[2].Value) |> Map.ofSeq
    else
        Map.empty

/// How a guide's permission set differs from the manifest's; empty when equal.
let permissionFindings (guide: string) (script: string) =
    let documented = guidePermissions guide
    let requested = manifestPermissions script

    [ for name, access in Map.toList requested do
          match documented.TryFind name with
          | None -> $"the guide omits {name}: {access}"
          | Some other when other <> access -> $"the guide says {name}: {other}, the manifest {access}"
          | Some _ -> ()
      for name, access in Map.toList documented do
          if not (requested.ContainsKey name) then $"the guide lists {name}: {access}, which the manifest does not request"
      if not (guideStatesNoAccountPermissions guide) then "the guide does not say organization and account permissions are None" ]

[<Fact>]
[<Trait("Verifies", "FID-AUZ-010")>]
let ``the hosting guide lists exactly the permissions the App manifest requests: contents write, metadata read, nothing at account level`` () =
    let guide = RepositoryFiles.read "docs/hosting/AWS.md"
    let script = RepositoryFiles.read "scripts/deploy-aws.sh"
    Assert.Equal<Map<string, string>>(Map.ofList [ "contents", "write"; "metadata", "read" ], manifestPermissions script)
    Assert.Empty(permissionFindings guide script)

[<Fact>]
[<Trait("Verifies", "FID-AUZ-010")>]
let ``a guide that lists an extra permission, omits one, or widens one is reported`` () =
    let script = RepositoryFiles.read "scripts/deploy-aws.sh"
    let guide = RepositoryFiles.read "docs/hosting/AWS.md"
    let original = "**Contents: Read and write** (what Arca needs); **Metadata: Read-only** (mandatory)"
    Assert.Contains(original, guide)

    let extra = guide.Replace(original, original + "; **Issues: Read and write**")
    Assert.Equal<string list>([ "the guide lists issues: write, which the manifest does not request" ], permissionFindings extra script)

    let omitted = guide.Replace("; **Metadata: Read-only** (mandatory)", "")
    Assert.Equal<string list>([ "the guide omits metadata: read" ], permissionFindings omitted script)

    let widened = guide.Replace("**Metadata: Read-only**", "**Metadata: Read and write**")
    Assert.Equal<string list>([ "the guide says metadata: write, the manifest read" ], permissionFindings widened script)

    let account = guide.Replace("| Organization and account permissions | None |", "| Organization and account permissions | Members: Read |")
    Assert.Equal<string list>([ "the guide does not say organization and account permissions are None" ], permissionFindings account script)

    // And the script side: a manifest asking for more than the guide says.
    let greedy = script.Replace("\"contents\":\"write\",\"metadata\":\"read\"", "\"contents\":\"write\",\"metadata\":\"read\",\"administration\":\"write\"")
    Assert.Equal<string list>([ "the guide omits administration: write" ], permissionFindings guide greedy)

// ---------------------------------------------------------------------------
// FID-DATA-007: the principal Fides supplies is what Arca writes into the commit.

let private principalOf (user: User) =
    Principal.create (ProviderId "github") (string user.Id) |> Option.map Principal.value |> Option.defaultValue ""

let private operationBy (actor: string) =
    let namespace' = namespaceAt "acme/data"
    let path = relativePath "records/invoice-1.json"

    let metadata: Arca.OperationMetadata =
        { Summary = "issue invoice"
          Actor = { Kind = Arca.ActorKind.Human; Id = Arca.ActorId.create actor |> Result.defaultWith (fun e -> failwith $"{e}") }
          ProviderIdentity = None
          ExecutionId = None
          CorrelationId = Arca.CorrelationId.create "corr-1" |> Result.defaultWith (fun e -> failwith $"{e}")
          IdempotencyKey = Arca.IdempotencyKey.create "key-00000001" |> Result.defaultWith (fun e -> failwith $"{e}") }

    namespace', Arca.Operation.create namespace' metadata [ Arca.Change.Create(path, "{\"total\":1}") ] |> Result.defaultWith (fun e -> failwith $"{e}")

[<Fact>]
[<Trait("Verifies", "FID-DATA-007")>]
let ``a write by a signed-in principal reaches GitHub as a commit that names the principal as its actor`` () =
    let github = Github(initial epoch |> grantRead "acme/data" octocat)
    github.Contents <- Map.ofList [ "acme/data", Map.empty ]
    let _, client = signedIn github octocat
    let principal = principalOf octocat
    Assert.Equal("github:583231", principal)

    let namespace', operation = operationBy principal
    let message = Arca.Commit.message operation
    Assert.Contains("Arca-Actor: github:583231", message)

    let storage = storage github (Fides.Arca.TokenBridge.ofClient client) "acme/data"
    let receipt = storage.Commit operation |> Async.RunSynchronously
    ignore namespace'
    Assert.True(Result.isOk receipt, sprintf "%A" receipt)

    // What GitHub received: the commit's message, with the principal and no login or name.
    let sent =
        github.Sent
        |> List.filter (fun r -> r.Method = "POST" && r.Url.EndsWith "/git/commits")
        |> List.exactlyOne

    use body = JsonDocument.Parse sent.Body
    let commitMessage = body.RootElement.GetProperty("message").GetString() |> Option.ofObj |> Option.defaultValue ""
    Assert.Contains("Arca-Actor: github:583231", commitMessage)
    Assert.DoesNotContain(octocat.Login, commitMessage.Replace("octocat's", ""))
    Assert.DoesNotContain(octocat.Name, commitMessage)

[<Fact>]
[<Trait("Verifies", "FID-DATA-007")>]
let ``a login, an e-mail address or a display name is refused as the actor, so only the principal can be recorded`` () =
    for text in [ "octocat@example.com"; "The Octocat"; "octo cat"; ""; String('a', 129) ] do
        Assert.True(Result.isError (Arca.ActorId.create text), $"'{text}' was accepted as an actor id")

    Assert.True(Result.isOk (Arca.ActorId.create (principalOf octocat)))

// ---------------------------------------------------------------------------
// FID-DATA-002: GitHub, not Fides, is the data authority.

[<Fact>]
[<Trait("Verifies", "FID-DATA-002")>]
let ``the authority table names GitHub for the repository check and Fides takes no part in it`` () =
    let architecture = RepositoryFiles.read "docs/architecture/SECURITY-ARCHITECTURE.md"
    let rows = tableRows "## 3. Authority for each permission check" architecture
    let repositoryRow = rows |> List.find (fun row -> row.Head.StartsWith "Can this token read or write repository")

    match repositoryRow with
    | [ _; authoritative; fides; _ ] ->
        Assert.Equal("GitHub", authoritative)
        Assert.StartsWith("Never re-implements", fides)
    | other -> failwith $"unexpected row {other}"

    // Nothing in the Fides packages reads or writes a repository's contents: the only
    // GitHub calls Fides's code makes are the exchange's token, user and installation
    // reach checks (FID-TB-004), never `contents`.
    let sources =
        Directory.EnumerateFiles(Path.Combine(RepositoryFiles.root (), "src"), "*.fs", SearchOption.AllDirectories)
        |> Seq.filter (fun p -> not (p.Contains "/obj/" || p.Contains "/bin/"))
        |> Seq.map File.ReadAllText
        |> String.concat "\n"

    Assert.DoesNotMatch(@"/contents/", sources)

// ---------------------------------------------------------------------------
// The inventory keeps the shape it promises (FID-AUZ-002 stays missing: no test claims it).

[<Fact>]
let ``the enforcement-point inventory covers every consuming application, uses only the three classes and names its sources`` () =
    let text = RepositoryFiles.read "docs/architecture/ENFORCEMENT-POINT-INVENTORY.md"

    for application in [ "## 3. Chrona"; "## 4. Summa"; "## 5. Signal" ] do
        Assert.Contains(application, text)

    for commit in [ "c0bd2df"; "e93993f"; "ffb69fc" ] do
        Assert.Contains(commit, text)

    let classes = set [ "repository-enforced"; "advisory"; "server-enforced" ]

    for heading in [ "## 3. Chrona"; "## 4. Summa"; "## 5. Signal" ] do
        let rows = tableRows heading text
        Assert.NotEmpty rows

        for row in rows do
            Assert.Equal(5, row.Length)
            let cls = row |> List.last
            let first = (cls.Split(' ')[0]).Trim()
            Assert.True(classes.Contains first, $"'{cls}' is not a class")
            Assert.NotEmpty(row[3])

    // Every requirement it cites exists.
    Assert.Empty(Set.difference (RequirementsTraceability.namedRequirements text) (declared ()))
