/// Helpers that drive the multi-organization exchange over HTTP (WI-0037),
/// on the shared world in `Fides.Acceptance.TenantWorld`.
module Fides.Tests.TenantFixture

open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Acceptance.TenantWorld
open Fides.JsonWrite

let post (origin: string) path body : Service.HostRequest =
    { Method = "POST"; Path = path; Headers = [ "Content-Type", "application/json"; "Origin", origin ]; Body = body }

let answer (world: World) request = SimulatedHost.run true world (Service.handle configuration request)

let private text (pairs: (string * string) list) = render (Object(pairs |> List.map (fun (k, v) -> k, String v)))

/// Signs `user` in to `chrona-test`; returns the world after and the response.
let signIn (user: User) (world: World) =
    let world, context = signedInAtGitHub chrona user world
    let world, (response, _) = answer world (post "https://chrona.example" TokenPath (tokenBody chrona context.Code verifier chrona.RedirectUris.Head))
    world, response

let refreshWith (tenant: PresentedTenant option) (body: string) =
    let token = field "refreshToken" body |> Option.get

    encodeRefreshRequest { Application = "chrona-test"; RefreshToken = token; Tenant = tenant }
    |> post "https://chrona.example" RefreshPath

let switchTo (organization: string) (body: string) =
    encodeSwitchRequest
        { Application = "chrona-test"
          AccessToken = field "accessToken" body |> Option.get
          RefreshToken = field "refreshToken" body
          Organization = organization }
    |> post "https://chrona.example" SwitchPath

/// The tenancy a response carries, which must be well formed.
let tenancyOf (body: string) =
    match decodeTenancy body with
    | Tenancy view -> view
    | other -> failwith $"expected a tenancy, got {other}"

let presented (view: TenantView) = Fides.Tenancy.presented view

let organizationsOf (view: TenantView) = view.Memberships |> List.map _.Login |> List.sort

let activeLogin (view: TenantView) =
    view.Active
    |> Option.bind (fun a -> view.Memberships |> List.tryFind (fun m -> m.Organization = a.Tenant.Organization))
    |> Option.map _.Login

let refusalOf (response: Service.HostResponse) = decodeRefusal response.Body

/// Requests the exchange made to GitHub's repository endpoints.
let repositoryRequests (world: World) = world.Requests |> List.filter (fun r -> r.Url.Contains "/repos/")

let membershipRequests (world: World) = world.Requests |> List.filter (fun r -> r.Url.Contains "/user/memberships/orgs")
