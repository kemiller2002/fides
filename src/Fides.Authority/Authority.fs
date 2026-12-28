namespace Fides.Authority

open Fides
open Fides.Effect
open Fides.Service

/// The central authority as an HTTP service: a host-neutral request in, an
/// effect producing a host-neutral response out. A request's `Path` carries
/// its query string after `?`.
module Authority =
    /// Whether a path is the authority's to answer.
    let serves (path: string) =
        let path, _ = Web.split path

        path = "/.well-known/openid-configuration"
        || path.StartsWith "/oauth2/"
        || path = Gateway.Prefix
        || path.StartsWith(Gateway.Prefix + "/")

    let private open' = [ "Access-Control-Allow-Origin", "*" ]

    let private notFound operation =
        Done(Web.oauthError 404 [] "not_found", Web.audit operation None None "not_found")

    /// Answers one request.
    let handle (configuration: AuthorityConfiguration) (request: HostRequest) : Effect<HostResponse * AuditRecord> =
        let path, query = Web.split request.Path

        let preflight () =
            let cors =
                match Web.origin request with
                | Some origin when (Registry.clientOfOrigin configuration origin).IsSome -> Web.cors origin
                | _ -> []

            Done({ Status = 204; Headers = Web.baseHeaders @ cors; Body = "" }, Web.audit "preflight" None None "preflight")

        match request.Method.ToUpperInvariant(), path with
        | _, path when path = Gateway.Prefix || path.StartsWith(Gateway.Prefix + "/") -> Gateway.handle configuration request (path.Substring Gateway.Prefix.Length) query
        | "GET", "/.well-known/openid-configuration" ->
            Done(Web.json 200 open' (Oidc.discovery configuration), Web.audit "discovery" None None "ok")
        | "GET", "/oauth2/jwks" ->
            Sessions.keys configuration
            |> map (function
                | Ok keys ->
                    { Status = 200
                      Headers = Web.baseHeaders @ [ "Content-Type", "application/jwk-set+json" ] @ open'
                      Body = Jose.jwks keys.Signing },
                    Web.audit "jwks" None None "ok"
                | Error() -> Web.oauthError 503 [] "temporarily_unavailable", Web.audit "jwks" None None "unavailable")
        | "GET", "/oauth2/authorize" -> Oidc.authorize configuration request query
        | "GET", "/oauth2/callback" -> Oidc.callback configuration request query
        | "POST", "/oauth2/token" -> Oidc.token' configuration request
        | "POST", "/oauth2/revoke" -> Oidc.revoke configuration request
        | "GET", "/oauth2/userinfo" -> Oidc.userinfo configuration request
        | "GET", "/oauth2/logout" -> Logout.logout configuration request query
        | "POST", Logout.ConfirmPath -> Logout.confirm configuration request
        | "OPTIONS", ("/oauth2/token" | "/oauth2/revoke" | "/oauth2/userinfo") -> preflight ()
        | _ -> notFound "unknown"
