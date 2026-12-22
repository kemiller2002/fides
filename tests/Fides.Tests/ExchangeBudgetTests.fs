/// One end-to-end time budget per exchange request (FIDES-LAMBDA-TIMEOUT):
/// every provider call gets the smaller of the per-call timeout and what is
/// left of the budget, a budget spent before a token exists answers
/// `provider_unavailable` without revoking anything, and a budget spent after
/// GitHub issued a token revokes it within the reserved margin before
/// answering `provider_unavailable`, so no issued token is left orphaned by
/// the host killing the request.
module Fides.Tests.ExchangeBudgetTests

open System
open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.JsonWrite

/// One provider request as the host saw it, with the timeout the core gave it
/// (`None` for an unbudgeted send).
type private Sent = { Request: ProviderRequest; Timeout: TimeSpan option }

/// How long the simulated world takes: each provider request, and each secret read.
type private Latency =
    { Call: ProviderRequest -> TimeSpan
      Secret: TimeSpan }

let private instant = { Call = (fun _ -> TimeSpan.Zero); Secret = TimeSpan.Zero }

/// A host interpreter for the tests: it runs the core against the GitHub
/// simulator and moves the clock by each effect's latency. A call slower than
/// its timeout still reaches GitHub (the worst case: a token may be issued)
/// but answers `Failed TimedOut` once its timeout has passed.
let rec private drive (latency: Latency) (world: World, sent: Sent list) (effect: Effect<'a>) : (World * Sent list) * 'a =
    let respond request timeout next =
        let took = latency.Call request
        let reached, outcome = SimulatedHost.send world request
        let sent = { Request = request; Timeout = timeout } :: sent

        match timeout with
        | Some limit when took > limit -> drive latency ({ reached with Now = world.Now + limit }, sent) (next (Failed TimedOut))
        | _ -> drive latency ({ reached with Now = world.Now + took }, sent) (next outcome)

    match effect with
    | Done value -> (world, List.rev sent), value
    | Send(request, next) -> respond request None next
    | SendWithin(request, timeout, next) -> respond request (Some timeout) next
    | ReadSecret(SecretReference reference, next) ->
        drive latency ({ world with Now = world.Now + latency.Secret }, sent) (next (Ok(Secret.create (fixtureSecretFor reference))))
    | Now next -> drive latency (world, sent) (next world.Now)
    | Entropy(count, next) -> drive latency (world, sent) (next (Security.Cryptography.RandomNumberGenerator.GetBytes count))
    | Store(_, next) -> drive latency (world, sent) (next StoreFailed)

let private seconds (value: float) = TimeSpan.FromSeconds value

/// 12 s in all, 3 s of it kept for revocation, at most 10 s per call: the
/// provider flow must finish 9 s after the request began.
let private budgetDocument =
    ExchangeFixture.documentWith
        [ "exchangeBudget", Object [ "totalMs", Number 12000L; "revocationReserveMs", Number 3000L; "providerCallMs", Number 10000L ] ]
        registrations

let private configuration =
    match Configuration.parse ExchangeFixture.catalog budgetDocument with
    | Ok configuration -> configuration
    | Error problems -> failwith (String.concat "; " problems)

let private isToken (request: ProviderRequest) = request.Url.EndsWith "/login/oauth/access_token"
let private isIdentity (request: ProviderRequest) = request.Url.EndsWith "/user"
let private isRevocation (request: ProviderRequest) = request.Method = "DELETE" && request.Url.EndsWith "/token"

let private signInWith (arrange: World -> World) (registration: Registration) (latency: Latency) =
    let world, context = signedInAtGitHub registration octocat (arrange (initial epoch))
    let origin = registration.Origins.Head

    let request: Service.HostRequest =
        { Method = "POST"
          Path = TokenPath
          Headers = [ "Content-Type", "application/json"; "Origin", origin ]
          Body = tokenBody registration context.Code verifier registration.RedirectUris.Head }

    let (after, sent), (response: Service.HostResponse, _) = drive latency (world, []) (Service.handle configuration request)
    after, sent, response

let private signIn = signInWith id

[<Fact>]
[<Trait("Verifies", "FID-REL-003")>]
let ``a budget spent before any provider call answers provider_unavailable and calls nothing`` () =
    // A slow secret store uses up the provider flow's window.
    let _, sent, response = signIn chrona { instant with Secret = seconds 5. }

    Assert.Equal(503, response.Status)
    Assert.Equal(Some "provider_unavailable", field "error" response.Body)
    Assert.Empty(sent)

[<Fact>]
[<Trait("Verifies", "FID-REL-003")>]
let ``a budget spent before a token was issued answers provider_unavailable and revokes nothing`` () =
    let _, sent, response = signIn chrona { instant with Call = fun request -> if isToken request then seconds 30. else TimeSpan.Zero }

    Assert.Equal(Some "provider_unavailable", field "error" response.Body)
    Assert.Equal<ProviderRequest list>([ sent.Head.Request ], sent |> List.map _.Request)
    Assert.True(isToken sent.Head.Request)
    // The code exchange was cut off at the flow's 9 s, not the 10 s per-call timeout.
    Assert.Equal(Some(seconds 9.), sent.Head.Timeout)
    Assert.DoesNotContain(sent, fun s -> isRevocation s.Request)

[<Fact>]
[<Trait("Verifies", "FID-REL-003")>]
let ``a budget spent after a token was issued revokes the token within the reserve and answers provider_unavailable`` () =
    // GitHub answers the code exchange as the flow's window closes: the
    // token exists, and there is no time left to identify the person.
    let after, sent, response = signIn chrona { instant with Call = fun request -> if isToken request then seconds 9. else TimeSpan.Zero }

    Assert.Equal(Some "provider_unavailable", field "error" response.Body)
    Assert.DoesNotContain("accessToken", response.Body)
    Assert.DoesNotContain(sent, fun s -> isIdentity s.Request)

    let revocation = sent |> List.find (fun s -> isRevocation s.Request)
    // The revocation runs in the 3 s reserved for it.
    Assert.Equal(Some(seconds 3.), revocation.Timeout)
    Assert.Contains(after.Requests, fun r -> r.Method = "DELETE" && r.Url.EndsWith "/token")

[<Fact>]
[<Trait("Verifies", "FID-REL-003")>]
let ``a slow call after the token was issued is cut off at the budget and the token is revoked`` () =
    let after, sent, response =
        signIn chrona { instant with Call = fun request -> if isToken request then seconds 8. elif isIdentity request then seconds 30. else TimeSpan.Zero }

    Assert.Equal(Some "provider_unavailable", field "error" response.Body)
    let identity = sent |> List.find (fun s -> isIdentity s.Request)
    Assert.Equal(Some(seconds 1.), identity.Timeout)
    Assert.Contains(sent, fun s -> isRevocation s.Request && s.Timeout = Some(seconds 3.))
    // Everything, revocation included, finished inside the 12 s budget.
    Assert.True(after.Now <= epoch + seconds 12.)

[<Fact>]
[<Trait("Verifies", "FID-REL-003")>]
let ``each provider call receives the smaller of the per-call timeout and the budget left`` () =
    // summa requires a repository: code exchange, identity, repository access.
    let _, sent, response = signInWith (grantRead "echelon-data/summa" octocat) summa { instant with Call = fun _ -> seconds 2. }

    Assert.Equal(200, response.Status)
    Assert.Equal<TimeSpan option list>([ Some(seconds 9.); Some(seconds 7.); Some(seconds 5.) ], sent |> List.map _.Timeout)

[<Fact>]
[<Trait("Verifies", "FID-REL-003")>]
let ``a sign-in within the budget succeeds with every call bounded`` () =
    let _, sent, response = signIn chrona { instant with Call = fun _ -> seconds 1. }

    Assert.Equal(200, response.Status)
    Assert.Equal<TimeSpan option list>([ Some(seconds 9.); Some(seconds 8.) ], sent |> List.map _.Timeout)

[<Fact>]
let ``the per-call timeout caps a call when the budget leaves more`` () =
    let deadline = Deadline.start { Total = seconds 60.; RevocationReserve = seconds 5.; PerCall = seconds 10. } epoch
    Assert.Equal(Some(seconds 10.), Deadline.flowTimeout deadline epoch)
    Assert.Equal(Some(seconds 4.), Deadline.flowTimeout deadline (epoch + seconds 51.))
    Assert.Equal(None, Deadline.flowTimeout deadline (epoch + seconds 55.))
    Assert.Equal(Some(seconds 5.), Deadline.revocationTimeout deadline (epoch + seconds 55.))
    Assert.Equal(None, Deadline.revocationTimeout deadline (epoch + seconds 60.))

[<Fact>]
let ``a configuration without exchangeBudget gets the safe default`` () =
    Assert.Equal(ExchangeBudget.defaults, ExchangeFixture.configuration.Budget)
    Assert.True(ExchangeBudget.defaults.Total < seconds 15.)
    Assert.True(ExchangeBudget.defaults.RevocationReserve < ExchangeBudget.defaults.Total)

[<Theory>]
[<InlineData(3000L, 3000L, 10000L, "revocationReserveMs")>]
[<InlineData(3000L, 4000L, 10000L, "revocationReserveMs")>]
[<InlineData(0L, 0L, 10000L, "totalMs")>]
[<InlineData(12000L, 3000L, 0L, "providerCallMs")>]
[<InlineData(12000L, 0L, 10000L, "revocationReserveMs")>]
[<InlineData(-1L, 3000L, 10000L, "totalMs")>]
let ``an unusable exchangeBudget is refused with a reason`` (total: int64, reserve: int64, perCall: int64, reason: string) =
    let document =
        ExchangeFixture.documentWith
            [ "exchangeBudget", Object [ "totalMs", Number total; "revocationReserveMs", Number reserve; "providerCallMs", Number perCall ] ]
            registrations

    match Configuration.parse ExchangeFixture.catalog document with
    | Ok _ -> failwith "an unusable budget was accepted"
    | Error problems -> Assert.Contains(problems, fun p -> p.Contains reason)

[<Theory>]
[<InlineData(15000L, 15.0, false)>]
[<InlineData(20000L, 15.0, false)>]
[<InlineData(14999L, 15.0, true)>]
[<InlineData(12000L, 15.0, true)>]
let ``a budget must be strictly below the hosting timeout`` (total: int64, host: float, fits: bool) =
    let budget = { ExchangeBudget.defaults with Total = TimeSpan.FromMilliseconds(float total) }
    Assert.Equal(fits, ExchangeBudget.fitsHost (seconds host) budget |> Result.isOk)
