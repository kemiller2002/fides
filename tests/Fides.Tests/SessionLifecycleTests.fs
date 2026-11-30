/// Session lifecycle (WI-0029): the application's maximum lifetime and idle
/// timeout, both judged on the client's own clock from the sign-in time and
/// the last token request, and the cross-tab refresh lock.
module Fides.Tests.SessionLifecycleTests

open System
open System.Collections.Concurrent
open System.Threading
open Xunit
open Fides
open Fides.Client
open Fides.Acceptance.Scenarios
open Fides.Tests.FakeBrowser

let private minutes (n: float) = TimeSpan.FromMinutes n

let private consent () =
    PersistenceConsent.givenAfter "d" |> Result.defaultWith (fun () -> failwith "consent")

let private policy (life: float option) (idle: float option) =
    SessionPolicy.create (life |> Option.map minutes) (idle |> Option.map minutes) |> Result.defaultWith failwith

let private sessionKey = "fides.chrona-test.session"
let private activityKey = "fides.chrona-test.activity"
let private lockKey = "fides.chrona-test.refresh-lock"

let private refreshCalls (browser: Browser) =
    browser.Posted |> Seq.filter (fun (p, _) -> p = Protocol.RefreshPath) |> Seq.length

let private tokenText (result: Result<AccessToken, TokenUnavailable>) =
    match result with
    | Ok token -> Secret.reveal token
    | Error reason -> TokenUnavailable.code reason

let private pendingState (browser: Browser) =
    (Codec.decodePending browser.Tab["fides.chrona-test.pending"] |> Option.get).State

/// A client for `policy` signed in at the browser's clock `now`; the exchange
/// answers the sign-in with a token living `accessMinutes` and a refresh token
/// living `refreshMinutes`, and every refresh with the same lifetimes.
let private signedIn (limits: SessionPolicy) (retention: Retention) (accessMinutes: float) (refreshMinutes: float) =
    let browser = Browser(epoch, fun _ _ -> respond 200 (grantBodyAt epoch accessMinutes refreshMinutes "a"))
    let client = FidesClient.createWith { limits with RefreshLock = { limits.RefreshLock with Settle = TimeSpan.Zero; Poll = TimeSpan.FromMilliseconds 1. } } configuration catalog browser.Ports
    run (client.SignIn retention) |> ignore
    let outcome = run (client.CompleteCallback [ "code", "c"; "state", pendingState browser ])
    Assert.Equal("signed_in", CallbackOutcome.code outcome)
    browser.Exchange <- fun _ _ -> respond 200 (grantBodyAt browser.Now accessMinutes refreshMinutes "b")
    browser, client

let private at (browser: Browser) (offset: float) (client: FidesClient) =
    browser.Now <- epoch.AddMinutes offset
    tokenText (run (client.TokenProvider()))

// ---------------------------------------------------------------------------
// The policy itself.

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
[<Trait("Verifies", "FID-SES-002")>]
let ``a policy needs positive limits, and an idle timeout no longer than the lifetime`` () =
    Assert.True(Result.isOk (SessionPolicy.create None None))
    Assert.True(Result.isOk (SessionPolicy.create (Some(minutes 60.)) (Some(minutes 60.))))
    Assert.True(Result.isError (SessionPolicy.create (Some TimeSpan.Zero) None))
    Assert.True(Result.isError (SessionPolicy.create None (Some(minutes -1.))))
    Assert.True(Result.isError (SessionPolicy.create (Some(minutes 30.)) (Some(minutes 31.))))

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``the lifetime runs from the sign-in and ends at the instant it elapses`` () =
    let p = policy (Some 60.) None
    let verdictAt (offset: float) (since: DateTimeOffset option) = Lifecycle.verdict p (epoch.AddMinutes offset) since None
    Assert.Equal(Active, verdictAt 59.99 (Some epoch))
    Assert.Equal(LifetimeEnded, verdictAt 60. (Some epoch))
    Assert.Equal(LifetimeEnded, verdictAt 61. (Some epoch))
    // Fail closed: a sign-in in the future (clock moved back) or an unknown one.
    Assert.Equal(LifetimeEnded, verdictAt 0. (Some(epoch.AddMinutes 1.)))
    Assert.Equal(LifetimeEnded, verdictAt 1. None)
    // No lifetime set: an unknown sign-in time does not matter.
    Assert.Equal(Active, Lifecycle.verdict SessionPolicy.unlimited epoch None None)

[<Fact>]
[<Trait("Verifies", "FID-SES-002")>]
let ``idle time runs from the later of the last token request and the sign-in`` () =
    let p = policy None (Some 30.)
    let verdict (offset: float) (signIn: float option) (activity: float option) =
        Lifecycle.verdict p (epoch.AddMinutes offset) (signIn |> Option.map epoch.AddMinutes) (activity |> Option.map epoch.AddMinutes)

    Assert.Equal(Active, verdict 29.99 (Some 0.) None)
    Assert.Equal(IdleEnded, verdict 30. (Some 0.) None)
    Assert.Equal(Active, verdict 59.99 (Some 0.) (Some 30.))
    Assert.Equal(IdleEnded, verdict 60. (Some 0.) (Some 30.))
    // Unknown on both counts, or activity in the future: fail closed.
    Assert.Equal(IdleEnded, verdict 1. None None)
    Assert.Equal(IdleEnded, verdict 10. (Some 0.) (Some 20.))

// ---------------------------------------------------------------------------
// FID-SES-001: maximum lifetime.

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``within the lifetime a token that needs it is refreshed and the session continues`` () =
    let browser, client = signedIn (policy (Some 60.) None) SessionScoped 10. 260000.
    Assert.Equal("ghu_fake_b", at browser 30. client)
    Assert.Equal(1, refreshCalls browser)
    Assert.Equal("signed_in", SessionState.code (client.State()))

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``past the lifetime no refresh is attempted, the state is expired and the stores are cleared`` () =
    let browser, client = signedIn (policy (Some 60.) None) SessionScoped 10. 260000.
    Assert.Equal("expired", at browser 60. client)
    Assert.Equal(0, refreshCalls browser)
    Assert.Equal("expired", SessionState.code (client.State()))
    Assert.False(browser.Tab.ContainsKey sessionKey)
    // It stays expired; the person must sign in again.
    Assert.Equal("expired", at browser 61. client)
    Assert.Equal(0, refreshCalls browser)

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``a refresh does not extend the lifetime`` () =
    let browser, client = signedIn (policy (Some 60.) None) MemoryOnly 10. 260000.
    Assert.Equal("ghu_fake_b", at browser 55. client)
    // The refreshed token is valid until minute 65, yet the session ends at 60.
    Assert.Equal("expired", at browser 60. client)
    Assert.Equal(1, refreshCalls browser)

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``restoring a stored session past the lifetime reports expired and clears both stores`` () =
    let browser, _ = signedIn (policy (Some 60.) None) (Persistent(consent ())) 480. 260000.
    browser.Now <- epoch.AddMinutes 61.
    let reloaded = FidesClient.createWith (policy (Some 60.) None) configuration catalog browser.Ports
    Assert.Equal("expired", SessionState.code (run (reloaded.Restore())))
    Assert.False(browser.Device.ContainsKey sessionKey)
    Assert.Equal("expired", tokenText (run (reloaded.TokenProvider())))

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``a stored session within the lifetime restores`` () =
    let browser, _ = signedIn (policy (Some 60.) None) SessionScoped 480. 260000.
    browser.Now <- epoch.AddMinutes 59.
    let reloaded = FidesClient.createWith (policy (Some 60.) None) configuration catalog browser.Ports
    Assert.Equal("signed_in", SessionState.code (run (reloaded.Restore())))

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``a stored session without an authentication time cannot satisfy a lifetime`` () =
    let browser, client = signedIn SessionPolicy.unlimited SessionScoped 480. 260000.
    let stored = Codec.decodeSession browser.Tab[sessionKey] |> Option.get
    browser.Tab[sessionKey] <- Codec.encodeSession { stored with Identity = { stored.Identity with AuthenticatedAt = None } }
    let reloaded = FidesClient.createWith (policy (Some 60.) None) configuration catalog browser.Ports
    Assert.Equal("expired", SessionState.code (run (reloaded.Restore())))
    ignore client

[<Fact>]
[<Trait("Verifies", "FID-SES-001")>]
let ``a 401 reported past the lifetime does not refresh`` () =
    let browser, client = signedIn (policy (Some 60.) None) SessionScoped 480. 260000.
    browser.Now <- epoch.AddMinutes 60.
    run (client.ReportUnauthorized())
    Assert.Equal(0, refreshCalls browser)
    Assert.Equal("expired", SessionState.code (client.State()))

// ---------------------------------------------------------------------------
// FID-SES-002: idle timeout.

[<Fact>]
[<Trait("Verifies", "FID-SES-002")>]
let ``activity within the idle timeout keeps the session, whatever the total time`` () =
    let browser, client = signedIn (policy None (Some 30.)) SessionScoped 480. 260000.
    for offset in [ 20.; 40.; 60.; 80.; 100. ] do
        Assert.Equal("ghu_fake_a", at browser offset client)

    Assert.Equal("signed_in", SessionState.code (client.State()))

[<Fact>]
[<Trait("Verifies", "FID-SES-002")>]
let ``idle beyond the timeout ends the session as expired, without a refresh`` () =
    let browser, client = signedIn (policy None (Some 30.)) SessionScoped 480. 260000.
    Assert.Equal("ghu_fake_a", at browser 20. client)
    // Idle measured from the last token request (minute 20), not the sign-in.
    Assert.Equal("ghu_fake_a", at browser 49.99 client)
    Assert.Equal("expired", at browser 80. client)
    Assert.Equal(0, refreshCalls browser)
    Assert.False(browser.Tab.ContainsKey sessionKey)
    Assert.False(browser.Tab.ContainsKey activityKey)

[<Fact>]
[<Trait("Verifies", "FID-SES-002")>]
let ``the idle timeout ends the session at the instant it elapses`` () =
    let browser, client = signedIn (policy None (Some 30.)) MemoryOnly 480. 260000.
    Assert.Equal("expired", at browser 30. client)

[<Fact>]
[<Trait("Verifies", "FID-SES-002")>]
let ``a reload after the idle timeout restores nothing`` () =
    let browser, _ = signedIn (policy None (Some 30.)) SessionScoped 480. 260000.
    browser.Now <- epoch.AddMinutes 31.
    let reloaded = FidesClient.createWith (policy None (Some 30.)) configuration catalog browser.Ports
    Assert.Equal("expired", SessionState.code (run (reloaded.Restore())))

[<Fact>]
[<Trait("Verifies", "FID-SES-002")>]
let ``a persistent session's activity in another tab keeps this tab's session`` () =
    let browser, first = signedIn (policy None (Some 30.)) (Persistent(consent ())) 480. 260000.
    let second = FidesClient.createWith (policy None (Some 30.)) configuration catalog browser.Ports
    Assert.Equal("signed_in", SessionState.code (run (second.Restore())))
    // The second tab works at minute 20 and 40; the first tab never does.
    Assert.Equal("ghu_fake_a", at browser 20. second)
    Assert.Equal("ghu_fake_a", at browser 40. second)
    Assert.Equal("ghu_fake_a", at browser 60. first)
    // Nobody works for 30 minutes.
    Assert.Equal("expired", at browser 90. first)

[<Fact>]
[<Trait("Verifies", "FID-SES-002")>]
let ``without a configured limit nothing extra is stored and no limit applies`` () =
    let browser, client = signedIn SessionPolicy.unlimited SessionScoped 480. 260000.
    Assert.Equal("ghu_fake_a", at browser 400. client)
    Assert.False(browser.Tab.ContainsKey activityKey)
    Assert.False(browser.Device.ContainsKey lockKey)

// ---------------------------------------------------------------------------
// FID-SES-003: refresh serialized across tabs.

/// Browser storage shared by tabs on one origin, safe across threads.
type private Origin() =
    let device = ConcurrentDictionary<string, string>()
    let mutable calls = 0
    let mutable current = "ghr_fake_a"
    let mutable rotations = 0
    let gate = obj ()

    member _.Device = device
    member _.RefreshCalls = calls

    member _.Storage: Storage =
        { Read = fun k -> async { return (match device.TryGetValue k with | true, v -> Some v | _ -> None) }
          Write = fun k v -> async { device[k] <- v }
          Remove = fun k -> async { device.TryRemove k |> ignore } }

    /// An exchange that rotates a single-use refresh token and refuses any other.
    member _.Exchange(now: unit -> DateTimeOffset) : string -> string -> Async<HttpOutcome> =
        fun path body ->
            async {
                if path <> Protocol.RefreshPath then
                    return Responded { Status = 200; Body = grantBodyAt (now ()) 10. 260000. "a" }
                else
                    do! Async.Sleep 20
                    return
                        lock gate (fun () ->
                            calls <- calls + 1
                            let presented = (Protocol.decodeRefreshRequest body |> Option.get).RefreshToken

                            if presented = current then
                                rotations <- rotations + 1
                                current <- $"ghr_fake_r{rotations}"
                                let grant =
                                    { AccessToken = Secret.create $"ghu_fake_r{rotations}"
                                      AccessTokenExpiresAt = (now ()).AddMinutes 10.
                                      RefreshToken = Secret.create current
                                      RefreshTokenExpiresAt = (now ()).AddMinutes 260000. }
                                let identity = { Provider = ProviderId "github"; Subject = "583231"; Login = "octocat"; Name = None; AuthenticatedAt = None }
                                Responded { Status = 200; Body = Protocol.encodeGrantAt (now ()) grant (Some identity) }
                            else
                                Responded { Status = Protocol.status Protocol.RefreshRejected; Body = Protocol.encodeRefusal Protocol.RefreshRejected })
            }

/// A tab on `origin`: its own session storage, the shared local storage and a
/// seed that makes its "random" lock owner differ from its siblings'.
let private tabWith (origin: Origin) (exchange: Origin) (clock: DateTimeOffset ref) (seed: byte) (limits: SessionPolicy) =
    let own = ConcurrentDictionary<string, string>()
    let now () = clock.Value

    let ports: ClientPorts =
        { PostToExchange = exchange.Exchange now
          TabStorage =
            { Read = fun k -> async { return (match own.TryGetValue k with | true, v -> Some v | _ -> None) }
              Write = fun k v -> async { own[k] <- v }
              Remove = fun k -> async { own.TryRemove k |> ignore } }
          DeviceStorage = origin.Storage
          Navigate = fun _ -> async { () }
          ReplaceAddress = fun _ -> async { () }
          Broadcast = ignore
          Now = now
          RandomBytes = fun n -> Array.init n (fun i -> byte i + seed) }

    let timing = { SessionPolicy.defaultLockTiming with Settle = TimeSpan.FromMilliseconds 30.; Poll = TimeSpan.FromMilliseconds 5. }
    FidesClient.createWith { limits with RefreshLock = timing } configuration catalog ports, own

let private tab (origin: Origin) (clock: DateTimeOffset ref) (seed: byte) (limits: SessionPolicy) =
    tabWith origin origin clock seed limits |> fst

/// Stores a session on the origin, as a persistent session a tab left behind
/// whose access token needs refreshing.
let private storedSession (origin: Origin) (clock: DateTimeOffset) =
    let session: Session =
        { Grant =
            { AccessToken = Secret.create "ghu_fake_a"
              AccessTokenExpiresAt = clock.AddMinutes 1.
              RefreshToken = Secret.create "ghr_fake_a"
              RefreshTokenExpiresAt = clock.AddMinutes 260000. }
          Identity = { Provider = ProviderId "github"; Subject = "583231"; Login = "octocat"; Name = None; AuthenticatedAt = Some clock }
          Retention = Persistent(consent ()); Tenancy = None }
    origin.Device[sessionKey] <- Codec.encodeSession session

[<Fact>]
[<Trait("Verifies", "FID-SES-003")>]
let ``two tabs needing a refresh at once make one exchange call and both get the new token`` () =
    for _ in 1..5 do
        let origin = Origin()
        let clock = ref epoch
        storedSession origin epoch
        let one = tab origin clock 1uy SessionPolicy.unlimited
        let two = tab origin clock 100uy SessionPolicy.unlimited
        run (one.Restore()) |> ignore
        run (two.Restore()) |> ignore

        let results =
            [ one.TokenProvider(); two.TokenProvider() ] |> Async.Parallel |> run |> Array.map tokenText

        Assert.Equal<string[]>([| "ghu_fake_r1"; "ghu_fake_r1" |], results)
        Assert.Equal(1, origin.RefreshCalls)
        // The lock is released when the refresh is done.
        Assert.False(origin.Device.ContainsKey lockKey)

[<Fact>]
[<Trait("Verifies", "FID-SES-003")>]
let ``memory-only tabs each refresh their own grant and neither is signed out by the other's rotation`` () =
    let locks = Origin()
    let clock = ref epoch
    // Two tabs signed in separately: each holds its own tokens in memory only,
    // and the exchange rotates each tab's refresh token independently.
    let signedInTab (seed: byte) =
        let exchange = Origin()
        let client, own = tabWith locks exchange clock seed SessionPolicy.unlimited
        run (client.SignIn MemoryOnly) |> ignore
        let state = (Codec.decodePending own["fides.chrona-test.pending"] |> Option.get).State
        Assert.Equal("signed_in", CallbackOutcome.code (run (client.CompleteCallback [ "code", "c"; "state", state ])))
        client, exchange

    let a, exchangeA = signedInTab 1uy
    let b, exchangeB = signedInTab 100uy
    clock.Value <- epoch.AddMinutes 6.

    let results = [ a.TokenProvider(); b.TokenProvider() ] |> Async.Parallel |> run |> Array.map tokenText
    Assert.Equal<string[]>([| "ghu_fake_r1"; "ghu_fake_r1" |], results)
    Assert.Equal("signed_in", SessionState.code (a.State()))
    Assert.Equal("signed_in", SessionState.code (b.State()))
    Assert.Equal(1, exchangeA.RefreshCalls)
    Assert.Equal(1, exchangeB.RefreshCalls)
    Assert.False(locks.Device.ContainsKey lockKey)
    Assert.Equal(0, locks.Device.Count)

let private heldBy (owner: string) (until: DateTimeOffset) =
    Codec.encodeClaim { Owner = owner; ExpiresAt = until }

[<Fact>]
[<Trait("Verifies", "FID-SES-003")>]
let ``a tab never presents a refresh token while another tab holds the lock`` () =
    let origin = Origin()
    let clock = ref epoch
    storedSession origin epoch
    origin.Device[lockKey] <- heldBy "someone-else" (epoch.AddSeconds 15.)
    let client = tab origin clock 1uy { SessionPolicy.unlimited with RefreshLock = { SessionPolicy.defaultLockTiming with Settle = TimeSpan.Zero; Poll = TimeSpan.FromMilliseconds 1.; Attempts = 5 } }
    run (client.Restore()) |> ignore
    let result = run (client.TokenProvider()) |> tokenText
    Assert.Equal("provider_unavailable", result)
    Assert.Equal(0, origin.RefreshCalls)
    // The session is kept and the other tab's claim is left alone.
    Assert.Equal("signed_in", SessionState.code (client.State()))
    Assert.Equal(Some "someone-else", Codec.decodeClaim origin.Device[lockKey] |> Option.map _.Owner)

[<Fact>]
[<Trait("Verifies", "FID-SES-003")>]
let ``an expired or impossibly distant claim does not block refresh`` () =
    for claim in [ heldBy "dead-tab" (epoch.AddSeconds -1.); heldBy "clock-skewed" (epoch.AddHours 5.); "not json" ] do
        let origin = Origin()
        let clock = ref epoch
        storedSession origin epoch
        origin.Device[lockKey] <- claim
        let client = tab origin clock 1uy SessionPolicy.unlimited
        run (client.Restore()) |> ignore
        Assert.Equal("ghu_fake_r1", tokenText (run (client.TokenProvider())))
        Assert.Equal(1, origin.RefreshCalls)

[<Fact>]
[<Trait("Verifies", "FID-SES-003")>]
let ``the lock is released when the refresh is refused`` () =
    let origin = Origin()
    let clock = ref epoch
    storedSession origin epoch
    // A refresh token the exchange has already rotated away.
    origin.Device[sessionKey] <- origin.Device[sessionKey].Replace("ghr_fake_a", "ghr_fake_old")
    let client = tab origin clock 1uy SessionPolicy.unlimited
    run (client.Restore()) |> ignore
    Assert.Equal("revoked", tokenText (run (client.TokenProvider())))
    Assert.Equal(1, origin.RefreshCalls)
    Assert.False(origin.Device.ContainsKey lockKey)

[<Fact>]
[<Trait("Verifies", "FID-SES-003")>]
let ``the lock decisions: free, held, expired, skewed and lost`` () =
    let timing = SessionPolicy.defaultLockTiming
    let claim owner (until: float) = Some { Owner = owner; ExpiresAt = epoch.AddSeconds until }
    Assert.Equal(RefreshLock.Free, RefreshLock.standing timing epoch None)
    Assert.Equal(RefreshLock.Held, RefreshLock.standing timing epoch (claim "x" 10.))
    Assert.Equal(RefreshLock.Free, RefreshLock.standing timing epoch (claim "x" 0.))
    Assert.Equal(RefreshLock.Free, RefreshLock.standing timing epoch (claim "x" 3600.))
    Assert.True(RefreshLock.holds "me" epoch (claim "me" 10.))
    Assert.False(RefreshLock.holds "me" epoch (claim "you" 10.))
    Assert.False(RefreshLock.holds "me" epoch (claim "me" 0.))
    Assert.False(RefreshLock.holds "me" epoch None)

[<Fact>]
[<Trait("Verifies", "FID-SES-003")>]
let ``a sibling's session past the lifetime is not adopted`` () =
    let origin = Origin()
    let clock = ref epoch
    storedSession origin epoch
    let limits = policy (Some 60.) None
    let client = tab origin clock 1uy limits
    run (client.Restore()) |> ignore
    // Another tab stored a newer grant, from a sign-in older than the lifetime allows.
    let stored = Codec.decodeSession origin.Device[sessionKey] |> Option.get
    let newer =
        { stored with
            Grant = { stored.Grant with RefreshToken = Secret.create "ghr_fake_zz"; AccessTokenExpiresAt = epoch.AddMinutes 100. } }
    clock.Value <- epoch.AddMinutes 59.5
    origin.Device[sessionKey] <- Codec.encodeSession newer
    clock.Value <- epoch.AddMinutes 60.
    Assert.Equal("expired", tokenText (run (client.TokenProvider())))
    Assert.Equal(0, origin.RefreshCalls)
