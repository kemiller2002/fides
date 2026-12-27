namespace Fides

open System

/// Where the host keeps a client secret: an opaque reference such as an AWS
/// Secrets Manager ARN. The reference is configuration, not a secret.
type SecretReference = SecretReference of string

/// A computation that needs the outside world. Each case is a request for one
/// effect, with the continuation that takes its result. Running it is the
/// host's job (FID-EXC-002); the core only describes it, so every function
/// that returns an `Effect` is pure.
/// One operation on the authority's server-side state (DF-FIDES-2026-0020).
/// Keys and values are text; a value that holds a credential is sealed
/// before it is stored. Every record carries the instant it stops existing.
type StoreOp =
    | StoreGet of key: string
    /// Writes the record whether or not one exists.
    | StorePut of key: string * value: string * expiresAt: DateTimeOffset
    /// Writes the record only when none exists.
    | StoreCreate of key: string * value: string * expiresAt: DateTimeOffset
    /// Writes the record only while it still holds `expected`, the value the
    /// writer read: a record that has been deleted, or has run out, is not
    /// brought back (`Missing`), and one another request has changed since
    /// is not overwritten (`Conflict`).
    | StoreReplace of key: string * expected: string * value: string * expiresAt: DateTimeOffset
    /// Reads and deletes the record as one atomic step: of two concurrent
    /// takes, exactly one finds it.
    | StoreTake of key: string
    | StoreDelete of key: string

/// What the store answered.
type StoreResult =
    | Found of string
    | Missing
    | Stored
    /// `StoreCreate` found a record already there, or `StoreReplace` found
    /// one that is no longer the one read.
    | Conflict
    /// The store could not be reached: protected actions fail closed.
    | StoreFailed

type Effect<'a> =
    | Done of 'a
    | Send of ProviderRequest * (HttpOutcome -> Effect<'a>)
    /// As `Send`, within a timeout the core chose: the smaller of the
    /// per-call timeout and what is left of the request's time budget. The
    /// host must answer `Failed TimedOut` once the timeout has passed.
    | SendWithin of ProviderRequest * TimeSpan * (HttpOutcome -> Effect<'a>)
    | ReadSecret of SecretReference * (Result<ClientSecret, unit> -> Effect<'a>)
    | Now of (DateTimeOffset -> Effect<'a>)
    /// Cryptographically secure random bytes (a cookie seal's nonce, WI-0064).
    | Entropy of int * (byte array -> Effect<'a>)
    /// Reads or changes the authority's server-side state. The stateless
    /// exchange never asks for it.
    | Store of StoreOp * (StoreResult -> Effect<'a>)

module Effect =
    let rec bind (f: 'a -> Effect<'b>) (effect: Effect<'a>) : Effect<'b> =
        match effect with
        | Done value -> f value
        | Send(request, next) -> Send(request, next >> bind f)
        | SendWithin(request, timeout, next) -> SendWithin(request, timeout, next >> bind f)
        | ReadSecret(reference, next) -> ReadSecret(reference, next >> bind f)
        | Now next -> Now(next >> bind f)
        | Entropy(count, next) -> Entropy(count, next >> bind f)
        | Store(op, next) -> Store(op, next >> bind f)

    let map (f: 'a -> 'b) effect = bind (f >> Done) effect

    let send request = Send(request, Done)
    let sendWithin timeout request = SendWithin(request, timeout, Done)
    let readSecret reference = ReadSecret(reference, Done)
    let now = Now Done
    let random count = Entropy(count, Done)
    let store op = Store(op, Done)

    /// Run `f` on the success value; a failure short-circuits.
    let bindResult (f: 'a -> Effect<Result<'b, 'e>>) (effect: Effect<Result<'a, 'e>>) =
        effect
        |> bind (function
            | Ok value -> f value
            | Error e -> Done(Error e))

    type Builder() =
        member _.Return value = Done value
        member _.ReturnFrom(effect: Effect<'a>) = effect
        member _.Bind(effect, f) = bind f effect
        member _.Zero() = Done()

    /// `effect { ... }` composes effects.
    let effect = Builder()

    /// Runs an effect with pure handlers, threading a state through them. The
    /// send handler is told each request's timeout (`None` when unbudgeted).
    let rec runTimed
        (send: 's -> TimeSpan option -> ProviderRequest -> 's * HttpOutcome)
        (secret: 's -> SecretReference -> Result<ClientSecret, unit>)
        (clock: 's -> DateTimeOffset)
        (state: 's)
        (effect: Effect<'a>)
        : 's * 'a =
        match effect with
        | Done value -> state, value
        | Send(request, next) ->
            let state, outcome = send state None request
            runTimed send secret clock state (next outcome)
        | SendWithin(request, timeout, next) ->
            let state, outcome = send state (Some timeout) request
            runTimed send secret clock state (next outcome)
        | ReadSecret(reference, next) -> runTimed send secret clock state (next (secret state reference))
        | Now next -> runTimed send secret clock state (next (clock state))
        | Entropy(count, next) -> runTimed send secret clock state (next (System.Security.Cryptography.RandomNumberGenerator.GetBytes count))
        // These handlers hold no store: the stateless exchange never asks for one.
        | Store(_, next) -> runTimed send secret clock state (next StoreFailed)

    /// Runs an effect with pure handlers, threading a state through them.
    /// Tests use it to drive the core with a simulated provider that answers
    /// instantly, so a timeout never applies.
    let runWith
        (send: 's -> ProviderRequest -> 's * HttpOutcome)
        (secret: 's -> SecretReference -> Result<ClientSecret, unit>)
        (clock: 's -> DateTimeOffset)
        (state: 's)
        (effect: Effect<'a>)
        : 's * 'a =
        runTimed (fun state _ request -> send state request) secret clock state effect
