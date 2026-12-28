/// The incident-response runbooks and the threat model keep their promises
/// (FID-OPS-012, FID-OPS-011): every runbook names its detection signal and
/// containment steps and the requirements it relies on, those requirements
/// exist, every command it names exists, and every threat in the model names
/// requirements that exist. A rehearsal needs a live deployment and is not
/// claimed here.
module Fides.Tests.RunbookTests

open System.IO
open System.Text.RegularExpressions
open Xunit

let private declared () = RequirementsTraceability.declaredRequirements (RepositoryFiles.read "docs/requirements/FIDES-REQUIREMENTS.md")

/// Requirement IDs named in `text`, expanding `FID-X-001..004` ranges.
let requirementIds (text: string) = RequirementsTraceability.namedRequirements text

let private section (name: string) (text: string) =
    let m = Regex.Match(text, $"^## {Regex.Escape name}\\s*$(.*?)(?=^## |\\z)", RegexOptions.Multiline ||| RegexOptions.Singleline)
    if m.Success then Some m.Groups[1].Value else None

/// What is missing from a runbook; empty when it is complete.
let runbookFindings (existing: Set<string>) (text: string) =
    [ for name in [ "Detection signal"; "Containment" ] do
          if (section name text |> Option.defaultValue "").Trim().Length < 40 then $"no substantive '{name}' section"
      match section "Relies on" text with
      | None -> "no 'Relies on' section"
      | Some body ->
          let ids = requirementIds body
          if ids.IsEmpty then "'Relies on' names no requirement"
          for id in ids do
              if not (existing.Contains id) then $"'Relies on' names {id}, which is not declared" ]

let private incidentRunbooks =
    [ "client-secret-compromise.md"; "leaked-token-class.md"; "compromised-release.md"; "provider-incident.md" ]

[<Fact>]
[<Trait("Verifies", "FID-OPS-012")>]
let ``a runbook exists for each incident class with a detection signal, containment steps and its requirements`` () =
    for name in incidentRunbooks do
        let text = RepositoryFiles.read $"docs/runbooks/{name}"
        Assert.Empty(runbookFindings (declared ()) text)

[<Fact>]
[<Trait("Verifies", "FID-OPS-012")>]
let ``a runbook missing a section or naming an undeclared requirement is reported`` () =
    let existing = set [ "FID-OPS-001" ]
    let body = String.replicate 3 "A containment step that says what to do and in what order. "
    let complete = $"## Detection signal\n{body}\n## Containment\n{body}\n## Relies on\nFID-OPS-001\n"
    Assert.Empty(runbookFindings existing complete)
    Assert.NotEmpty(runbookFindings existing (complete.Replace("## Containment", "## Notes")))
    Assert.NotEmpty(runbookFindings existing (complete.Replace("## Detection signal", "## Misc")))
    Assert.Equal<string list>([ "'Relies on' names FID-OPS-099, which is not declared" ], runbookFindings existing (complete.Replace("FID-OPS-001", "FID-OPS-099")))
    Assert.Equal<string list>([ "no 'Relies on' section" ], runbookFindings existing (complete.Replace("## Relies on", "## Other")))

[<Fact>]
[<Trait("Verifies", "FID-OPS-012")>]
let ``the runbooks name only scripts and documents that exist and the index links every runbook`` () =
    let root = RepositoryFiles.root ()
    let all = Directory.EnumerateFiles(Path.Combine(root, "docs", "runbooks"), "*.md") |> List.ofSeq
    let index = RepositoryFiles.read "docs/runbooks/README.md"

    for path in all do
        let text = File.ReadAllText path

        for reference in Regex.Matches(text, @"`?(scripts/[A-Za-z0-9._-]+\.sh)") |> Seq.map _.Groups[1].Value do
            Assert.True(File.Exists(Path.Combine(root, reference)), $"{Path.GetFileName path} names {reference}, which does not exist")

        if Path.GetFileName path <> "README.md" then
            Assert.Contains($"]({Path.GetFileName path})", index)

        for link in Regex.Matches(text, @"\]\(([A-Za-z0-9._-]+\.md)\)") |> Seq.map _.Groups[1].Value do
            Assert.True(File.Exists(Path.Combine(root, "docs", "runbooks", link)), $"{Path.GetFileName path} links {link}")

[<Fact>]
[<Trait("Verifies", "FID-OPS-012")>]
let ``the rotation runbook covers the steps FID-OPS-014 names and warns what people will see`` () =
    let text = RepositoryFiles.read "docs/runbooks/client-secret-rotation.md"

    for step in [ "second secret"; "put-secret-value"; "ten minutes"; "Delete the first secret"; "scripts/smoke-test.sh"; "refresh_rejected"; "WI-0051"; "Rehearsal record"; "Rollback" ] do
        Assert.Contains(step, text)

    Assert.DoesNotContain("--secret-string \"$secret\"", text)

[<Fact>]
[<Trait("Verifies", "FID-OPS-012")>]
let ``the authority guide rotates the sealing key by adding the new key before using it`` () =
    let text = RepositoryFiles.read "docs/hosting/AWS-AUTHORITY.md"
    let step (marker: string) =
        let at = text.IndexOf marker
        Assert.True(at >= 0, $"the guide does not name the step '{marker}'")
        at

    let add = step "as `previous`, keeping the old key as `current`"
    let swap = step "Swap the two"
    let drop = step "Remove `previous`"
    Assert.True(add < swap && swap < drop)
    Assert.Contains("ten minutes", text.Substring(add, swap - add))

[<Fact>]
let ``every application in the authority guide's example has a sign-out return address`` () =
    let text = RepositoryFiles.read "docs/hosting/AWS-AUTHORITY.md"
    let example = Regex.Match(text, "```json\\s*(.*?)```", RegexOptions.Singleline).Groups[1].Value
    use document = System.Text.Json.JsonDocument.Parse example

    for client in document.RootElement.GetProperty("clients").EnumerateArray() do
        let found, addresses = client.TryGetProperty "postLogoutRedirectUris"
        Assert.True(found && addresses.GetArrayLength() > 0, $"""{client.GetProperty("clientId").GetString()} has none""")

/// Requirement IDs named by each SEC-THR row of the threat model's table.
let threatRequirements (model: string) =
    [ for line in model.Split '\n' do
          let m = Regex.Match(line, @"^\| (SEC-THR-\d+) \|")
          if m.Success then
              let cells = line.Split '|'
              yield m.Groups[1].Value, requirementIds cells[cells.Length - 2] ]

[<Fact>]
[<Trait("Verifies", "FID-OPS-011")>]
let ``every threat in the model names requirements that exist`` () =
    let threats = threatRequirements (RepositoryFiles.read "docs/security/THREAT-MODEL.md")
    Assert.True(threats.Length >= 23)
    let existing = declared ()

    for id, requirements in threats do
        Assert.NotEmpty requirements
        Assert.True((Set.difference requirements existing).IsEmpty, $"{id} names undeclared {Set.difference requirements existing}")

[<Fact>]
[<Trait("Verifies", "FID-OPS-011")>]
let ``a threat naming an undeclared requirement is found`` () =
    let model = "| SEC-THR-901 | A threat | A1 | B1 | None | Open | none | FID-OPS-001, FID-OPS-999 |\n"
    let existing = declared ()
    let _, requirements = List.exactlyOne (threatRequirements model)
    Assert.Equal<Set<string>>(set [ "FID-OPS-999" ], Set.difference requirements existing)

/// The re-review triggers FID-OPS-011 names, and the words that identify each
/// in the threat model's review section.
let private reviewTriggers =
    [ "a decision record"; "a provider or server-side component"; "first production deployment" ]

/// Why a threat model does not record its review cadence; empty when it does.
let reviewFindings (model: string) =
    match section "6. Review" model with
    | None -> [ "no '6. Review' section" ]
    | Some body ->
        [ for trigger in reviewTriggers do
              if not (body.ToLowerInvariant().Contains trigger) then $"the review section does not name the trigger '{trigger}'"
          if not (Regex.IsMatch(body, @"^\| \d{4}-\d{2}-\d{2} \|", RegexOptions.Multiline)) then "the review log has no dated row" ]

[<Fact>]
[<Trait("Verifies", "FID-OPS-011")>]
let ``the threat model names each re-review trigger and keeps a dated review log`` () =
    Assert.Empty(reviewFindings (RepositoryFiles.read "docs/security/THREAT-MODEL.md"))

[<Fact>]
[<Trait("Verifies", "FID-OPS-011")>]
let ``a threat model without a trigger or a log row is reported`` () =
    let complete =
        "## 6. Review\n\nA decision record, a provider or server-side component, the first production deployment.\n\n| Date | Trigger |\n|---|---|\n| 2026-11-30 | x |\n"

    Assert.Empty(reviewFindings complete)
    Assert.Equal<string list>([ "the review log has no dated row" ], reviewFindings (complete.Replace("2026-11-30", "soon")))
    Assert.Equal<string list>([ "the review section does not name the trigger 'first production deployment'" ], reviewFindings (complete.Replace("the first production deployment", "later")))
    Assert.Equal<string list>([ "no '6. Review' section" ], reviewFindings "# Model\n")
