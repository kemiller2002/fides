namespace Fides.Authority

open System
open System.Collections.Generic
open System.Security.Cryptography
open Microsoft.IdentityModel.JsonWebTokens
open Microsoft.IdentityModel.Tokens
open Fides

/// Signed tokens (FID-CEN-004). Signing and validation are
/// Microsoft.IdentityModel's; the keys are RSA keys the operator keeps in the
/// secret store. Only RS256 is ever accepted, so a token cannot choose a
/// weaker algorithm.
module Jose =
    /// The only signing algorithm.
    [<Literal>]
    let Algorithm = "RS256"

    /// The smallest RSA key the authority signs with.
    [<Literal>]
    let MinimumKeyBits = 2048

    /// The type of an access token (RFC 9068).
    [<Literal>]
    let AccessTokenType = "at+jwt"

    /// The type of an ID token.
    [<Literal>]
    let IdTokenType = "JWT"

    /// A signing key. It prints only its public identifier.
    [<StructuredFormatDisplay("{Display}")>]
    type SigningKey =
        { KeyId: string
          Key: RsaSecurityKey }

        member this.Display = $"SigningKey {this.KeyId}"
        override this.ToString() = this.Display

    /// The first key signs; every key verifies, so a retired key still
    /// verifies the tokens it signed while they live.
    type SigningKeys = SigningKey list

    /// A key from its PEM text. Anything that is not an RSA private key of at
    /// least `MinimumKeyBits` is refused, and the text is never reported.
    let load (pem: string) : Result<SigningKey, unit> =
        try
            let rsa = RSA.Create()
            rsa.ImportFromPem(pem.AsSpan())

            if rsa.KeySize < MinimumKeyBits then
                Error()
            else
                let id = rsa.ExportSubjectPublicKeyInfo() |> SHA256.HashData |> Pkce.base64Url |> fun text -> text.Substring(0, 16)
                Ok { KeyId = id; Key = RsaSecurityKey(rsa, KeyId = id) }
        with _ ->
            Error()

    /// The public keys as a JSON Web Key Set. It holds no private value.
    let jwks (keys: SigningKeys) =
        let key (signing: SigningKey) =
            let parameters = signing.Key.Rsa.ExportParameters false

            JsonWrite.Object
                [ "kty", JsonWrite.String "RSA"
                  "use", JsonWrite.String "sig"
                  "alg", JsonWrite.String Algorithm
                  "kid", JsonWrite.String signing.KeyId
                  "n", JsonWrite.String(Pkce.base64Url (nonNull parameters.Modulus))
                  "e", JsonWrite.String(Pkce.base64Url (nonNull parameters.Exponent)) ]

        JsonWrite.render (JsonWrite.Object [ "keys", JsonWrite.Array(keys |> List.map key) ])

    /// What a token asserts, apart from the times the signer sets.
    type Claims =
        { Issuer: string
          Audience: string
          Subject: string
          /// Further claims: text or whole numbers.
          Other: (string * obj) list }

    /// One further claim.
    let claim (name: string) (value: 'a) : string * obj = name, nonNull (box value)

    /// A token of the given type, signed by the first key, valid from
    /// `issuedAt` for `lifetime`.
    let sign (keys: SigningKeys) (tokenType: string) (issuedAt: DateTimeOffset) (lifetime: TimeSpan) (claims: Claims) =
        let descriptor =
            SecurityTokenDescriptor(
                Issuer = claims.Issuer,
                Audience = claims.Audience,
                TokenType = tokenType,
                IssuedAt = Nullable issuedAt.UtcDateTime,
                NotBefore = Nullable issuedAt.UtcDateTime,
                Expires = Nullable (issuedAt + lifetime).UtcDateTime,
                SigningCredentials = SigningCredentials(keys.Head.Key, Algorithm),
                Claims = Dictionary<string, obj>(dict (claim "sub" claims.Subject :: claims.Other))
            )

        JsonWebTokenHandler(SetDefaultTimesOnTokenCreation = false).CreateToken descriptor

    /// How strictly a token's lifetime is checked.
    type Lifetime =
        /// The token must be current at this instant.
        | CurrentAt of DateTimeOffset
        /// An expired token is still read: only for a logout hint, which
        /// proves who asks, not that they may still act.
        | AnyAge

    /// The clock difference tolerated between the authority's instances.
    let clockSkew = TimeSpan.FromSeconds 30.

    /// A token's claims, if it is one of ours: signed by a current key with
    /// RS256, of the expected type, issuer and audience, and current.
    /// Anything else is `Error ()`; why is not reported to the caller.
    let verify (keys: SigningKeys) (tokenType: string) (issuer: string) (audiences: string list) (lifetime: Lifetime) (token: string) : Result<Map<string, string>, unit> =
        if String.IsNullOrEmpty token || token.Length > 8192 || audiences.IsEmpty then
            Error()
        else
            let parameters =
                TokenValidationParameters(
                    ValidIssuer = issuer,
                    ValidateIssuer = true,
                    ValidAudiences = audiences,
                    ValidateAudience = true,
                    IssuerSigningKeys = (keys |> List.map (fun key -> key.Key :> SecurityKey)),
                    ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true,
                    ValidAlgorithms = [ Algorithm ],
                    ValidTypes = [ tokenType ],
                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    LifetimeValidator =
                        LifetimeValidator(fun notBefore expires _ _ ->
                            match lifetime with
                            | AnyAge -> true
                            | CurrentAt now ->
                                expires.HasValue
                                && now.UtcDateTime < expires.Value
                                && (not notBefore.HasValue || notBefore.Value <= now.UtcDateTime + clockSkew))
                )

            try
                let result = JsonWebTokenHandler().ValidateTokenAsync(token, parameters).GetAwaiter().GetResult()

                if result.IsValid then
                    Ok(result.Claims |> Seq.map (fun pair -> pair.Key, string pair.Value) |> Map.ofSeq)
                else
                    Error()
            with _ ->
                Error()
