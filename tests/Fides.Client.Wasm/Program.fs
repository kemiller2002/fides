/// The client's whole life inside WebAssembly: sign-in with PKCE (SHA-256 in
/// the wasm runtime), the callback, the exchange core and simulated GitHub,
/// the token provider, a refresh and sign-out, then a person in two
/// organizations switching between them. Prints one verdict line.
module Fides.Client.Wasm.Program

open System
open System.Collections.Generic
open Fides
open Fides.Client
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Acceptance.ClientScenarios

/// Runs an async that completes without waiting: the browser runtime has one
/// thread, so blocking would deadlock. Every port here answers immediately.
let private now' (work: Async<'a>) =
    let task = Async.StartImmediateAsTask work

    if task.IsCompleted then
        task.Result
    else
        failwith "an operation did not complete synchronously"

let private check (name: string) (condition: bool) =
    if not condition then
        failwith $"check failed: {name}"

let private flow () =
    let mutable github = initial epoch
    let mutable clock = epoch
    let tab = Dictionary<string, string>()
    let device = Dictionary<string, string>()
    let navigations = List<string>()

    let store (d: Dictionary<string, string>) =
        { Read = fun k -> async { return (match d.TryGetValue k with | true, v -> Some v | _ -> None) }
          Write = fun k v -> async { d[k] <- v }
          Remove = fun k -> async { d.Remove k |> ignore } }

    let exchange (path: string) (body: string) =
        async {
            let request: Service.HostRequest =
                { Method = "POST"
                  Path = path
                  Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
                  Body = body }

            let next, (response: Service.HostResponse, _) = SimulatedHost.run true github (Service.handle ExchangeFixture.configuration request)
            github <- next
            return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
        }

    let random = Random(7)

    let ports =
        { PostToExchange = exchange
          TabStorage = store tab
          DeviceStorage = store device
          Navigate = fun url -> async { navigations.Add url }
          ReplaceAddress = fun _ -> async { () }
          Broadcast = ignore
          Now = fun () -> clock
          RandomBytes = fun n -> Array.init n (fun _ -> byte (random.Next 256)) }

    let configuration =
        { Application = "chrona-test"
          Provider = ProviderId "github"
          ClientId = fixtureClientId
          RedirectUri = "https://chrona.example/auth/callback" }

    // The browser runtime has one thread and this flow must finish without
    // waiting, so the refresh lock's settle wait is zero: this is one tab, and
    // the lock's contention behaviour is covered by the unit tests, not here.
    let policy =
        { SessionPolicy.unlimited with RefreshLock = { SessionPolicy.defaultLockTiming with Settle = TimeSpan.Zero } }

    let client = FidesClient.createWith policy configuration (ProviderCatalog.ofList [ GitHub.provider GitHub.githubDotCom ]) ports

    check "sign-in starts" (now' (client.SignIn MemoryOnly) = Ok())
    let url = Uri(navigations[0])

    let query =
        url.Query.TrimStart('?').Split('&')
        |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1])
        |> Map.ofArray

    let next, code = authorize octocat query["redirect_uri"] query["code_challenge"] github
    github <- next

    match now' (client.CompleteCallback [ "code", code; "state", query["state"] ]) with
    | CompletedSignIn identity -> check "identity from GitHub" (identity.Login = "octocat")
    | other -> failwith $"sign-in failed: {CallbackOutcome.code other}"

    let first = now' (client.TokenProvider())
    check "token issued" (Result.isOk first)
    github <- advance (TimeSpan.FromHours 8.) github
    clock <- epoch.AddHours 8.
    let second = now' (client.TokenProvider())
    check "token refreshed" (Result.isOk second && second <> first)
    check "replayed callback refused" (now' (client.CompleteCallback [ "code", code; "state", query["state"] ]) = StateInvalid)
    check "sign-out revokes" (now' (client.SignOut()) = RevokedAtProvider)
    check "no token after sign-out" (now' (client.TokenProvider()) = Error TokenUnavailable.NoToken)

/// Switching organization inside WebAssembly (FID-ORG-003): a person in two
/// organizations signs in, acts in one, is refused the one they are not in,
/// and moves to the other, with the exchange deriving membership each time.
let private tenantFlow () =
    let mutable github = TenantWorld.github |> join acme octocat |> join globex octocat
    let tab = Dictionary<string, string>()
    let device = Dictionary<string, string>()
    let navigations = List<string>()
    let announced = List<string>()

    let store (d: Dictionary<string, string>) =
        { Read = fun k -> async { return (match d.TryGetValue k with | true, v -> Some v | _ -> None) }
          Write = fun k v -> async { d[k] <- v }
          Remove = fun k -> async { d.Remove k |> ignore } }

    let exchange (path: string) (body: string) =
        async {
            let request: Service.HostRequest =
                { Method = "POST"
                  Path = path
                  Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ]
                  Body = body }

            let next, (response: Service.HostResponse, _) = SimulatedHost.run true github (Service.handle TenantWorld.configuration request)
            github <- next
            return HttpOutcome.Responded { Status = response.Status; Body = response.Body }
        }

    let random = Random(11)

    let ports =
        { PostToExchange = exchange
          TabStorage = store tab
          DeviceStorage = store device
          Navigate = fun url -> async { navigations.Add url }
          ReplaceAddress = fun _ -> async { () }
          Broadcast = ignore
          Now = fun () -> epoch
          RandomBytes = fun n -> Array.init n (fun _ -> byte (random.Next 256)) }

    let configuration =
        { Application = "chrona-test"
          Provider = ProviderId "github"
          ClientId = fixtureClientId
          RedirectUri = "https://chrona.example/auth/callback" }

    let client = FidesClient.create configuration (ProviderCatalog.ofList [ GitHub.provider GitHub.githubDotCom ]) ports
    client.OnOrganizationChanged(fun key -> announced.Add(match key with | Some k -> OrganizationKey.value k | None -> "none"))
    check "tenant sign-in starts" (now' (client.SignIn MemoryOnly) = Ok())
    let url = Uri(navigations[0])

    let query =
        url.Query.TrimStart('?').Split('&')
        |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1])
        |> Map.ofArray

    let next, code = authorize octocat query["redirect_uri"] query["code_challenge"] github
    github <- next

    match now' (client.CompleteCallback [ "code", code; "state", query["state"] ]) with
    | CompletedSignIn _ -> ()
    | other -> failwith $"tenant sign-in failed: {CallbackOutcome.code other}"

    let view () = client.Tenancy() |> Option.get
    check "two memberships, none active" ((view ()).Memberships.Length = 2 && (view ()).Active.IsNone)

    match now' (client.SwitchOrganization(TenantWorld.key acme)) with
    | Switched v -> check "acme is active with its repositories" (v.Active.Value.Tenant.Repositories.Length = 2)
    | other -> failwith $"switch to acme failed: {other}"

    check "a non-member organization is not permitted" (now' (client.SwitchOrganization(TenantWorld.key initech)) = NotPermitted)
    check "the previous organization is gone" ((view ()).Active.IsNone)

    match now' (client.SwitchOrganization(TenantWorld.key globex)) with
    | Switched v -> check "globex is active with its repository" (v.Active.Value.Tenant.Repositories.Length = 1)
    | other -> failwith $"switch to globex failed: {other}"

    check "the application was told of every change" (List.ofSeq announced = [ "github-org:9919"; "none"; "github-org:7788" ])
    check "no repository was contacted" (github.Requests |> List.forall (fun r -> not (r.Url.Contains "/repos/")))

/// The client on wire `/v2` inside WebAssembly (WI-0064, FID-SES-008): it sends
/// no refresh token, stores none, and ends as `expired` when the cookie is
/// gone. The exchange here is a stand-in that speaks the `/v2` wire with the
/// core's own encoders and keeps "the cookie" where the browser would: the real
/// exchange seals it with AES-GCM, which the WebAssembly runtime does not
/// provide, so sealing is verified natively (CookieSealTests) and not here.
let private cookieFlow () =
    let tab = Dictionary<string, string>()
    let device = Dictionary<string, string>()
    let navigations = List<string>()
    let posted = List<string * string>()
    let mutable cookie: string option = None
    let mutable clock = epoch
    let mutable issued = 0

    let store (d: Dictionary<string, string>) =
        { Read = fun k -> async { return (match d.TryGetValue k with | true, v -> Some v | _ -> None) }
          Write = fun k v -> async { d[k] <- v }
          Remove = fun k -> async { d.Remove k |> ignore } }

    let identity = { Provider = ProviderId "github"; Subject = "583231"; Login = "octocat"; Name = Some "The Octocat"; AuthenticatedAt = None }

    let grant () =
        issued <- issued + 1

        { AccessToken = Secret.create $"ghu_wasm_{issued}"
          AccessTokenExpiresAt = clock.AddHours 8.
          RefreshToken = Secret.create $"fgb2.never-leaves-the-exchange-{issued}"
          RefreshTokenExpiresAt = clock.AddDays 180. }

    let answer status body = HttpOutcome.Responded { Status = status; Body = body }

    let exchange (path: string) (body: string) =
        async {
            posted.Add((path, body))

            if path = Protocol.V2.TokenPath then
                let granted = grant ()
                cookie <- Some(Secret.reveal granted.RefreshToken)
                return answer 200 (Protocol.encodeGrantAtWithoutRefreshToken clock granted (Some identity) None)
            elif path = Protocol.V2.RefreshPath then
                match cookie with
                | None -> return answer 401 (Protocol.encodeRefusal Protocol.CookieMissing)
                | Some _ ->
                    let granted = grant ()
                    cookie <- Some(Secret.reveal granted.RefreshToken)
                    return answer 200 (Protocol.encodeGrantAtWithoutRefreshToken clock granted None None)
            elif path = Protocol.V2.RevokePath then
                cookie <- None
                return HttpOutcome.Responded { Status = 204; Body = "" }
            else
                return answer 404 (Protocol.encodeRefusal Protocol.NotFound)
        }

    let random = Random(13)

    let ports =
        { PostToExchange = exchange
          TabStorage = store tab
          DeviceStorage = store device
          Navigate = fun url -> async { navigations.Add url }
          ReplaceAddress = fun _ -> async { () }
          Broadcast = ignore
          Now = fun () -> clock
          RandomBytes = fun n -> Array.init n (fun _ -> byte (random.Next 256)) }

    let configuration =
        { Application = "chrona-test"
          Provider = ProviderId "github"
          ClientId = fixtureClientId
          RedirectUri = "https://chrona.example/auth/callback" }

    let policy =
        { SessionPolicy.unlimited with RefreshLock = { SessionPolicy.defaultLockTiming with Settle = TimeSpan.Zero } }

    let client = FidesClient.createCookieSession policy configuration (ProviderCatalog.ofList [ GitHub.provider GitHub.githubDotCom ]) ports
    check "v2 sign-in starts" (now' (client.SignIn SessionScoped) = Ok())
    let url = Uri(navigations[0])

    let query =
        url.Query.TrimStart('?').Split('&')
        |> Array.map (fun p -> let kv = p.Split('=') in kv[0], Uri.UnescapeDataString kv[1])
        |> Map.ofArray

    match now' (client.CompleteCallback [ "code", "wasm-code"; "state", query["state"] ]) with
    | CompletedSignIn identity -> check "v2 identity" (identity.Login = "octocat")
    | other -> failwith $"v2 sign-in failed: {CallbackOutcome.code other}"

    check "v2 token request names the retention" ((snd posted[0]).Contains "\"retention\":\"session\"")
    let first = now' (client.TokenProvider())
    check "v2 token issued" (Result.isOk first)
    let stored = String.concat "\n" (Seq.append tab.Values device.Values)
    check "no refresh token is stored" (not (stored.Contains "never-leaves-the-exchange") && not (stored.Contains "fgb2."))
    clock <- epoch.AddHours 8.
    let second = now' (client.TokenProvider())
    check "v2 token refreshed through the cookie" (Result.isOk second && second <> first)
    let refresh = posted |> Seq.find (fun (p, _) -> p = Protocol.V2.RefreshPath) |> snd
    check "v2 refresh request carries no refresh token" (not (refresh.Contains "refreshToken") && not (refresh.Contains "fgb2."))
    cookie <- None
    clock <- epoch.AddHours 16.
    check "a lost cookie ends the session as expired" (now' (client.TokenProvider()) = Error TokenUnavailable.Expired)
    check "state is expired" (SessionState.code (client.State()) = "expired")

[<EntryPoint>]
let main _ =
    try
        flow ()
        tenantFlow ()
        cookieFlow ()
        printfn "FIDES-WASM-OK runtime=%s" (Runtime.InteropServices.RuntimeInformation.OSDescription)
        0
    with error ->
        printfn "FIDES-WASM-FAILED %s" (string error)
        1
