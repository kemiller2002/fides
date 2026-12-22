/// The release input names exactly what the solution packs, so a package
/// cannot ship undeclared or be declared and never built (FID-CLI-004).
module Fides.Tests.ReleaseTests

open System.IO
open System.Text.RegularExpressions
open Xunit

let private packageIds () =
    Directory.EnumerateFiles(Path.Combine(RepositoryFiles.root (), "src"), "*.fsproj", SearchOption.AllDirectories)
    |> Seq.map File.ReadAllText
    |> Seq.filter (fun project -> project.Contains "<IsPackable>true</IsPackable>")
    |> Seq.map (fun project -> Regex.Match(project, "<PackageId>(.+?)</PackageId>").Groups[1].Value)
    |> Set.ofSeq

let private declared () =
    let input = RepositoryFiles.read "release/echelon.release-input.json"

    Regex.Matches(input, "\"name\": \"(.+?)\\.\\{version\\}\\.nupkg\"")
    |> Seq.map _.Groups[1].Value
    |> Set.ofSeq

[<Fact>]
[<Trait("Verifies", "FID-CLI-004")>]
let ``the release declares every packable project and nothing else`` () =
    Assert.Equal<Set<string>>(Set.ofList [ "EchelonFoundry.Fides"; "EchelonFoundry.Fides.Arca"; "EchelonFoundry.Fides.Authority"; "EchelonFoundry.Fides.Client"; "EchelonFoundry.Fides.Hosting" ], packageIds ())
    Assert.Equal<Set<string>>(packageIds (), declared ())

[<Fact>]
[<Trait("Verifies", "FID-CLI-004")>]
let ``the release ships the AWS Lambda package and publishes through attested GitHub releases`` () =
    let input = RepositoryFiles.read "release/echelon.release-input.json"
    Assert.Contains("\"fides-exchange-linux-arm64.zip\"", input)
    Assert.Contains("\"mechanism\": \"github-release\"", input)
    let workflow = RepositoryFiles.read ".github/workflows/release.yml"
    Assert.Contains("actions/attest-build-provenance@", workflow)
    Assert.Contains("gh attestation verify", workflow)

[<Fact>]
let ``the version is a release version`` () =
    let props = RepositoryFiles.read "Directory.Build.props"
    Assert.Matches(@"<Version>\d+\.\d+\.\d+</Version>", props)

/// The declared release version, from `Directory.Build.props`.
let declaredVersion (props: string) =
    Regex.Match(props, @"<Version>(\d+\.\d+\.\d+)</Version>").Groups[1].Value

/// What is out of step with the declared version; empty when the changelog
/// has a dated section for it and the deployment script defaults to it.
let versionFindings (version: string) (changelog: string) (deployScript: string) =
    [ if not (Regex.IsMatch(changelog, $@"^## {Regex.Escape version} \(\d{{4}}-\d{{2}}-\d{{2}}\)\s*$", RegexOptions.Multiline)) then
          $"the changelog has no dated section for {version}"
      if Regex.IsMatch(changelog, @"^## Unreleased\s*$", RegexOptions.Multiline) && version <> "0.0.0" then
          "the changelog still has an Unreleased section above a release"
      if not (deployScript.Contains $"readonly DEFAULT_VERSION=\"{version}\"") then
          $"scripts/deploy-aws.sh does not default to {version}" ]

[<Fact>]
[<Trait("Verifies", "FID-CLI-004")>]
let ``the changelog and the deployment script follow the declared version`` () =
    let version = declaredVersion (RepositoryFiles.read "Directory.Build.props")
    Assert.Empty(versionFindings version (RepositoryFiles.read "CHANGELOG.md") (RepositoryFiles.read "scripts/deploy-aws.sh"))

[<Fact>]
[<Trait("Verifies", "FID-CLI-004")>]
let ``a version without a changelog section or deployment default is reported`` () =
    let changelog = "# Changelog\n\n## 1.2.0 (2026-12-03)\n\n- a change\n"
    let deploy = "readonly DEFAULT_VERSION=\"1.2.0\"\n"
    Assert.Empty(versionFindings "1.2.0" changelog deploy)
    Assert.Equal<string list>([ "the changelog has no dated section for 1.3.0"; "scripts/deploy-aws.sh does not default to 1.3.0" ], versionFindings "1.3.0" changelog deploy)
    Assert.Equal<string list>([ "the changelog still has an Unreleased section above a release" ], versionFindings "1.2.0" ("## Unreleased\n\n" + changelog) deploy)

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
[<Trait("Verifies", "FID-OPS-010")>]
let ``the release evidence procedure records the run, the SBOM and Conditor's refusal`` () =
    let text = RepositoryFiles.read "docs/runbooks/release-evidence.md"
    for step in [ "Dependency vulnerability gate"; "Generate the software bill of materials"; "Verify the published assets and their attestations"
                  "CYCLONEDX_VERSION"; "fides-sbom.cdx.json"; "scripts/verify-release-asset.sh"; "--artifact-mirror"; "WI-0060" ] do
        Assert.Contains(step, text)
    let release = RepositoryFiles.read ".github/workflows/release.yml"
    for name in [ "Dependency vulnerability gate"; "Generate the software bill of materials"; "Verify the published assets and their attestations" ] do
        Assert.Contains($"name: {name}", release)
