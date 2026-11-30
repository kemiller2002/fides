namespace Fides

open System
open System.Security.Cryptography
open System.Text

/// Binds a grant to the application whose sign-in issued it, statelessly
/// (FID-AUZ-009, DF-FIDES-2026-0012). The refresh token handed to the client
/// is the provider's refresh token wrapped with two tags:
///
/// `fgb2.<refresh tag>.<access tag>.<provider refresh token>`
///
/// Each tag is HMAC-SHA256 under a key derived from the operator's grant-binding
/// key and the provider client id, over the purpose, the application id and
/// the token. Only the exchange can make a tag, and a tag made for one
/// application never verifies for another, even when both share one provider
/// client (DF-FIDES-2026-0016). The refresh tag lets the application refresh
/// the grant; the access tag lets it revoke the access token issued with it.
/// The client treats the refresh token as opaque, as before.
///
/// The binding key is the operator's own secret, separate from the provider
/// client secret (DF-FIDES-2026-0017, WI-0051): rotating the client secret
/// leaves every binding valid. A tag is made with the current binding key and
/// verifies under the current or the previous key, so the binding key rotates
/// without signing anyone out. `fgb1` tags, derived from the client secret,
/// are not accepted.
module GrantBinding =
    [<Literal>]
    let Prefix = "fgb2"

    /// The superseded generation, derived from the client secret. It is
    /// refused, never read as an unbound provider token.
    [<Literal>]
    let private SupersededPrefix = "fgb1"

    /// The shortest binding key the exchange accepts, in characters.
    [<Literal>]
    let MinimumKeyLength = 32

    /// The keys a binding is made and checked with. Tags are made with
    /// `Current`; a tag made with `Previous` still verifies, for as long as the
    /// operator keeps it, so the key can rotate while sessions are live.
    type BindingKeys = { Current: BindingKey; Previous: BindingKey option }

    /// Reads the secret store's value: a JSON object
    /// `{"current": "...", "previous": "..."}`, `previous` optional. A value
    /// that is not that, or whose keys are shorter than `MinimumKeyLength`,
    /// is not a usable key and yields `Error ()`; the value is never reported.
    let parseKeys (value: string) : Result<BindingKeys, unit> =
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

    let private derive (key: BindingKey) (credentials: ClientCredentials) =
        HMACSHA256.HashData(utf8 (Secret.reveal key), utf8 ("fides-grant-binding-v2\n" + credentials.ClientId))

    let private tagWith (key: BindingKey) (credentials: ClientCredentials) (ApplicationId application) (purpose: string) (token: string) =
        HMACSHA256.HashData(derive key credentials, utf8 (String.Join("\n", [| purpose; application; token |])))
        |> Pkce.base64Url

    let private matches (expected: string) (presented: string) =
        CryptographicOperations.FixedTimeEquals(utf8 expected, utf8 presented)

    /// Whether `presented` is the tag any accepted key makes. Every key is
    /// tried, so the time taken does not say which one matched.
    let private verifies (keys: BindingKeys) (credentials: ClientCredentials) application purpose token (presented: string) =
        (keys.Current :: Option.toList keys.Previous)
        |> List.map (fun key -> matches (tagWith key credentials application purpose token) presented)
        |> List.fold (||) false

    /// The grant as the exchange hands it to `application`'s client, tagged
    /// with the current binding key.
    let bind (keys: BindingKeys) (credentials: ClientCredentials) (application: Fides.ApplicationId) (grant: TokenGrant) : TokenGrant =
        let raw = Secret.reveal grant.RefreshToken
        let refreshTag = tagWith keys.Current credentials application "refresh" raw
        let accessTag = tagWith keys.Current credentials application "access" (Secret.reveal grant.AccessToken)
        { grant with RefreshToken = Secret.create (String.Join(".", [| Prefix; refreshTag; accessTag; raw |])) }

    /// A refresh token as a client presented it.
    type Presented =
        | Bound of refreshTag: string * accessTag: string * raw: string
        /// A provider refresh token issued before binding (protocol 1.x).
        | Unbound of raw: string
        | Malformed

    let read (token: string) =
        if token.StartsWith(Prefix + ".", StringComparison.Ordinal) then
            match token.Split('.', 4) with
            | [| _; refreshTag; accessTag; raw |] when refreshTag.Length > 0 && accessTag.Length > 0 && raw.Length > 0 ->
                Bound(refreshTag, accessTag, raw)
            | _ -> Malformed
        elif token.StartsWith(SupersededPrefix + ".", StringComparison.Ordinal) then
            Malformed
        else
            Unbound token

    /// The provider refresh token to refresh through `application`, if the
    /// presented token was issued through it (or is a 1.x token and the
    /// operator still accepts those).
    let refreshable (unbound: UnboundGrants) (keys: BindingKeys) (credentials: ClientCredentials) (application: Fides.ApplicationId) (presented: string) : RefreshToken option =
        match read presented, unbound with
        | Bound(refreshTag, _, raw), _ when verifies keys credentials application "refresh" raw refreshTag -> Some(Secret.create raw)
        | Unbound raw, Accept -> Some(Secret.create raw)
        | _ -> None

    /// Whether `application` may revoke the access token: the bound refresh
    /// token presented with it carries this application's tag for exactly
    /// that access token.
    let revocable (unbound: UnboundGrants) (keys: BindingKeys) (credentials: ClientCredentials) (application: Fides.ApplicationId) (accessToken: string) (refreshToken: string option) =
        match refreshToken |> Option.map read, unbound with
        | Some(Bound(_, accessTag, _)), _ -> verifies keys credentials application "access" accessToken accessTag
        | (None | Some(Unbound _)), Accept -> true
        | _ -> false

    /// Whether the access token and the bound refresh token presented with it
    /// were both issued through `application`. Stricter than `revocable`: the
    /// whole-grant revocation (FID-SES-010) reaches every application sharing
    /// the provider client, so it never accepts an unbound (1.x) token or a
    /// missing refresh token, whatever the operator's `UnboundGrants` policy.
    let owns (keys: BindingKeys) (credentials: ClientCredentials) (application: Fides.ApplicationId) (accessToken: string) (refreshToken: string) =
        match read refreshToken with
        | Bound(refreshTag, accessTag, raw) ->
            verifies keys credentials application "access" accessToken accessTag
            && verifies keys credentials application "refresh" raw refreshTag
        | Unbound _ | Malformed -> false
