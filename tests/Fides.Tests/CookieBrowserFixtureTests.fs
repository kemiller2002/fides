/// Writes the exact `Set-Cookie` values the exchange produces, for the
/// real-browser check (tests/browser/cookie-check.mjs, WI-0064, FID-SES-008):
/// the browser is shown Fides's own bytes, not a copy of them. The file goes to
/// `dist/cookie-fixture.json`, which is not committed.
module Fides.Tests.CookieBrowserFixtureTests

open System.IO
open Xunit
open Fides
open Fides.Protocol
open Fides.Acceptance
open Fides.Acceptance.GitHubSimulator
open Fides.Acceptance.Scenarios
open Fides.Tests.CookieJar

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the cookie fixture for the browser check is the exchange's own sign-in and sign-out answer`` () =
    let world, context = signedInAtGitHub chrona octocat (initial epoch)

    let body =
        encodeTokenRequestV2 CookieRetention.Session { Application = "chrona-test"; Code = context.Code; CodeVerifier = verifier; RedirectUri = chrona.RedirectUris.Head }

    let request path (headers: (string * string) list) body : Service.HostRequest =
        { Method = "POST"; Path = path; Headers = [ "Content-Type", "application/json"; "Origin", "https://chrona.example" ] @ headers; Body = body }

    let after, (signedIn, _) = SimulatedHost.run true world (Service.handle ExchangeFixture.cookieConfiguration (request V2.TokenPath [] body))
    let setCookie = setCookies signedIn.Headers |> List.exactlyOne
    let jar = Jar()
    jar.Receive signedIn.Headers
    let access = (field "accessToken" signedIn.Body).Value
    let revoke = encodeRevokeRequest { Application = "chrona-test"; AccessToken = access; RefreshToken = None }
    let _, (revoked, _) = SimulatedHost.run true after (Service.handle ExchangeFixture.cookieConfiguration (request V2.RevokePath (jar.HeaderFor V2.RevokePath) revoke))
    let deleteCookie = setCookies revoked.Headers |> List.exactlyOne

    let fixture =
        JsonWrite.render (
            JsonWrite.Object
                [ "name", JsonWrite.String(CookieSeal.cookieName (ApplicationId "chrona-test"))
                  "setCookie", JsonWrite.String setCookie
                  "deleteCookie", JsonWrite.String deleteCookie ]
        )

    let directory = Path.Combine(RepositoryFiles.root (), "dist")
    Directory.CreateDirectory directory |> ignore
    File.WriteAllText(Path.Combine(directory, "cookie-fixture.json"), fixture)
    Assert.Contains("HttpOnly", setCookie)
    Assert.Contains("Max-Age=0", deleteCookie)
