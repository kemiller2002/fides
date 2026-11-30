namespace Fides.Client

open System
open Fides

/// One browser store (session storage or local storage), as the host
/// provides it. Implementations must not throw.
type Storage =
    { Read: string -> Async<string option>
      Write: string -> string -> Async<unit>
      Remove: string -> Async<unit> }

/// What the host (a Limen kernel, or JavaScript interop) provides. The client
/// itself touches no browser API.
type ClientPorts =
    { /// POSTs a JSON body to the exchange path (`/v1/token` and so on) with
      /// `Content-Type: application/json`. Must not throw: a failure is `Failed`.
      PostToExchange: string -> string -> Async<HttpOutcome>
      /// This tab's session storage.
      TabStorage: Storage
      /// Local storage, shared by the origin's tabs.
      DeviceStorage: Storage
      /// Sends the browser to a URL (the provider's authorize page).
      Navigate: string -> Async<unit>
      /// Replaces the address bar's URL without navigating (removes `code` and `state`).
      ReplaceAddress: string -> Async<unit>
      /// Tells the origin's other tabs something; never carries a token.
      Broadcast: string -> unit
      Now: unit -> DateTimeOffset
      /// Cryptographically secure random bytes (`crypto.getRandomValues`).
      RandomBytes: int -> byte array }

/// How sign-out ended. Local state is cleared whatever the result.
type SignOutResult =
    | RevokedAtProvider
    | RevocationFailed of reason: string
    | NothingToRevoke
