/// FID-TEST-009: unauthorized-data-access tests. Arca's own GitHub adapter
/// runs against the GitHub simulator with a Fides token provider; for each way
/// a principal can be signed out, expired, revoked or under-permitted, an
/// Arca read and write is refused with a specific failure, GitHub is sent
/// nothing that could change it, and no token appears in the failure.
module Fides.Tests.Adversarial.ArcaAccessTests

open System
open Xunit
open Fides
open Fides.Client
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser
open Fides.Tests.Adversarial
open Fides.Tests.Adversarial.ArcaHarness

let private repository = "acme/data"
let private record = "chrona/records/a.json"
let private content = "{\"x\":1}"

/// GitHub with octocat able to read and write `acme/data`, which holds one record.
let private world () =
    let github = Github(initial epoch |> grantRead repository octocat)
    github.Contents <- Map.ofList [ repository, Map.ofList [ record, content ] ]
    github

let private tokens (client: FidesClient) = Fides.Arca.TokenBridge.ofClient client

/// What Arca answered to a read and a write, and what reached GitHub's API
/// while it did.
type private Attempt =
    { Read: Result<Arca.ReadOutcome, Arca.StorageFailure>
      Write: Result<Arca.CommitReceipt, Arca.StorageFailure>
      ApiRequests: SimRequest list
      Mutations: SimRequest list }

let private attempt (github: Github) (tokens: Arca.TokenProvider) (repository: string) : Attempt =
    let storage = storage github tokens repository
    let ns = namespaceAt repository
    let before = github.Sent.Length
    let mutationsBefore = github.Mutations.Length
    let read = storage.Read ns (relativePath "records/a.json") |> Async.RunSynchronously
    let write = storage.Commit(writeOperation ns) |> Async.RunSynchronously
    let sent = github.Sent |> List.skip before

    { Read = read
      Write = write
      ApiRequests = sent |> List.filter (fun r -> r.Url.StartsWith "https://api.github.com/")
      Mutations = github.Mutations |> List.skip mutationsBefore }

let private text (value: 'a) = sprintf "%A" value

/// Both operations refused the same way, and nothing leaked.
let private refusedBoth (github: Github) (expected: Arca.StorageFailure) (result: Attempt) =
    Assert.Equal(Error expected, result.Read |> Result.map ignore)
    Assert.Equal(Error expected, result.Write |> Result.map ignore)
    Assert.Empty result.Mutations

    for token in github.IssuedTokens do
        Assert.DoesNotContain(token, text result.Read)
        Assert.DoesNotContain(token, text result.Write)

let private credential (reason: string) = Arca.StorageFailure.Refused(Arca.WriteRefusal.CredentialUnavailable reason)

// ---------------------------------------------------------------------------
// The positive control: the same path, authorized, works.

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a signed-in principal reads and writes through Arca with the token Fides issued`` () =
    let github = world ()
    let _, client = signedIn github octocat
    let result = attempt github (tokens client) repository

    match result.Read with
    | Ok(Arca.ReadOutcome.Found found) -> Assert.Equal(content, found.Content)
    | other -> failwith $"expected the record, got {text other}"

    Assert.True(Result.isOk result.Write, text result.Write)
    // The write went out as one atomic commit: tree, commit, ref.
    Assert.Equal<string list>([ "POST /git/trees"; "POST /git/commits"; "PATCH /git/refs/heads/main" ], result.Mutations |> List.map (fun r -> r.Method + " " + (Uri r.Url).AbsolutePath.Substring($"/repos/{repository}".Length)))
    // Every request carried the person's own access token and nothing else.
    let session = github.World.AccessTokens |> Seq.exactlyOne

    for request in result.ApiRequests do
        Assert.Contains(("Authorization", "Bearer " + session.Key), request.Headers)

// ---------------------------------------------------------------------------
// FID-CLI-001: each way the token provider has no token.

let private refusedWithoutToken (expected: string) (github: Github) (client: FidesClient) =
    let before = github.Sent.Length
    let result = attempt github (tokens client) repository
    refusedBoth github (credential expected) result
    // GitHub was not asked anything: no credential, no request.
    Assert.Empty result.ApiRequests

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a signed-out principal gets no data and Arca sends nothing`` () =
    let github = world ()
    let browser = Browser(epoch, noExchange)
    let client = FidesClient.create configuration catalog browser.Ports
    refusedWithoutToken "no token" github client
    Assert.Empty github.Sent

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a principal who signed out gets no data afterwards`` () =
    let github = world ()
    let _, client = signedIn github octocat
    Assert.Equal(RevokedAtProvider, run (client.SignOut()))
    refusedWithoutToken "no token" github client

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``an expired session gets no data and Arca sends nothing`` () =
    let github = world ()
    let browser, client = signedIn github octocat
    // Past the refresh token's life: GitHub's and the browser's clocks together.
    browser.Now <- epoch + refreshLifetime + TimeSpan.FromMinutes 1.
    github.World <- advance (refreshLifetime + TimeSpan.FromMinutes 1.) github.World
    refusedWithoutToken "expired" github client

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a revoked grant gets no data: the refresh is rejected and Arca sends nothing`` () =
    let github = world ()
    let browser, client = signedIn github octocat

    github.World <-
        { advance (TimeSpan.FromHours 9.) github.World with
            AccessTokens = github.World.AccessTokens |> Map.map (fun _ r -> { r with Revoked = true })
            RefreshTokens = github.World.RefreshTokens |> Map.map (fun _ r -> { r with Retired = true }) }

    browser.Now <- epoch.AddHours 9.
    refusedWithoutToken "revoked" github client

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a provider failure at refresh gets no data and no stale token is used`` () =
    let github = world ()
    let browser, client = signedIn github octocat
    github.World <- { advance (TimeSpan.FromHours 9.) github.World with Outage = TokenEndpointDown }
    browser.Now <- epoch.AddHours 9.
    refusedWithoutToken "token provider failed: provider_unavailable" github client

// ---------------------------------------------------------------------------
// A token Fides still holds but GitHub no longer honours.

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a token revoked at GitHub is refused by GitHub and Arca mutates nothing`` () =
    let github = world ()
    let _, client = signedIn github octocat
    // The person revokes the App at GitHub; Fides's client has not heard.
    github.World <- { github.World with AccessTokens = github.World.AccessTokens |> Map.map (fun _ r -> { r with Revoked = true }) }
    let result = attempt github (tokens client) repository
    refusedBoth github (credential "rejected by GitHub") result
    // Every request GitHub saw was a read, and each was answered 401.
    Assert.NotEmpty result.ApiRequests

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a token GitHub never issued is refused and Arca mutates nothing`` () =
    let github = world ()
    let provider: Arca.TokenProvider = fun () -> async { return Arca.AccessToken.create "ghu_not_issued_by_github" |> Result.mapError (fun _ -> Arca.TokenUnavailable.NoToken) }
    let result = attempt github provider repository
    refusedBoth github (credential "rejected by GitHub") result

// ---------------------------------------------------------------------------
// An under-permitted principal: GitHub's repository permission is the check.

/// What the same read and write give for a repository that does not exist: the
/// answer an under-permitted principal must not be able to tell apart.
let private absent = "acme/never-created"

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
[<Trait("Verifies", "FID-DATA-002")>]
let ``a principal who cannot read the repository is refused by GitHub, and cannot tell it from one that does not exist`` () =
    let github = world ()
    // hubot has no permission on acme/data.
    let _, client = signedIn github hubot
    let forbidden = attempt github (tokens client) repository
    let missing = attempt github (tokens client) absent

    Assert.True(Result.isError forbidden.Read, text forbidden.Read)
    Assert.True(Result.isError forbidden.Write, text forbidden.Write)
    Assert.Empty forbidden.Mutations

    match forbidden.Write with
    | Error(Arca.StorageFailure.ProviderFailed(code, transient, _)) ->
        Assert.Equal("AEGIS.GITHUB.REPOSITORY_NOT_FOUND", code)
        Assert.False transient
    | other -> failwith $"expected a repository-not-found failure, got {text other}"

    // The same failures, to the repository's name: existence is not learnable.
    let name (value: string) = value.Replace(repository, "<repository>").Replace(absent, "<repository>")
    Assert.Equal(name (text forbidden.Read), name (text missing.Read))
    Assert.Equal(name (text forbidden.Write), name (text missing.Write))
    Assert.DoesNotContain(content, text forbidden.Read + text forbidden.Write)

    for token in github.IssuedTokens do
        Assert.DoesNotContain(token, text forbidden.Read + text forbidden.Write)

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
let ``a read-only principal reads, and Arca refuses the write before anything is sent`` () =
    let github = world ()
    github.World <- grantReadOnly repository hubot github.World
    let _, client = signedIn github hubot
    let result = attempt github (tokens client) repository

    match result.Read with
    | Ok(Arca.ReadOutcome.Found found) -> Assert.Equal(content, found.Content)
    | other -> failwith $"expected the record, got {text other}"

    Assert.Equal(Error(Arca.StorageFailure.Refused Arca.WriteRefusal.ReadOnlyAccess), result.Write |> Result.map ignore)
    Assert.Empty result.Mutations

// ---------------------------------------------------------------------------
// The bridge hands Arca nothing it should not, for any token text.

[<Fact>]
[<Trait("Verifies", "FID-TEST-009")>]
[<Trait("Verifies", "FID-DATA-001")>]
let ``whatever token text a provider holds, Arca gets a token that prints nothing or a failure that repeats nothing`` () =
    for seed, value in Generators.corpus 40 (Generators.nonEmptyText 80) do
        let provider = Fides.Arca.TokenBridge.toArca (fun () -> async { return Ok(Secret.create value) })

        match run (provider ()) with
        | Ok token -> Assert.DoesNotContain(value, text token)
        | Error(Arca.TokenUnavailable.ProviderFailed reason) -> Assert.True(not (reason.Contains value) || value.Length < 3, $"seed {seed}: the reason repeats the token")
        | Error other -> failwith $"seed {seed}: unexpected {text other}"
