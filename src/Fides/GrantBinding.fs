namespace Fides

open System
open System.Security.Cryptography
open System.Text

/// Binds a grant to the application whose sign-in issued it, statelessly
/// (FID-AUZ-009, DF-FIDES-2026-0012). The refresh token handed to the client
/// is the provider's refresh token wrapped with two tags:
///
/// `fgb1.<refresh tag>.<access tag>.<provider refresh token>`
///
/// Each tag is HMAC-SHA256 under a key derived from the application's
/// provider client secret and client id, over the purpose, the application id
/// and the token. Only the exchange can make a tag, and a tag made for one
/// application never verifies for another, even when both share one provider
/// client (DF-FIDES-2026-0016). The refresh tag lets the application refresh
/// the grant; the access tag lets it revoke the access token issued with it.
/// The client treats the refresh token as opaque, as before.
///
/// Rotating the client secret invalidates every bound refresh token: each
/// person signs in again.
module GrantBinding =
    [<Literal>]
    let Prefix = "fgb1"

    let private utf8 (value: string) = Encoding.UTF8.GetBytes value

    let private key (credentials: ClientCredentials) =
        HMACSHA256.HashData(utf8 (Secret.reveal credentials.ClientSecret), utf8 ("fides-grant-binding-v1\n" + credentials.ClientId))

    let private tag (credentials: ClientCredentials) (ApplicationId application) (purpose: string) (token: string) =
        HMACSHA256.HashData(key credentials, utf8 (String.Join("\n", [| purpose; application; token |])))
        |> Pkce.base64Url

    let private matches (expected: string) (presented: string) =
        CryptographicOperations.FixedTimeEquals(utf8 expected, utf8 presented)

    /// The grant as the exchange hands it to `application`'s client.
    let bind (credentials: ClientCredentials) (application: Fides.ApplicationId) (grant: TokenGrant) : TokenGrant =
        let raw = Secret.reveal grant.RefreshToken
        let refreshTag = tag credentials application "refresh" raw
        let accessTag = tag credentials application "access" (Secret.reveal grant.AccessToken)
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
        else
            Unbound token

    /// The provider refresh token to refresh through `application`, if the
    /// presented token was issued through it (or is a 1.x token and the
    /// operator still accepts those).
    let refreshable (unbound: UnboundGrants) (credentials: ClientCredentials) (application: Fides.ApplicationId) (presented: string) : RefreshToken option =
        match read presented, unbound with
        | Bound(refreshTag, _, raw), _ when matches (tag credentials application "refresh" raw) refreshTag -> Some(Secret.create raw)
        | Unbound raw, Accept -> Some(Secret.create raw)
        | _ -> None

    /// Whether `application` may revoke the access token: the bound refresh
    /// token presented with it carries this application's tag for exactly
    /// that access token.
    let revocable (unbound: UnboundGrants) (credentials: ClientCredentials) (application: Fides.ApplicationId) (accessToken: string) (refreshToken: string option) =
        match refreshToken |> Option.map read, unbound with
        | Some(Bound(_, accessTag, _)), _ -> matches (tag credentials application "access" accessToken) accessTag
        | (None | Some(Unbound _)), Accept -> true
        | _ -> false

    /// Whether the access token and the bound refresh token presented with it
    /// were both issued through `application`. Stricter than `revocable`: the
    /// whole-grant revocation (FID-SES-010) reaches every application sharing
    /// the provider client, so it never accepts an unbound (1.x) token or a
    /// missing refresh token, whatever the operator's `UnboundGrants` policy.
    let owns (credentials: ClientCredentials) (application: Fides.ApplicationId) (accessToken: string) (refreshToken: string) =
        match read refreshToken with
        | Bound(refreshTag, accessTag, raw) ->
            matches (tag credentials application "access" accessToken) accessTag
            && matches (tag credentials application "refresh" raw) refreshTag
        | Unbound _ | Malformed -> false
