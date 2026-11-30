/// What every adversarial case asserts about a refusal: the exact status and
/// error code, the fixed body, nothing in the headers or the audit record that
/// an attacker's text could have reached, and no token (FID-TEST-006..009).
module Fides.Tests.Adversarial.Support

open System
open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator

let postJson (origin: string option) (path: string) (body: string) : Service.HostRequest =
    { Method = "POST"
      Path = path
      Headers = [ "Content-Type", "application/json" ] @ (origin |> Option.map (fun o -> [ "Origin", o ]) |> Option.defaultValue [])
      Body = body }

let answerIn (configuration: Configuration) (world: World) (request: Service.HostRequest) =
    SimulatedHost.run true world (Service.handle configuration request)

let private hasLineBreak (value: string) = value.Contains '\r' || value.Contains '\n'

/// The exact refusal: status, the code-only body, the audit outcome, no
/// token, and headers an injected line break cannot have reached.
let assertRefused (refusal: Refusal) (context: string) (response: Service.HostResponse, audit: Service.AuditRecord) =
    Assert.True(Protocol.status refusal = response.Status, $"{context}: expected {Protocol.status refusal} {code refusal}, got {response.Status} {response.Body}")
    Assert.True(encodeRefusal refusal = response.Body, $"{context}: expected body {encodeRefusal refusal}, got {response.Body}")
    Assert.True(code refusal = audit.Outcome, $"{context}: audit outcome {audit.Outcome}")
    Assert.Contains(("Cache-Control", "no-store"), response.Headers)

    for name, value in response.Headers do
        Assert.True(not (hasLineBreak name || hasLineBreak value), $"{context}: header {name} carries a line break")

    Assert.DoesNotContain("Token", response.Body)

/// Nothing the audit record holds came from the request: its application is
/// registered or absent.
let assertAuditClean (registered: string list) (audit: Service.AuditRecord) =
    Assert.True(audit.Application |> Option.forall (fun name -> List.contains name registered), $"audit names {audit.Application}")

/// How many requests reached the provider between two worlds.
let providerCalls (before: World) (after: World) = after.Requests.Length - before.Requests.Length

/// The parameters of a form-encoded provider request body.
let formOf (body: string) =
    body.Split('&', StringSplitOptions.RemoveEmptyEntries)
    |> Array.map (fun pair ->
        let parts = pair.Split('=', 2)
        Uri.UnescapeDataString(parts[0].Replace('+', ' ')), Uri.UnescapeDataString((if parts.Length > 1 then parts[1] else "").Replace('+', ' ')))
    |> List.ofArray
