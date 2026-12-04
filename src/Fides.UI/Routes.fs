namespace Fides.UI

open Limen.Routing

/// Where each Fides screen lives, as a Limen route table (FID-UX-002). The
/// callback declares no query parameter: `code` and `state` are read once
/// from the raw query by the sign-in decision and removed with a replace,
/// and Limen refuses any table that declares a credential-named parameter.
[<RequireQualifiedAccess>]
type Place =
    | Landing
    | SignIn of returnTo: string option
    | Callback
    | Account
    | Unknown

module Routes =
    /// The guard on routes that need a signed-in person.
    let signedInGuard = "signed-in"

    let private signIn =
        { Route.create "sign-in" "/sign-in" with
            Query = [ QueryParam.optional ReturnTo.parameter ParamType.String ]
            ReturnTarget = false }

    let private callback = { Route.create "callback" "/auth/callback" with ReturnTarget = false }

    /// The reference application's one signed-in destination.
    let private account = { Route.create "account" "/account" with Guard = Some signedInGuard }

    let private routes = [ Route.create "home" "/"; signIn; callback; account ]

    /// The OAuth callback's own parameters. Limen refuses credential-named
    /// parameters (`code`, `token`, `session`...) but not `state`, which is an
    /// ordinary word elsewhere; in Fides it carries the sign-in's binding, so
    /// no route may declare it either (FID-UX-002).
    let oauthParameters = set [ "code"; "state"; "error"; "error_description"; "error_uri" ]

    let rec private declared (route: Route) =
        (route.Query |> List.map _.Name) @ (route.Children |> List.collect declared)

    /// Defines a table the way Limen does, then refuses any route that
    /// declares an OAuth callback parameter.
    let define (routes: Route list) =
        match routes |> List.collect declared |> List.filter (fun n -> oauthParameters.Contains(n.ToLowerInvariant())) with
        | [] ->
            RouteTable.define routes [] { Home = "home"; SignIn = Some "sign-in"; NotFound = None }
            |> Result.mapError (fun errors -> [ $"%A{errors}" ])
        | names -> Error [ for n in names -> $"the route declares the OAuth callback parameter {n}" ]

    let table =
        match define routes with
        | Ok table -> table
        | Error errors -> failwith $"the Fides route table is invalid: {errors}"

    /// The table with a credential-named query parameter added, which must be
    /// refused (the FID-UX-002 negative test).
    let withCredentialParameter (name: string) =
        define [ Route.create "home" "/"; { signIn with Query = [ QueryParam.optional name ParamType.String ] } ]

    /// The route inventory, `echelon.routes/v1` (ui/routes.json).
    let inventory () = Inventory.render LocationMode.Path table

    let private guard (signedIn: bool) =
        fun (name: string) (_: Match) ->
            if name = signedInGuard && not signedIn then
                GuardDecision.Redirect("sign-in", Map.empty, Map.empty)
            else
                GuardDecision.Allow

    /// Where a routed location ("/path?query") leads. A guarded route seen
    /// while signed out leads to sign-in carrying the location as its target.
    let place (signedIn: bool) (location: string) =
        match Router.resolveLocation (RouteTable.routes table) Router.allowAll location with
        | Resolution.Matched matched ->
            match matched.Route with
            | "home" -> Place.Landing
            | "callback" -> Place.Callback
            | "account" when signedIn -> Place.Account
            | "account" -> Place.SignIn(ReturnTo.capture table location)
            | "sign-in" ->
                match matched.Query.TryFind ReturnTo.parameter with
                | Some(Value.Text target) -> Place.SignIn(ReturnTo.capture table target)
                | _ -> Place.SignIn None
            | _ -> Place.Unknown
        | _ -> Place.Unknown

    /// The location to replace to after sign-in: the captured target when it
    /// is still a safe, permitted return target, otherwise home. A target on
    /// another origin is never followed (no open redirect).
    let resume (signedIn: bool) (target: string option) = ReturnTo.resume table (guard signedIn) target

    /// The sign-in location carrying a target.
    let signInLocation (target: string option) =
        ReturnTo.signIn table target |> Result.defaultValue "/sign-in"
