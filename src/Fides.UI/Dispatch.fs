/// The one stateful edge: holds the engine's model between WebAssembly calls,
/// draws the clock and the random bytes the pure engine is given, speaks JSON
/// through Limen's generated codec, and turns the tab record into the opaque
/// text the host keeps in session storage. No decision is made here.
module Fides.UI.Dispatch

open System
open System.Security.Cryptography
open Fides
open Fides.Client
open Fides.JsonWrite
open Limen.Contract.Core

/// The tab record as text: the pending sign-in and the return target. It
/// holds a PKCE verifier, so the host keeps it in this tab's session storage
/// only, and it is consumed by the first callback.
let encodeTab (tab: Engine.TabRecord) =
    match tab.Pending with
    | None when tab.ReturnTo.IsNone -> ""
    | _ ->
        render (
            objectOf
                [ "pending", tab.Pending |> Option.map (Fides.Client.Codec.encodePending >> String)
                  "returnTo", tab.ReturnTo |> Option.map String ]
        )

let decodeTab (text: string) : Engine.TabRecord =
    if String.IsNullOrWhiteSpace text then
        Engine.TabRecord.empty
    else
        text
        |> JsonRead.object (fun root ->
            Some
                { Engine.TabRecord.Pending = JsonRead.string "pending" root |> Option.bind Fides.Client.Codec.decodePending
                  Engine.TabRecord.ReturnTo = JsonRead.string "returnTo" root })
        |> Option.defaultValue Engine.TabRecord.empty

let mutable private model = Engine.initial Engine.TabRecord.empty

/// Starts from what the host kept for this tab.
let restore (tabText: string) = model <- Engine.initial (decodeTab tabText)

/// What the host must keep for this tab now ("" means remove it).
let snapshot () = encodeTab (Engine.tab model)

let handle (json: string) : string =
    match Codec.parseBrowserToEngineMessage json with
    | Error error ->
        // A message outside the contract is a compatibility failure, not an
        // application event: the engine does not transition on it.
        failwith ("Browser message outside the Limen contract at " + error.Path + ": expected " + error.Expected + ", found " + error.Found)
    | Ok message ->
        let inputs: Engine.Inputs =
            { Now = DateTimeOffset.UtcNow
              Entropy = RandomNumberGenerator.GetBytes 69 }

        let next, response = Engine.handle inputs model message
        model <- next
        Codec.serializeEngineToBrowserMessage response
