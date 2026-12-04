/// The failure-class mapping and the wording of the error, recovery and
/// expiry screens (FID-UX-007, FID-UX-010), WI-0031.
module Fides.Tests.UiFailureTests

open System
open System.Text.RegularExpressions
open Fides
open Fides.Client
open Fides.UI
open Xunit

/// The class each code is given by the table in
/// docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md section 3, read from the
/// document so the code and the document cannot drift apart.
let private documentedClasses () =
    let text = RepositoryFiles.read "docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md"
    let section = text.Substring(text.IndexOf "## 3. Failure-class mapping")
    let section = section.Substring(0, section.IndexOf "## 4.")

    [ for line in section.Split '\n' do
          let cells = line.Split '|' |> Array.map _.Trim()

          if cells.Length > 3 then
              let failureClass =
                  match cells[1] with
                  | "Authentication failure" -> Some AuthenticationFailure
                  | "Authorization denial" -> Some AuthorizationDenial
                  | "Provider or service outage" -> Some ServiceOutage
                  | _ -> None

              match failureClass with
              | Some c ->
                  for m in Regex.Matches(cells[2], "`([^`]+)`") do
                      yield (if m.Groups[1].Value = "NotPermitted" then "not_permitted" else m.Groups[1].Value), c
              | None -> () ]

/// The cause a documented code becomes. A code the exchange may send that is
/// not one of its protocol refusals (`internal_error`) is read the way the
/// client reads any unknown refusal body: as `provider_unavailable`.
let private causeOfCode (code: string) =
    match Cause.all |> List.tryFind (fun c -> Cause.code c = code) with
    | Some cause -> cause
    | None ->
        Assert.Equal(None, Protocol.decodeRefusal $"{{\"error\":\"{code}\"}}")
        Cause.Refused(Protocol.decodeRefusal $"{{\"error\":\"{code}\"}}" |> Option.defaultValue Protocol.ProviderUnavailable)

[<Fact>]
[<Trait("Verifies", "FID-UX-010")>]
let ``every code in the documented failure-class table maps to its documented class`` () =
    let documented = documentedClasses ()
    Assert.True(documented.Length >= 26, $"read only {documented.Length} codes from the table")
    // Every protocol refusal is in the table: a new one needs a documented class.
    for refusal in Protocol.allRefusals do
        Assert.Contains(Protocol.code refusal, documented |> List.map fst)

    for code, expected in documented do
        Assert.Equal(expected, FailureClass.ofCause (causeOfCode code))

[<Fact>]
[<Trait("Verifies", "FID-UX-010")>]
let ``every cause has exactly one class and lands on a screen of that class`` () =
    Assert.Equal(Protocol.allRefusals.Length + 9, Cause.all.Length)
    Assert.Equal(Cause.all.Length, Cause.all |> List.map Cause.code |> List.distinct |> List.length)

    for cause in Cause.all do
        let screen = Problem.ofCause cause
        Assert.Equal(FailureClass.ofCause cause, Problem.failureClass screen)

[<Fact>]
[<Trait("Verifies", "FID-UX-010")>]
let ``repository access denial is authorization and a provider outage is never denial`` () =
    Assert.Equal(AuthorizationDenial, FailureClass.ofCause (Cause.Refused Protocol.RepositoryAccessDenied))
    Assert.Equal(Problem.NotPermitted, Problem.ofCause (Cause.Refused Protocol.RepositoryAccessDenied))

    for outage in [ Protocol.ProviderUnavailable; Protocol.ProviderContractViolation; Protocol.ConfigurationUnavailable ] do
        Assert.Equal(ServiceOutage, FailureClass.ofCause (Cause.Refused outage))
        Assert.NotEqual(Problem.NotPermitted, Problem.ofCause (Cause.Refused outage))

    Assert.Equal(ServiceOutage, FailureClass.ofCause Cause.TimedOut)
    Assert.Equal(ServiceOutage, FailureClass.ofCause Cause.Unrecognized)

[<Fact>]
[<Trait("Verifies", "FID-UX-007")>]
let ``each session state and callback outcome maps to a screen`` () =
    let identity: Identity =
        { Provider = GitHub.id
          Subject = "1"
          Login = "octocat"
          Name = None
          AuthenticatedAt = None }

    Assert.Equal(Some Problem.SessionExpired, Cause.ofSession Expired |> Option.map Problem.ofCause)
    Assert.Equal(Some Problem.SessionRevoked, Cause.ofSession Revoked |> Option.map Problem.ofCause)
    Assert.Equal(Some Problem.ServiceUnavailable, Cause.ofSession ProviderUnavailable |> Option.map Problem.ofCause)

    for state in [ SignedOut; SigningIn; SignedIn identity ] do
        Assert.Equal(None, Cause.ofSession state)

    Assert.Equal(Some Problem.SignInFailed, Cause.ofCallback StateInvalid |> Option.map Problem.ofCause)
    Assert.Equal(Some Problem.SignInFailed, Cause.ofCallback StateExpired |> Option.map Problem.ofCause)
    Assert.Equal(Some Problem.SignInCancelled, Cause.ofCallback ProviderDenied |> Option.map Problem.ofCause)
    Assert.Equal(None, Cause.ofCallback (CompletedSignIn identity))

let private problems =
    [ Problem.SignInFailed; Problem.SignInCancelled; Problem.NotPermitted; Problem.ServiceUnavailable; Problem.SessionExpired; Problem.SessionRevoked ]

let private wording problem signedIn =
    let copy = Copy.problem "Chrona" signedIn problem
    let actions = Recovery.forProblem problem signedIn |> List.map Copy.recoveryLabel
    (copy.Title + " " + copy.Message + " " + String.concat " " actions).ToLowerInvariant(), Recovery.forProblem problem signedIn

[<Fact>]
[<Trait("Verifies", "FID-UX-010")>]
let ``each class has its own wording and recovery action`` () =
    for problem in problems do
        for signedIn in [ true; false ] do
            let text, recoveries = wording problem signedIn

            match Problem.failureClass problem with
            | AuthenticationFailure ->
                Assert.DoesNotContain("not permitted", text)
                Assert.DoesNotContain("access to", text)
                Assert.Equal<Recovery list>([ Recovery.SignInAgain ], recoveries)
            | AuthorizationDenial ->
                Assert.DoesNotContain("sign in again", text)
                Assert.DoesNotContain("try again", text)
                Assert.Contains("access", text)
                Assert.DoesNotContain(Recovery.SignInAgain, recoveries)
                Assert.DoesNotContain(Recovery.TryAgain, recoveries)
            | ServiceOutage ->
                Assert.Contains("not caused by anything you did", text)
                Assert.DoesNotContain("access", text)
                Assert.Equal<Recovery list>([ Recovery.TryAgain ], recoveries)

    Assert.Contains("you are signed in", fst (wording Problem.NotPermitted true))
    Assert.DoesNotContain("you are signed in", fst (wording Problem.NotPermitted false))

[<Fact>]
[<Trait("Verifies", "FID-UX-007")>]
let ``no screen text carries a protocol code, and the reference is random and short`` () =
    let codes = Cause.all |> List.map Cause.code |> List.filter (fun c -> c.Contains '_')

    for problem in problems do
        let copy = Copy.problem "Chrona" false problem

        for code in codes do
            Assert.DoesNotContain(code, copy.Title + copy.Message)

    let a = Reference.ofEntropy [| 0uy; 1uy; 2uy; 3uy; 4uy |] |> Reference.text
    let b = Reference.ofEntropy [| 9uy; 9uy; 9uy; 9uy; 200uy |] |> Reference.text
    Assert.Matches("^FID-[2-9A-HJKMNP-TV-Z]{5}$", a)
    Assert.NotEqual<string>(a, b)
    Assert.Throws<ArgumentException>(fun () -> Reference.ofEntropy [| 1uy |] |> ignore) |> ignore

[<Fact>]
[<Trait("Verifies", "FID-IDN-008")>]
let ``the GitHub account-recovery sentence appears where the inventory says`` () =
    for problem in problems do
        let copy = Copy.problem "Chrona" false problem
        let expected = problem = Problem.SignInFailed || problem = Problem.SessionRevoked
        Assert.Equal(expected, copy.AccountRecovery.IsSome)
