/// The exchange as the acceptance scenarios see it: configured from the
/// scenarios' registrations through the real configuration parser, and run
/// against the GitHub simulator.
module Fides.Acceptance.ExchangeFixture

open Fides
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.JsonWrite

let catalog = ProviderCatalog.ofList [ GitHub.provider GitHub.githubDotCom ]

/// A secret-store reference. It is a name, not a secret.
let secretReference = "arn:aws:secretsmanager:us-east-1:000000000000:secret:fides-test-github"

/// The configuration document, with `extra` members (for example the cookie
/// configuration, WI-0064) and the registered applications of `registrations`.
let documentWith (extra: (string * Value) list) (registrations: Registration list) =
    let application (r: Registration) =
        let tenants =
            [ for organization, repositories in r.Tenants ->
                  Object [ "organization", Number organization.Id; "repositories", Array(repositories |> List.map String) ] ]

        objectOf
            [ "id", Some(String r.Application)
              "provider", Some(String "github")
              "origins", Some(Array(r.Origins |> List.map String))
              "redirectUris", Some(Array(r.RedirectUris |> List.map String))
              "requiredRepository", r.RequiredRepository |> Option.map String
              "tenants", (if tenants.IsEmpty then None else Some(Array tenants)) ]

    render (
        Object(
            extra
            @ [ "bindingKey", String fixtureBindingKeyReference
                "providers", Object [ "github", Object [ "clientId", String fixtureClientId; "clientSecret", String secretReference ] ]
                "applications", Array(registrations |> List.map application) ]
        )
    )

let configurationDocument = documentWith [] registrations

/// The exchange serving the sealed refresh cookie on `/v2` (WI-0064): a
/// sealing key and an exchange origin on `chrona.example`'s site.
let cookieExchangeOrigin = "https://auth.chrona.example"

let cookieConfigurationDocument =
    documentWith [ "sealingKey", String fixtureSealingKeyReference; "exchangeOrigin", String cookieExchangeOrigin ] registrations

let configuration =
    match Configuration.parse catalog configurationDocument with
    | Ok configuration -> configuration
    | Error problems -> failwith (String.concat "; " problems)

let cookieConfiguration =
    match Configuration.parse catalog cookieConfigurationDocument with
    | Ok configuration -> configuration
    | Error problems -> failwith (String.concat "; " problems)

/// The host request a scenario call becomes.
let hostRequest (call: Call) : Service.HostRequest =
    { Method = call.Method
      Path = call.Path
      Headers = [ "Content-Type", "application/json" ] @ (call.Origin |> Option.map (fun o -> [ "Origin", o ]) |> Option.defaultValue [])
      Body = call.Body }
