namespace Fides.Client

open System
open Fides

/// How a tab waits for the cross-tab refresh lock (FID-SES-003). The lock is a
/// lease in the origin's shared storage; nothing here is secret.
type RefreshLockTiming =
    { /// How long a claim stays valid. A tab that dies mid-refresh blocks its
      /// siblings for at most this long.
      Lease: TimeSpan
      /// How long a tab waits between writing its claim and reading it back.
      /// Must exceed the time another tab needs between reading the lock free
      /// and writing its own claim; zero removes the safeguard (single-tab
      /// hosts and tests only).
      Settle: TimeSpan
      /// How long a tab waits before looking at a held lock again.
      Poll: TimeSpan
      /// How many times a tab looks before it gives up; the wait is about
      /// `Attempts * Poll` and should cover `Lease`.
      Attempts: int }

/// What an application asks of the session beyond the provider's own token
/// lifetimes (FID-SES-001, FID-SES-002), plus the refresh lock's timing.
type SessionPolicy =
    { /// The longest a session may last from the person's sign-in
      /// (`Identity.AuthenticatedAt`), whatever refreshes happen meanwhile.
      MaxLifetime: TimeSpan option
      /// The longest a session may go without a token request.
      IdleTimeout: TimeSpan option
      RefreshLock: RefreshLockTiming }

/// Whether the session may continue, by the application's own limits.
type Verdict =
    | Active
    | LifetimeEnded
    | IdleEnded

module SessionPolicy =
    let defaultLockTiming =
        { Lease = TimeSpan.FromSeconds 20.
          Settle = TimeSpan.FromMilliseconds 50.
          Poll = TimeSpan.FromMilliseconds 100.
          Attempts = 250 }

    /// No limit beyond the provider's refresh-token lifetime.
    let unlimited =
        { MaxLifetime = None
          IdleTimeout = None
          RefreshLock = defaultLockTiming }

    /// A policy with the given limits. A limit must be positive, and the idle
    /// timeout cannot exceed the maximum lifetime (it would never apply).
    let create (maxLifetime: TimeSpan option) (idleTimeout: TimeSpan option) =
        let positive = Option.forall (fun (span: TimeSpan) -> span > TimeSpan.Zero)

        if not (positive maxLifetime && positive idleTimeout) then
            Error "a session limit must be longer than zero"
        else
            match maxLifetime, idleTimeout with
            | Some life, Some idle when idle > life -> Error "the idle timeout cannot exceed the maximum lifetime"
            | _ -> Ok { unlimited with MaxLifetime = maxLifetime; IdleTimeout = idleTimeout }

/// The session's own limits as a pure decision on the client's clock.
module Lifecycle =
    let private within (limit: TimeSpan) (now: DateTimeOffset) (since: DateTimeOffset) =
        // A start later than now means the clock moved back or the record is
        // wrong: not within, so the session ends (fail closed).
        now >= since && now - since < limit

    /// Whether a session whose person signed in at `authenticatedAt` and whose
    /// last token request was at `lastActivity` may continue at `now`.
    /// - The lifetime runs from `authenticatedAt` only; a refresh never resets
    ///   it. With a maximum lifetime set and no authentication time known, the
    ///   session ends.
    /// - Idle time runs from the later of the last token request and the
    ///   sign-in; with neither known, the session ends.
    /// - A limit ends the session at the instant it elapses, not after.
    let verdict (policy: SessionPolicy) (now: DateTimeOffset) (authenticatedAt: DateTimeOffset option) (lastActivity: DateTimeOffset option) =
        let lifetimeEnded =
            match policy.MaxLifetime with
            | None -> false
            | Some limit ->
                match authenticatedAt with
                | Some since -> not (within limit now since)
                | None -> true

        if lifetimeEnded then
            LifetimeEnded
        else
            match policy.IdleTimeout with
            | None -> Active
            | Some limit ->
                match [ authenticatedAt; lastActivity ] |> List.choose id |> List.sortDescending |> List.tryHead with
                | Some since when within limit now since -> Active
                | _ -> IdleEnded

/// One tab's claim on the refresh lock.
type LockClaim = { Owner: string; ExpiresAt: DateTimeOffset }

/// The refresh lock as pure decisions over what the shared store holds. Browser
/// storage has no compare-and-swap, so a tab claims by writing, waits, and
/// reads back (Fischer's protocol): mutual exclusion holds only while `Settle`
/// exceeds the time another tab needs between reading the lock free and
/// writing. The lock narrows the race; it does not remove it. The backstops
/// stay: single-use refresh tokens are never re-presented after a rotation is
/// seen, and a refused refresh adopts a sibling's newer stored session
/// (FID-SES-006).
module RefreshLock =
    type Standing =
        | Free
        | Held

    /// Whether another tab holds the lock at `now`. A missing claim, an expired
    /// one, or one that expires further ahead than a lease could (a clock moved
    /// back) counts as free, so a stale record cannot block refresh forever.
    let standing (timing: RefreshLockTiming) (now: DateTimeOffset) (stored: LockClaim option) =
        match stored with
        | Some claim when claim.ExpiresAt > now && claim.ExpiresAt <= now + timing.Lease -> Held
        | _ -> Free

    let claim (timing: RefreshLockTiming) (owner: string) (now: DateTimeOffset) = { Owner = owner; ExpiresAt = now + timing.Lease }

    /// Whether `owner`'s claim is the one standing after the settle wait.
    let holds (owner: string) (now: DateTimeOffset) (stored: LockClaim option) =
        match stored with
        | Some claim -> claim.Owner = owner && claim.ExpiresAt > now
        | None -> false
