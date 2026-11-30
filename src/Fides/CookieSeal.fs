namespace Fides

open System
open System.Security.Cryptography
open System.Text

/// Seals the refresh token into an opaque cookie value (WI-0064, protocol
/// section 7, DF-FIDES-2026-0019).
///
/// `fsc1.<key id>.<nonce>.<ciphertext and tag>`, each part base64url.
/// AES-256-GCM under a key derived by HKDF-SHA256 from the operator's sealing
/// key. The plaintext is `{application, refreshToken, expiresAt, persistent}`;
/// the associated data is the format version, the application id and the
/// cookie name, so a value cannot be replayed for another application or under
/// another name, and a changed byte fails authentication. The nonce is drawn
/// fresh for every seal by the caller (it is an effect, so this module stays
/// pure).
///
/// The sealing key is its own operator secret: it encrypts where the binding
/// key authenticates, and it rotates the same way. A value is sealed with the
/// current key and opens under the current or the previous one; the key id
/// names which.
module CookieSeal =
    [<Literal>]
    let Prefix = "fsc1"

    /// The shortest sealing key the exchange accepts, in characters.
    [<Literal>]
    let MinimumKeyLength = 32

    /// The nonce length AES-GCM takes, in bytes.
    [<Literal>]
    let NonceLength = 12

    [<Literal>]
    let private TagLength = 16

    /// A cookie's name: one per application, so applications sharing the
    /// exchange never read or overwrite one another's.
    let cookieName (Fides.ApplicationId application) = "__Secure-fides-" + application

    /// `current` seals; `previous`, while the operator keeps it, still opens.
    type SealingKeys = { Current: SealingKey; Previous: SealingKey option }

    /// Reads the secret store's value: `{"current": "...", "previous": "..."}`,
    /// `previous` optional. Anything else, or a key shorter than
    /// `MinimumKeyLength`, yields `Error ()`; the value is never reported.
    let parseKeys (value: string) : Result<SealingKeys, unit> =
        let acceptable (key: string) = key.Length >= MinimumKeyLength

        let read element =
            match JsonRead.string "current" element, JsonRead.string "previous" element with
            | Some current, None when acceptable current -> Some { Current = Secret.create current; Previous = None }
            | Some current, Some previous when acceptable current && acceptable previous ->
                Some { Current = Secret.create current; Previous = Some(Secret.create previous) }
            | _ -> None

        match JsonRead.object read value with
        | Some keys -> Ok keys
        | None -> Error()

    let private utf8 (value: string) = Encoding.UTF8.GetBytes value

    /// Names a key without revealing it: a truncated HMAC under a fixed label.
    let keyId (key: SealingKey) =
        HMACSHA256.HashData(utf8 (Secret.reveal key), utf8 "fides-sealing-key-id-v1")[0..5] |> Pkce.base64Url

    let private deriveKey (key: SealingKey) =
        HKDF.DeriveKey(HashAlgorithmName.SHA256, utf8 (Secret.reveal key), 32, [||], utf8 "fides-refresh-cookie-seal-v1")

    let private associatedData (application: Fides.ApplicationId) =
        let (Fides.ApplicationId id) = application
        utf8 (String.Join("\n", [| Prefix; id; cookieName application |]))

    /// What a cookie holds. `Persistent` keeps the cookie's lifetime across
    /// refreshes: the exchange reads it back instead of trusting a request.
    type Contents =
        { Application: Fides.ApplicationId
          RefreshToken: string
          ExpiresAt: DateTimeOffset
          Persistent: bool }

    let private plaintext (contents: Contents) =
        let (Fides.ApplicationId id) = contents.Application

        JsonWrite.render (
            JsonWrite.Object
                [ "application", JsonWrite.String id
                  "refreshToken", JsonWrite.String contents.RefreshToken
                  "expiresAt", JsonWrite.Number(contents.ExpiresAt.ToUnixTimeSeconds())
                  "persistent", JsonWrite.Bool contents.Persistent ]
        )

    let private contentsFrom (text: string) =
        text
        |> JsonRead.object (fun root ->
            match
                JsonRead.string "application" root,
                JsonRead.string "refreshToken" root,
                JsonRead.int64 "expiresAt" root,
                JsonRead.bool "persistent" root
            with
            | Some application, Some token, Some expiresAt, Some persistent when token.Length > 0 ->
                Some
                    { Application = Fides.ApplicationId application
                      RefreshToken = token
                      ExpiresAt = DateTimeOffset.FromUnixTimeSeconds expiresAt
                      Persistent = persistent }
            | _ -> None)

    /// Seals `contents` under the current key with `nonce` (12 random bytes,
    /// never reused). Another length is a programming error.
    let sealWith (nonce: byte array) (keys: SealingKeys) (contents: Contents) : string =
        if nonce.Length <> NonceLength then
            invalidArg (nameof nonce) "a seal needs exactly 12 nonce bytes"

        let key = deriveKey keys.Current
        let clear = utf8 (plaintext contents)
        let cipher = Array.zeroCreate<byte> clear.Length
        let tag = Array.zeroCreate<byte> TagLength
        use aes = new AesGcm(key, TagLength)
        aes.Encrypt(nonce, clear, cipher, tag, associatedData contents.Application)
        let body = Array.append cipher tag

        String.Join(".", [| Prefix; keyId keys.Current; Pkce.base64Url nonce; Pkce.base64Url body |])

    /// Why a cookie value was not opened. The exchange answers every one as
    /// `cookie_invalid`; the reason is for tests and for nothing else.
    type Refusal =
        | NotSealed
        | UnknownKey
        | Failed
        | WrongApplication
        | Expired

    let private fromBase64Url (text: string) =
        try
            let padded = text.Replace('-', '+').Replace('_', '/')
            let padded = padded + String('=', (4 - padded.Length % 4) % 4)
            Some(Convert.FromBase64String padded)
        with :? FormatException ->
            None

    /// Opens a cookie value for `application` at `now`. It opens only under a
    /// key the operator still holds, only for the application it was sealed
    /// for, and only before its own expiry.
    let unseal (keys: SealingKeys) (application: Fides.ApplicationId) (now: DateTimeOffset) (value: string) : Result<Contents, Refusal> =
        match value.Split('.') with
        | [| prefix; id; nonce; body |] when prefix = Prefix ->
            let candidates = keys.Current :: Option.toList keys.Previous

            match candidates |> List.tryFind (fun key -> keyId key = id), fromBase64Url nonce, fromBase64Url body with
            | None, _, _ -> Error UnknownKey
            | Some _, Some nonce, Some body when nonce.Length = NonceLength && body.Length > TagLength ->
                let key = candidates |> List.find (fun key -> keyId key = id)
                let cipher = body[.. body.Length - TagLength - 1]
                let tag = body[body.Length - TagLength ..]
                let clear = Array.zeroCreate<byte> cipher.Length
                use aes = new AesGcm(deriveKey key, TagLength)

                try
                    aes.Decrypt(nonce, cipher, tag, clear, associatedData application)

                    match contentsFrom (Encoding.UTF8.GetString clear) with
                    | None -> Error Failed
                    | Some contents when contents.Application <> application -> Error WrongApplication
                    | Some contents when contents.ExpiresAt <= now -> Error Expired
                    | Some contents -> Ok contents
                with :? CryptographicException ->
                    Error Failed
            | Some _, _, _ -> Error NotSealed
        | _ -> Error NotSealed

    /// The `Set-Cookie` value that sets `sealed` for `application`: host-only
    /// (no `Domain`), path `/v2`, `Secure`, `HttpOnly`, `SameSite=Strict`, and
    /// a `Max-Age` only for a persistent cookie (a session cookie has none).
    let setCookie (application: Fides.ApplicationId) (sealedValue: string) (maxAge: int64 option) =
        let age =
            match maxAge with
            | Some seconds -> $"; Max-Age={seconds}"
            | None -> ""

        $"{cookieName application}={sealedValue}; Path=/v2; Secure; HttpOnly; SameSite=Strict{age}"

    /// The `Set-Cookie` value that deletes the cookie.
    let deleteCookie (application: Fides.ApplicationId) =
        $"{cookieName application}=; Path=/v2; Secure; HttpOnly; SameSite=Strict; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT"

    /// The value of the application's cookie among a `Cookie` header's
    /// cookies: `None` when absent, and `Error ()` when the name appears more
    /// than once (which cannot be told apart safely).
    let fromCookieHeader (application: Fides.ApplicationId) (header: string) : Result<string option, unit> =
        let name = cookieName application

        let found =
            header.Split(';')
            |> Array.choose (fun part ->
                let part = part.Trim()
                let at = part.IndexOf '='

                if at > 0 && part.Substring(0, at) = name then Some(part.Substring(at + 1)) else None)

        match found with
        | [||] -> Ok None
        | [| one |] -> Ok(Some one)
        | _ -> Error()
