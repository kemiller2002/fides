namespace Fides.Authority

open System
open System.Security.Cryptography
open System.Text
open Fides

/// What the authority keeps in its store, and how it is written. A lookup
/// key is always the SHA-256 of the secret that finds the record, so the
/// store's contents alone open nothing; GitHub's tokens are sealed with
/// AES-256-GCM under a key the store never sees (FID-CEN-008).
module Records =
    let private utf8 (text: string) = Encoding.UTF8.GetBytes text

    /// The store key for a secret value: its SHA-256.
    let digest (secret: string) = SHA256.HashData(utf8 secret) |> Pkce.base64Url

    /// Whether two texts are equal, in time that does not depend on where
    /// they differ.
    let same (a: string) (b: string) = CryptographicOperations.FixedTimeEquals(ReadOnlySpan(utf8 a), ReadOnlySpan(utf8 b))

    let private seconds (instant: DateTimeOffset) = JsonWrite.Number(instant.ToUnixTimeSeconds())

    let private instant (name: string) element = JsonRead.int64 name element |> Option.map DateTimeOffset.FromUnixTimeSeconds

    let private text (pairs: (string * string) list) =
        JsonWrite.render (JsonWrite.Object(pairs |> List.map (fun (name, value) -> name, JsonWrite.String value)))

    /// An authorization request waiting for the person to come back from GitHub.
    type Pending =
        { ClientId: string
          RedirectUri: string
          State: string
          Nonce: string
          Challenge: string
          /// The PKCE verifier of the upstream leg.
          Verifier: string
          /// The digest of the browser's flow cookie: only the browser that
          /// started this sign-in can finish it.
          Flow: string }

    let encodePending (pending: Pending) =
        text
            [ "client", pending.ClientId
              "redirect", pending.RedirectUri
              "state", pending.State
              "nonce", pending.Nonce
              "challenge", pending.Challenge
              "verifier", pending.Verifier
              "flow", pending.Flow ]

    let decodePending (value: string) =
        value
        |> JsonRead.object (fun e ->
            match JsonRead.string "client" e, JsonRead.string "redirect" e, JsonRead.string "state" e, JsonRead.string "nonce" e with
            | Some client, Some redirect, Some state, Some nonce ->
                match JsonRead.string "challenge" e, JsonRead.string "verifier" e, JsonRead.string "flow" e with
                | Some challenge, Some verifier, Some flow ->
                    Some { ClientId = client; RedirectUri = redirect; State = state; Nonce = nonce; Challenge = challenge; Verifier = verifier; Flow = flow }
                | _ -> None
            | _ -> None)

    /// An authorization code issued to one application for one session.
    type Code =
        { ClientId: string
          RedirectUri: string
          Nonce: string
          Challenge: string
          Session: string }

    let encodeCode (code: Code) =
        text [ "client", code.ClientId; "redirect", code.RedirectUri; "nonce", code.Nonce; "challenge", code.Challenge; "session", code.Session ]

    let decodeCode (value: string) =
        value
        |> JsonRead.object (fun e ->
            match JsonRead.string "client" e, JsonRead.string "redirect" e, JsonRead.string "nonce" e, JsonRead.string "challenge" e, JsonRead.string "session" e with
            | Some client, Some redirect, Some nonce, Some challenge, Some session ->
                Some { ClientId = client; RedirectUri = redirect; Nonce = nonce; Challenge = challenge; Session = session }
            | _ -> None)

    /// A refresh token: one application's, one session's, one family's.
    type Refresh =
        { ClientId: string
          Session: string
          Family: string }

    let encodeRefresh (refresh: Refresh) = text [ "client", refresh.ClientId; "session", refresh.Session; "family", refresh.Family ]

    let decodeRefresh (value: string) =
        value
        |> JsonRead.object (fun e ->
            match JsonRead.string "client" e, JsonRead.string "session" e, JsonRead.string "family" e with
            | Some client, Some session, Some family -> Some { ClientId = client; Session = session; Family = family }
            | _ -> None)

    /// A central session. `Grant` is GitHub's token grant, sealed.
    type Session =
        { Subject: string
          Login: string
          Name: string
          AuthenticatedAt: DateTimeOffset
          SeenAt: DateTimeOffset
          /// The instant the session ends whatever its use.
          EndsAt: DateTimeOffset
          Grant: string }

    let encodeSession (session: Session) =
        JsonWrite.render (
            JsonWrite.Object
                [ "sub", JsonWrite.String session.Subject
                  "login", JsonWrite.String session.Login
                  "name", JsonWrite.String session.Name
                  "auth", seconds session.AuthenticatedAt
                  "seen", seconds session.SeenAt
                  "ends", seconds session.EndsAt
                  "grant", JsonWrite.String session.Grant ]
        )

    let decodeSession (value: string) =
        value
        |> JsonRead.object (fun e ->
            match JsonRead.string "sub" e, JsonRead.string "login" e, JsonRead.string "name" e, JsonRead.string "grant" e with
            | Some subject, Some login, Some name, Some grant ->
                match instant "auth" e, instant "seen" e, instant "ends" e with
                | Some auth, Some seen, Some ends ->
                    Some { Subject = subject; Login = login; Name = name; AuthenticatedAt = auth; SeenAt = seen; EndsAt = ends; Grant = grant }
                | _ -> None
            | _ -> None)

    /// A sign-out waiting for the person whose session the browser holds to
    /// say whether that session ends too (FID-CEN-023).
    type Question =
        { ClientId: string
          /// The registered address to return to, or nothing.
          Target: string
          State: string
          /// How the sign-out that led here ended, for the application.
          Outcome: string
          /// The session the question is about: only its browser may answer.
          Session: string
          Subject: string
          Login: string }

    let encodeQuestion (question: Question) =
        text
            [ "client", question.ClientId
              "target", question.Target
              "state", question.State
              "outcome", question.Outcome
              "session", question.Session
              "sub", question.Subject
              "login", question.Login ]

    let decodeQuestion (value: string) =
        value
        |> JsonRead.object (fun e ->
            match JsonRead.string "client" e, JsonRead.string "target" e, JsonRead.string "state" e, JsonRead.string "outcome" e with
            | Some client, Some target, Some state, Some outcome ->
                match JsonRead.string "session" e, JsonRead.string "sub" e, JsonRead.string "login" e with
                | Some session, Some subject, Some login ->
                    Some { ClientId = client; Target = target; State = state; Outcome = outcome; Session = session; Subject = subject; Login = login }
                | _ -> None
            | _ -> None)

    let private grantText (grant: TokenGrant) =
        JsonWrite.render (
            JsonWrite.Object
                [ "a", JsonWrite.String(Secret.reveal grant.AccessToken)
                  "ax", seconds grant.AccessTokenExpiresAt
                  "r", JsonWrite.String(Secret.reveal grant.RefreshToken)
                  "rx", seconds grant.RefreshTokenExpiresAt ]
        )

    let private grantOf (value: string) : TokenGrant option =
        value
        |> JsonRead.object (fun e ->
            match JsonRead.string "a" e, instant "ax" e, JsonRead.string "r" e, instant "rx" e with
            | Some access, Some accessExpires, Some refresh, Some refreshExpires ->
                Some
                    { AccessToken = Secret.create access
                      AccessTokenExpiresAt = accessExpires
                      RefreshToken = Secret.create refresh
                      RefreshTokenExpiresAt = refreshExpires }
            | _ -> None)

    [<Literal>]
    let private SealPrefix = "fsg1"

    let private sealKey (key: SealingKey) =
        HKDF.DeriveKey(HashAlgorithmName.SHA256, utf8 (Secret.reveal key), 32, [||], utf8 "fides-authority-grant-seal-v1")

    /// Seals GitHub's grant for the session it belongs to. `nonce` is 12
    /// fresh random bytes; the session's key is authenticated with the
    /// ciphertext, so a sealed grant moved to another session does not open.
    let sealGrant (keys: CookieSeal.SealingKeys) (nonce: byte array) (sessionKey: string) (grant: TokenGrant) =
        let plain = utf8 (grantText grant)
        let cipher = Array.zeroCreate<byte> plain.Length
        let tag = Array.zeroCreate<byte> 16
        use aes = new AesGcm(sealKey keys.Current, 16)
        aes.Encrypt(nonce, plain, cipher, tag, utf8 sessionKey)
        String.Join(".", [| SealPrefix; Pkce.base64Url nonce; Pkce.base64Url cipher; Pkce.base64Url tag |])

    let private fromBase64Url (value: string) =
        try
            let padded = value.Replace('-', '+').Replace('_', '/')
            Some(Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=')))
        with :? FormatException ->
            None

    /// Opens a sealed grant with the current key, or the previous one while
    /// the operator keeps it. Anything that does not open is `None`.
    let openGrant (keys: CookieSeal.SealingKeys) (sessionKey: string) (value: string) : TokenGrant option =
        match value.Split '.' with
        | [| SealPrefix; nonce; cipher; tag |] ->
            match fromBase64Url nonce, fromBase64Url cipher, fromBase64Url tag with
            | Some nonce, Some cipher, Some tag when nonce.Length = 12 && tag.Length = 16 ->
                keys.Current :: Option.toList keys.Previous
                |> List.tryPick (fun key ->
                    try
                        let plain = Array.zeroCreate<byte> cipher.Length
                        use aes = new AesGcm(sealKey key, 16)
                        aes.Decrypt(nonce, cipher, tag, plain, utf8 sessionKey)
                        grantOf (Encoding.UTF8.GetString plain)
                    with :? CryptographicException ->
                        None)
            | _ -> None
        | _ -> None
