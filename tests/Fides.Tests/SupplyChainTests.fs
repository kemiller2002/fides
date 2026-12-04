/// Supply-chain controls (FID-OPS-009, FID-OPS-010): pinned dependencies,
/// workflow actions pinned by commit, a vulnerability gate that fails closed,
/// a software bill of materials in every release, and a consumer-side check
/// that refuses a tampered or unattested asset.
module Fides.Tests.SupplyChainTests

open System
open System.Diagnostics
open System.IO
open System.Text.RegularExpressions
open Xunit

/// `uses:` references that are not a full commit SHA. A local action
/// (`./...`) is part of this repository and is exempt.
let unpinnedActions (workflow: string) =
    Regex.Matches(workflow, @"^\s*(?:-\s*)?uses:\s*(\S+)", RegexOptions.Multiline)
    |> Seq.map _.Groups[1].Value
    |> Seq.filter (fun reference -> not (reference.StartsWith "./") && not (Regex.IsMatch(reference, @"@[0-9a-f]{40}$")))
    |> List.ofSeq

/// `Version="..."` values of package references that are not one exact
/// version: ranges, floating versions and wildcards.
let looseVersions (project: string) =
    Regex.Matches(project, @"<PackageReference\s[^>]*Version=""([^""]*)""")
    |> Seq.map _.Groups[1].Value
    |> Seq.filter (fun version -> not (Regex.IsMatch(version, @"^\d+(\.\d+){1,3}(-[0-9A-Za-z.-]+)?$")))
    |> List.ofSeq

let private projectFiles () =
    Directory.EnumerateFiles(RepositoryFiles.root (), "*", SearchOption.AllDirectories)
    |> Seq.filter (fun p -> (p.EndsWith ".fsproj" || p.EndsWith ".props") && not (p.Contains "/obj/" || p.Contains "/bin/" || p.Contains "/vendor/"))
    |> List.ofSeq

let private workflows () =
    Directory.EnumerateFiles(Path.Combine(RepositoryFiles.root (), ".github", "workflows"), "*.yml")
    |> Seq.map (fun p -> Path.GetFileName p, File.ReadAllText p)
    |> List.ofSeq

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
let ``every package reference is one exact version and the SDK is pinned`` () =
    Assert.NotEmpty(projectFiles ())

    for path in projectFiles () do
        Assert.Empty(looseVersions (File.ReadAllText path))

    Assert.Matches(@"""version"":\s*""\d+\.\d+\.\d+""", RepositoryFiles.read "global.json")

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
let ``a floating or ranged package version is detected`` () =
    let reference version = $"<PackageReference Include=\"X\" Version=\"{version}\" />"
    Assert.Empty(looseVersions (reference "1.2.3"))
    Assert.Empty(looseVersions (reference "2.0.2-beta.1"))

    for loose in [ "1.*"; "[1.0,2.0)"; "1.0.*"; "(,2.0]"; "*"; "$(Version)" ] do
        Assert.Equal<string list>([ loose ], looseVersions (reference loose))

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
let ``every workflow action is pinned by commit SHA`` () =
    let all = workflows ()
    Assert.True(all.Length >= 5)

    for name, text in all do
        Assert.True(unpinnedActions text |> List.isEmpty, $"{name} uses an action that is not pinned by SHA: {unpinnedActions text}")

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
let ``an action pinned by tag or branch is detected`` () =
    let sha = String('a', 40)

    Assert.Equal<string list>(
        [ "actions/checkout@v4"; "x/y@main" ],
        unpinnedActions $"steps:\n  - uses: actions/checkout@v4\n  - uses: actions/setup-dotnet@{sha} # v4\n  - uses: x/y@main\n  - uses: ./local\n"
    )

    Assert.Equal<string list>([ "o/r/.github/workflows/w.yml@v1" ], unpinnedActions "    uses: o/r/.github/workflows/w.yml@v1")

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
let ``the release builds fail on a vulnerable dependency, include the SBOM and cover it with checksums and attestation`` () =
    let release = RepositoryFiles.read ".github/workflows/release.yml"
    Assert.Contains("scripts/check-vulnerabilities.sh", release)
    Assert.True(release.IndexOf "scripts/check-vulnerabilities.sh" < release.IndexOf "Pack each library", "the gate runs before anything is packed")
    Assert.Contains("scripts/generate-sbom.sh", release)
    Assert.Matches(@"CYCLONEDX_VERSION: ""\d+\.\d+\.\d+""", release)
    Assert.Contains("sha256sum *.nupkg *.zip fides-sbom.cdx.json > checksums.txt", release)
    Assert.Contains("dist/release/fides-sbom.cdx.json", release)

    let input = RepositoryFiles.read "release/echelon.release-input.json"
    Assert.Matches(@"""name"": ""fides-sbom\.cdx\.json"",\s*""purpose"": ""sbom""", input)

    let scan = RepositoryFiles.read ".github/workflows/vulnerability-scan.yml"
    Assert.Contains("schedule:", scan)
    Assert.Contains("scripts/check-vulnerabilities.sh", scan)

let private run (script: string) (arguments: string list) (environment: (string * string) list) =
    let info = ProcessStartInfo("bash")
    info.ArgumentList.Add(Path.Combine(RepositoryFiles.root (), "scripts", script))
    for argument in arguments do info.ArgumentList.Add argument
    for name, value in environment do info.Environment[name] <- value
    info.RedirectStandardOutput <- true
    info.RedirectStandardError <- true

    use proc =
        match Process.Start info with
        | NonNull p -> p
        | Null -> failwith "the process did not start"

    let output = proc.StandardOutput.ReadToEndAsync()
    let error = proc.StandardError.ReadToEndAsync()
    Assert.True(proc.WaitForExit 60000)
    proc.ExitCode, output.Result + error.Result

let private temp () = Directory.CreateTempSubdirectory("fides-supply-chain-").FullName

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
let ``the vulnerability gate fails a known-vulnerable package and anything it cannot prove clean`` () =
    let directory = temp ()

    let judged (name: string) (report: string) =
        let path = Path.Combine(directory, name)
        File.WriteAllText(path, report)
        run "check-vulnerabilities.sh" [ "--report"; path ] []

    let clean = "The given project `Fides` has no vulnerable packages given the current sources.\n"
    let status, _ = judged "clean.txt" clean
    Assert.Equal(0, status)

    let vulnerable =
        "Project `Fides.Hosting.Aws` has the following vulnerable packages\n   [net10.0]:\n   Top-level Package   Requested   Resolved   Severity   Advisory URL\n   > Newtonsoft.Json   9.0.1       9.0.1      High       https://github.com/advisories/GHSA-5crp-9r3c-p9vr\n"

    let status, output = judged "vulnerable.txt" (clean + vulnerable)
    Assert.Equal(1, status)
    Assert.Contains("FAILED: a dependency has a published advisory", output)

    // The advisory source being unreadable is not a clean result.
    Assert.Equal(1, fst (judged "unreachable.txt" ("warning NU1900: Error occurred while getting package vulnerability data\n" + clean)))
    Assert.Equal(1, fst (judged "empty.txt" ""))
    Assert.Equal(64, fst (run "check-vulnerabilities.sh" [ "--report"; Path.Combine(directory, "missing.txt") ] []))

/// A `gh` that records that it was called and answers with `status`.
let private fakeGh (directory: string) (status: int) =
    let path = Path.Combine(directory, $"gh-{status}")
    File.WriteAllText(path, $"#!/usr/bin/env bash\necho called >> \"{directory}/gh-called\"\nexit {status}\n")
    File.SetUnixFileMode(path, UnixFileMode.UserRead ||| UnixFileMode.UserWrite ||| UnixFileMode.UserExecute)
    path

let private release (directory: string) =
    let asset = Path.Combine(directory, "fides-exchange-linux-arm64.zip")
    File.WriteAllText(asset, "genuine release bytes")
    let checksums = Path.Combine(directory, "checksums.txt")
    let sha = Security.Cryptography.SHA256.HashData(Text.Encoding.UTF8.GetBytes "genuine release bytes") |> Convert.ToHexString
    File.WriteAllText(checksums, $"{sha.ToLowerInvariant()}  fides-exchange-linux-arm64.zip\n")
    asset, checksums

[<Fact>]
[<Trait("Verifies", "FID-OPS-010")>]
let ``a genuine, attested asset is accepted`` () =
    let directory = temp ()
    let asset, checksums = release directory
    let status, output = run "verify-release-asset.sh" [ asset; checksums ] [ "FIDES_GH", fakeGh directory 0 ]
    Assert.True((status = 0), output)
    Assert.Contains("verified fides-exchange-linux-arm64.zip", output)
    Assert.True(File.Exists(Path.Combine(directory, "gh-called")), "the attestation was checked")

[<Fact>]
[<Trait("Verifies", "FID-OPS-010")>]
let ``a modified asset is refused before its attestation is even consulted`` () =
    let directory = temp ()
    let asset, checksums = release directory
    File.WriteAllText(asset, "genuine release bytes, plus a backdoor")
    let status, output = run "verify-release-asset.sh" [ asset; checksums ] [ "FIDES_GH", fakeGh directory 0 ]
    Assert.Equal(1, status)
    Assert.Contains("REFUSED", output)
    Assert.Contains("checksum mismatch", output)
    Assert.False(File.Exists(Path.Combine(directory, "gh-called")))

[<Fact>]
[<Trait("Verifies", "FID-OPS-010")>]
let ``an asset whose attestation does not verify, that is unlisted, or whose verifier is missing is refused`` () =
    let directory = temp ()
    let asset, checksums = release directory

    let status, output = run "verify-release-asset.sh" [ asset; checksums ] [ "FIDES_GH", fakeGh directory 1 ]
    Assert.Equal(1, status)
    Assert.Contains("attestation did not verify", output)

    let unlisted = Path.Combine(directory, "other.zip")
    File.WriteAllText(unlisted, "genuine release bytes")
    let status, output = run "verify-release-asset.sh" [ unlisted; checksums ] [ "FIDES_GH", fakeGh directory 0 ]
    Assert.Equal(1, status)
    Assert.Contains("does not list it", output)

    let status, output = run "verify-release-asset.sh" [ asset; checksums ] [ "FIDES_GH", Path.Combine(directory, "no-such-gh") ]
    Assert.Equal(1, status)
    Assert.Contains("cannot be verified", output)
    Assert.Equal(64, fst (run "verify-release-asset.sh" [ asset ] []))

[<Fact>]
[<Trait("Verifies", "FID-OPS-010")>]
let ``the documented install path and the deployment script both verify checksum and attestation`` () =
    let deploy = RepositoryFiles.read "scripts/deploy-aws.sh"
    Assert.Contains("checksum || fail", deploy)
    Assert.Contains("gh attestation verify", deploy)
    Assert.Contains("--signer-workflow \"$repository/.github/workflows/release.yml\"", RepositoryFiles.read "scripts/verify-release-asset.sh")

[<Fact>]
[<Trait("Verifies", "FID-OPS-009")>]
let ``the vendored Limen packages are the release assets the Registry authority pins`` () =
    use authority = Text.Json.JsonDocument.Parse(RepositoryFiles.read ".conditor/authority/resolved-release-set.json")

    let pinned =
        authority.RootElement.GetProperty("components").EnumerateArray()
        |> Seq.filter (fun c -> c.GetProperty("systemId").GetString() = "limen-fsharp")
        |> Seq.exactlyOne

    let digests =
        pinned.GetProperty("artifacts").EnumerateArray()
        |> Seq.map (fun a -> string (a.GetProperty("name").GetString()), string (a.GetProperty("sha256").GetString()))
        |> Map.ofSeq

    let lock = RepositoryFiles.read "vendor/nuget/limen-fsharp.lock"
    let version = pinned.GetProperty("version").GetString()
    Assert.Contains($"version {version}", lock)
    let vendored = Directory.GetFiles(Path.Combine(RepositoryFiles.root (), "vendor", "nuget"), "EchelonFoundry.Limen.*.nupkg")
    Assert.Equal(3, vendored.Length)

    for file in vendored do
        let name = Path.GetFileName(file: string) |> string
        use stream = File.OpenRead file
        let actual = Convert.ToHexStringLower(Security.Cryptography.SHA256.HashData stream)
        Assert.Equal(Some actual, digests.TryFind name)
        Assert.Contains($"{name} sha256:{actual}", lock)
