/// The multi-organization fixtures (WI-0037) shared by the unit tests and the
/// WebAssembly flow: an application serving two organizations, a single-tenant
/// application beside it, and simulated GitHub with those organizations.
module Fides.Acceptance.TenantWorld

open Fides
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.JsonWrite

let key (organization: Organization) =
    OrganizationKey.create (ProviderId "github") (string organization.Id) |> Option.get

let repository (name: string) = RepositoryName.parse name |> Result.defaultWith (fun () -> failwith name)

let private tenant (organization: Organization) (repositories: string list) =
    Object [ "organization", Number organization.Id; "repositories", Array(repositories |> List.map String) ]

/// `chrona-test` serves acme and globex; `summa-test` serves no organization.
let configurationDocument =
    render (
        Object
            [ "bindingKey", String fixtureBindingKeyReference
              "providers", Object [ "github", Object [ "clientId", String fixtureClientId; "clientSecret", String ExchangeFixture.secretReference ] ]
              "applications",
              Array
                  [ Object
                        [ "id", String "chrona-test"
                          "provider", String "github"
                          "origins", Array [ String "https://chrona.example" ]
                          "redirectUris", Array [ String "https://chrona.example/auth/callback" ]
                          "tenants", Array [ tenant acme [ "acme/data"; "acme/admin" ]; tenant globex [ "globex/data" ] ] ]
                    Object
                        [ "id", String "summa-test"
                          "provider", String "github"
                          "origins", Array [ String "https://summa.example" ]
                          "redirectUris", Array [ String "https://summa.example/auth/callback" ] ] ] ]
    )

let parseConfiguration (document: string) = Configuration.parse ExchangeFixture.catalog document

let configuration =
    match parseConfiguration configurationDocument with
    | Ok configuration -> configuration
    | Error problems -> failwith (String.concat "; " problems)

/// GitHub with the three organizations and nobody in them yet.
let github = initial epoch |> addOrganization acme |> addOrganization globex |> addOrganization initech
