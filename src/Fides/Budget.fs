namespace Fides

open System

/// How long one exchange request may take, end to end (FIDES-LAMBDA-TIMEOUT).
/// A sign-in can make several provider calls in a row; without one budget
/// for the whole request, slow provider calls could add up past the host's
/// own timeout and the host would kill the request after the provider issued
/// a token but before Fides returned or revoked it. `Total` must be strictly
/// below the host's timeout. The provider flow must finish by
/// `Total - RevocationReserve`; the reserve is kept for revoking a token
/// that was issued but will not be returned.
type ExchangeBudget =
    { /// The whole request, from its start to the last provider call.
      Total: TimeSpan
      /// The end of the budget kept for revoking an issued token.
      RevocationReserve: TimeSpan
      /// The longest any single provider call may take.
      PerCall: TimeSpan }

module ExchangeBudget =
    /// 12 s in all, 3 s of it for revocation, at most 10 s per call: inside
    /// the AWS function's 15 s timeout with 3 s to spare for answering.
    let defaults =
        { Total = TimeSpan.FromSeconds 12.
          RevocationReserve = TimeSpan.FromSeconds 3.
          PerCall = TimeSpan.FromSeconds 10. }

    /// What is wrong with a budget, if anything.
    let problems (budget: ExchangeBudget) =
        [ if budget.Total <= TimeSpan.Zero then "exchangeBudget.totalMs must be positive"
          if budget.PerCall <= TimeSpan.Zero then "exchangeBudget.providerCallMs must be positive"
          if budget.RevocationReserve <= TimeSpan.Zero then "exchangeBudget.revocationReserveMs must be positive"
          if budget.RevocationReserve >= budget.Total then
              "exchangeBudget.revocationReserveMs must be less than totalMs, leaving time for the provider flow" ]

    /// Whether the budget ends strictly before a host that kills a request
    /// after `hostTimeout` would.
    let fitsHost (hostTimeout: TimeSpan) (budget: ExchangeBudget) =
        if budget.Total < hostTimeout then
            Ok()
        else
            Error
                $"exchangeBudget.totalMs ({int64 budget.Total.TotalMilliseconds}) must be less than the host's timeout ({int64 hostTimeout.TotalMilliseconds} ms), or the host can stop a sign-in after the provider issued a token"

/// The instants one request's budget ends at, fixed when the request starts.
type Deadline =
    { /// The provider flow must be done by now.
      Flow: DateTimeOffset
      /// Revocation of an issued token must be done by now.
      Revocation: DateTimeOffset
      PerCall: TimeSpan }

module Deadline =
    let start (budget: ExchangeBudget) (now: DateTimeOffset) =
        { Flow = now + budget.Total - budget.RevocationReserve
          Revocation = now + budget.Total
          PerCall = budget.PerCall }

    /// The smaller of the per-call timeout and the time left before `limit`;
    /// `None` when none is left.
    let private timeout (perCall: TimeSpan) (limit: DateTimeOffset) (now: DateTimeOffset) =
        let left = limit - now
        if left <= TimeSpan.Zero then None else Some(min perCall left)

    /// The timeout of a provider-flow call made at `now`.
    let flowTimeout (deadline: Deadline) now = timeout deadline.PerCall deadline.Flow now

    /// The timeout of a revocation made at `now`.
    let revocationTimeout (deadline: Deadline) now = timeout deadline.PerCall deadline.Revocation now

    let private within (timeoutAt: DateTimeOffset -> TimeSpan option) (request: ProviderRequest) =
        Effect.now
        |> Effect.bind (fun now ->
            match timeoutAt now with
            // The budget is spent: the request is not sent at all.
            | None -> Done(Failed TimedOut)
            | Some timeout -> Effect.sendWithin timeout request)

    /// Sends a provider-flow request within the flow's part of the budget.
    let flow (deadline: Deadline) request = within (flowTimeout deadline) request

    /// Sends a revocation within the whole budget, the reserve included.
    let revocation (deadline: Deadline) request = within (revocationTimeout deadline) request
