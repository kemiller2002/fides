/// The exchange budget at the host (FIDES-LAMBDA-TIMEOUT): the function refuses
/// at start-up a budget that would outlast its own timeout, and the runtime
/// hands each budgeted call its reduced timeout.
module Fides.Hosting.Aws.Tests.BudgetHostingTests

open System
open System.Threading.Tasks
open Xunit
open Fides
open Fides.Hosting
open Fides.Hosting.Aws
open Fides.Acceptance
open Fides.Acceptance.Scenarios
open Fides.JsonWrite

let private documentWith (total: int64) =
    ExchangeFixture.documentWith
        [ "exchangeBudget", Object [ "totalMs", Number total; "revocationReserveMs", Number 3000L; "providerCallMs", Number 10000L ] ]
        registrations

let private problems result =
    match result with
    | Ok _ -> []
    | Error problems -> problems

[<Theory>]
[<InlineData(15000L)>]
[<InlineData(20000L)>]
[<Trait("Verifies", "FID-REL-009")>]
let ``a budget at or beyond the function timeout is refused at start-up`` (total: int64) =
    let found = problems (Host.configurationWithin (Some(TimeSpan.FromSeconds 15.)) (Some(documentWith total)))
    Assert.Contains(found, fun p -> p.Contains "exchangeBudget" && p.Contains "timeout")

[<Fact>]
[<Trait("Verifies", "FID-REL-009")>]
let ``a budget below the function timeout, or the default one, is accepted`` () =
    Assert.Empty(problems (Host.configurationWithin (Some(TimeSpan.FromSeconds 15.)) (Some(documentWith 12000L))))
    Assert.Empty(problems (Host.configurationWithin (Some(TimeSpan.FromSeconds 15.)) (Some ExchangeFixture.configurationDocument)))
    // A default budget that does not fit a shorter function is refused too.
    Assert.NotEmpty(problems (Host.configurationWithin (Some(TimeSpan.FromSeconds 10.)) (Some ExchangeFixture.configurationDocument)))

[<Theory>]
[<InlineData("15", true)>]
[<InlineData(" 30 ", true)>]
[<InlineData("0", false)>]
[<InlineData("-3", false)>]
[<InlineData("fifteen", false)>]
[<InlineData("", false)>]
[<Trait("Verifies", "FID-REL-009")>]
let ``the declared function timeout must be a positive number of seconds`` (value: string, valid: bool) =
    Assert.Equal(valid, Function.hostTimeout (Some value) |> Result.isOk)

[<Fact>]
let ``an undeclared function timeout leaves the budget unchecked against it`` () =
    Assert.Equal(Ok None, Function.hostTimeout None)

[<Fact>]
[<Trait("Verifies", "FID-REL-009")>]
let ``the runtime gives a budgeted call its reduced timeout`` () =
    let mutable seen = []

    let ports =
        { Send = fun _ -> Task.FromResult(Failed Unreachable)
          SendWithin = fun timeout _ -> seen <- timeout :: seen; Task.FromResult(Failed TimedOut)
          ReadSecret = fun _ -> Task.FromResult(Error())
          Now = fun () -> epoch }

    let request = { Method = "GET"; Url = "https://api.github.com/user"; Headers = []; Body = NoBody }
    let outcome = (Runtime.run ports (Effect.sendWithin (TimeSpan.FromSeconds 4.) request)).GetAwaiter().GetResult()

    Assert.Equal(Failed TimedOut, outcome)
    Assert.Equal<TimeSpan list>([ TimeSpan.FromSeconds 4. ], seen)
