namespace Fides

/// Kinds of secret material. They exist only to keep secrets of different
/// kinds from being mixed up; nothing is ever an instance of them.
module SecretKind =
    [<AbstractClass; Sealed>]
    type AccessToken = class end

    [<AbstractClass; Sealed>]
    type RefreshToken = class end

    [<AbstractClass; Sealed>]
    type AuthorizationCode = class end

    [<AbstractClass; Sealed>]
    type CodeVerifier = class end

    [<AbstractClass; Sealed>]
    type ClientSecret = class end

    [<AbstractClass; Sealed>]
    type BindingKey = class end

    [<AbstractClass; Sealed>]
    type SealingKey = class end

    [<AbstractClass; Sealed>]
    type AppPrivateKey = class end

    [<AbstractClass; Sealed>]
    type InstallationToken = class end

/// Secret material: a token, code, verifier or client secret. It prints,
/// formats and interpolates as `<redacted>`, so a secret that reaches a log
/// line, an exception message or `%A` output by accident discloses nothing
/// (FID-EXC-005). The value is read only through `Secret.reveal`, at the
/// single point where it must cross a boundary.
[<Sealed; StructuredFormatDisplay("<redacted>")>]
type Secret<'kind>(value: string) =
    member internal _.Value = value
    override _.ToString() = "<redacted>"

    override this.Equals other =
        match other with
        | :? Secret<'kind> as secret -> secret.Value = this.Value
        | _ -> false

    override _.GetHashCode() = value.GetHashCode()

/// A GitHub (or other provider) user access token.
type AccessToken = Secret<SecretKind.AccessToken>

/// A provider refresh token.
type RefreshToken = Secret<SecretKind.RefreshToken>

/// An OAuth authorization code.
type AuthorizationCode = Secret<SecretKind.AuthorizationCode>

/// A PKCE code verifier (RFC 7636).
type CodeVerifier = Secret<SecretKind.CodeVerifier>

/// The OAuth client secret. It exists only in the exchange.
type ClientSecret = Secret<SecretKind.ClientSecret>

/// An operator-held key that signs grant bindings (WI-0051). It is neither
/// the provider's client secret nor derived from it.
type BindingKey = Secret<SecretKind.BindingKey>

/// An operator-held key that seals the refresh cookie (WI-0064, protocol
/// section 7). It encrypts, where the binding key authenticates, and is
/// neither the binding key nor the client secret.
type SealingKey = Secret<SecretKind.SealingKey>

/// A GitHub App's private key (PEM), held by a service's own runtime and never
/// by the public exchange (FID-SVC-002). It signs the short-lived JWT that
/// asks GitHub for an installation token.
type AppPrivateKey = Secret<SecretKind.AppPrivateKey>

/// A GitHub App installation token: a service's own, narrowly scoped, one-hour
/// credential (FID-SVC-002, FID-SVC-003). A different kind from `AccessToken`,
/// so a person's user-to-server token cannot be passed where a service's is
/// expected, or the reverse (FID-SVC-001).
type InstallationToken = Secret<SecretKind.InstallationToken>

module Secret =
    /// Wraps secret material.
    let create<'kind> (value: string) : Secret<'kind> = Secret<'kind> value

    /// The secret's value. Call it only where the value must leave Fides: a
    /// provider request, the exchange's response, or the client's store.
    let reveal (secret: Secret<'kind>) = secret.Value
