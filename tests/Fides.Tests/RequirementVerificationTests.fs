/// Requirement coverage is evaluated by Dokimos in CI (FID-TEST-014, WI-0034).
/// The UI requirements live in a Praxis requirement catalogue, are compiled
/// into a verification manifest, and are verified by `dokimos verification
/// requirements`. These tests keep the catalogue, the manifest and the pinned
/// Dokimos honest: the manifest is what the catalogue compiles to, every
/// requirement exists, the pin is a release that has the verifier, and no UI
/// requirement is claimed verified while no browser observation exists.
module Fides.Tests.RequirementVerificationTests

open System
open System.IO
open System.Security.Cryptography
open System.Text
open System.Text.Json
open System.Text.RegularExpressions
open Xunit

let private catalogPath = "requirements/ui-catalog.json"
let private manifestPath = "requirements/ui-verification-manifest.json"

/// The verification level a check belongs to (Praxis requirement catalogue).
let levelOf (check: string) =
    match check with
    | "mapped"
    | "exists" -> Some "V1"
    | "visible"
    | "accessible" -> Some "V2"
    | "editable"
    | "enter"
    | "select"
    | "activate" -> Some "V3"
    | "validation"
    | "rejects"
    | "outcome" -> Some "V4"
    | "save"
    | "reload"
    | "update"
    | "isolation" -> Some "V5"
    | _ -> None

/// The SHA-256 of a catalogue's text with line endings normalised to LF, the
/// digest the manifest records.
let catalogDigest (text: string) =
    text.Replace("\r\n", "\n") |> Encoding.UTF8.GetBytes |> SHA256.HashData |> Convert.ToHexString |> _.ToLowerInvariant()

let private strings (element: JsonElement) (name: string) =
    element.GetProperty(name).EnumerateArray() |> Seq.map (fun v -> v.GetString() |> Option.ofObj |> Option.defaultValue "") |> List.ofSeq

let private text (element: JsonElement) (name: string) =
    element.GetProperty(name).GetString() |> Option.ofObj |> Option.defaultValue ""

/// The obligation IDs a catalogue requires, from its verification lists.
let expectedObligations (catalogJson: string) =
    use catalog = JsonDocument.Parse catalogJson

    catalog.RootElement.GetProperty("requirements").EnumerateArray()
    |> Seq.collect (fun r ->
        let id = text r "id"

        strings r "verification"
        |> List.choose (fun check -> levelOf check |> Option.map (fun level -> $"{id}/{level}/{check}")))
    |> Set.ofSeq

/// The obligation IDs a manifest carries.
let manifestObligations (manifestJson: string) =
    use manifest = JsonDocument.Parse manifestJson

    manifest.RootElement.GetProperty("requirements").EnumerateArray()
    |> Seq.collect (fun r -> r.GetProperty("obligations").EnumerateArray() |> Seq.map (fun o -> text o "id"))
    |> Set.ofSeq

/// Why a manifest is not the compilation of a catalogue; empty when current.
let manifestFindings (catalogText: string) (manifestJson: string) =
    use manifest = JsonDocument.Parse manifestJson
    let recorded = text (manifest.RootElement.GetProperty "source") "catalogSha256"

    [ if recorded <> catalogDigest catalogText then "catalog-changed"
      if expectedObligations catalogText <> manifestObligations manifestJson then "obligations-differ" ]

let private catalogText () = RepositoryFiles.read catalogPath

let private catalogRequirements () =
    use catalog = JsonDocument.Parse(catalogText ())

    catalog.RootElement.GetProperty("requirements").EnumerateArray()
    |> Seq.map (fun r -> text r "id", r.Clone())
    |> List.ofSeq

let private catalogIds () =
    catalogRequirements () |> List.map fst

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``every catalogue requirement is a declared UI requirement that matches the catalogue pattern`` () =
    use catalog = JsonDocument.Parse(catalogText ())
    let pattern = text catalog.RootElement "idPattern"
    Assert.Equal("praxis.requirement-catalog/1", text catalog.RootElement "schema")
    Assert.Equal(@"^FID-[A-Z]+-\d{3}$", pattern)

    let declared = RequirementsTraceability.declaredRequirements (RepositoryFiles.read "docs/requirements/FIDES-REQUIREMENTS.md")
    let ids = catalogIds ()
    Assert.NotEmpty ids
    Assert.Equal<int>(ids.Length, (Set.ofList ids).Count)

    for id in ids do
        Assert.Matches(pattern, id)
        Assert.StartsWith("FID-UX-", id)
        Assert.True(declared.Contains id, $"{id} is not declared in FIDES-REQUIREMENTS.md")

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``every catalogue source names an existing document, and the requirements document names the requirement itself`` () =
    use catalog = JsonDocument.Parse(catalogText ())

    for r in catalog.RootElement.GetProperty("requirements").EnumerateArray() do
        let id = text r "id"
        let sources = r.GetProperty("sources").EnumerateArray() |> List.ofSeq
        Assert.NotEmpty sources

        for s in sources do
            Assert.True(File.Exists(Path.Combine(RepositoryFiles.root (), text s "document")), $"{id} cites a missing document")

        Assert.Contains(sources, fun s -> text s "document" = "docs/requirements/FIDES-REQUIREMENTS.md" && text s "requirement" = id)

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``the verification manifest is exactly the compilation of the catalogue`` () =
    let manifest = RepositoryFiles.read manifestPath
    Assert.Empty(manifestFindings (catalogText ()) manifest)

    use document = JsonDocument.Parse manifest
    Assert.Equal("praxis.verification-manifest/1", text document.RootElement "schema")
    Assert.Matches("^[0-9a-f]{64}$", text document.RootElement "contentHash")

    let manifestIds =
        document.RootElement.GetProperty("requirements").EnumerateArray() |> Seq.map (fun r -> text r "id") |> List.ofSeq

    Assert.Equal<string list>(catalogIds () |> List.sort, manifestIds |> List.sort)

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``a changed catalogue or a manifest with a dropped obligation is reported as stale`` () =
    let catalog = catalogText ()
    let manifest = RepositoryFiles.read manifestPath

    let changed = catalog.Replace("Sign in with GitHub", "Sign in with something else")
    Assert.Equal<string list>([ "catalog-changed" ], manifestFindings changed manifest)

    let dropped = manifest.Replace("FID-UX-005/V3/activate", "FID-UX-005/V3/select")
    Assert.Contains("obligations-differ", manifestFindings catalog dropped)

    let loosened = catalog.Replace("\"activate\"", "\"exists\"")
    Assert.Contains("obligations-differ", manifestFindings loosened manifest)

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``the pinned Dokimos release has requirement verification and the gate and script use the same pin`` () =
    use conditor = JsonDocument.Parse(RepositoryFiles.read "conditor.json")

    let pinned =
        conditor.RootElement.GetProperty("components").EnumerateArray()
        |> Seq.find (fun c -> text c "id" = "dokimos")
        |> fun c -> text c "version"

    // `dokimos verification requirements` first shipped in 0.11.
    Assert.True(Version.Parse pinned >= Version(0, 11, 0), $"Dokimos {pinned} predates requirement verification")
    Assert.Contains($"version: {pinned}", RepositoryFiles.read ".github/workflows/dokimos.yml")
    Assert.Contains($"Dokimos {pinned}", RepositoryFiles.read ".github/workflows/dokimos.yml")
    Assert.Contains($"version=\"{pinned}\"", RepositoryFiles.read "scripts/verify-requirements.sh")

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``CI checks the manifest and runs Dokimos requirement verification, with the download checksum pinned`` () =
    let workflow = RepositoryFiles.read ".github/workflows/requirement-verification.yml"
    Assert.Contains("scripts/verify-requirements.sh", workflow)
    let script = RepositoryFiles.read "scripts/verify-requirements.sh"
    Assert.Contains("requirements manifest check", script)
    Assert.Contains("verification requirements", script)
    Assert.Matches(@"linux_x64_sha256=""[0-9a-f]{64}""", script)

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``no UI requirement is claimed verified while no browser observation exists`` () =
    let observations = Path.Combine(RepositoryFiles.root (), "requirements", "observations")
    let hasObservations = Directory.Exists observations && not (Seq.isEmpty (Directory.EnumerateFiles observations))

    let statuses =
        RequirementsCatalogue.parse (RepositoryFiles.read "docs/requirements/FIDES-REQUIREMENTS.md")
        |> List.filter (fun r -> List.contains r.Id (catalogIds ()))
        |> List.map (fun r -> r.Id, r.Field "Status")

    Assert.NotEmpty statuses

    if not hasObservations then
        Assert.Empty(statuses |> List.filter (fun (_, status) -> status = "implemented-verified"))

[<Fact>]
[<Trait("Verifies", "FID-TEST-014")>]
let ``the Dokimos pin is no longer described as 0_2_0 in the verification plan`` () =
    let plan = RepositoryFiles.read "docs/requirements/VERIFICATION-PLAN.md"
    Assert.DoesNotMatch(@"Fides pins \*\*Dokimos 0\.2\.0\*\*", plan)
