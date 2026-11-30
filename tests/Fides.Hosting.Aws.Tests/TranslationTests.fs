module Fides.Hosting.Aws.Tests.TranslationTests

open System
open System.Text
open Xunit
open Fides
open Fides.Hosting.Aws

[<Fact>]
[<Trait("Verifies", "FID-HOST-001")>]
[<Trait("Verifies", "FID-HOST-002")>]
let ``an API Gateway event becomes the host-neutral request`` () =
    let request =
        Events.event "POST" "/v1/token" [ "content-type", "application/json"; "origin", "https://chrona.example" ] (Some """{"a":1}""")
        |> Translation.toHostRequest

    Assert.Equal("POST", request.Method)
    Assert.Equal("/v1/token", request.Path)
    Assert.Equal("""{"a":1}""", request.Body)
    Assert.Equal(Some "https://chrona.example", Service.header "Origin" request)
    Assert.Equal(Some "application/json", Service.header "Content-Type" request)

[<Fact>]
let ``a named stage's path prefix is removed`` () =
    let request =
        Events.read (Events.json "POST" "/live/v1/token" "live" [] None false) |> Translation.toHostRequest

    Assert.Equal("/v1/token", request.Path)

[<Theory>]
[<InlineData("/v1/token", "$default", "/v1/token")>]
[<InlineData("/live/v1/token", "live", "/v1/token")>]
[<InlineData("/live", "live", "/live")>]
[<InlineData("/lively/v1/token", "live", "/lively/v1/token")>]
let ``only an exact stage segment is removed`` (raw: string, stage: string, expected: string) =
    Assert.Equal(expected, Translation.path raw stage)

[<Fact>]
let ``a base64 body is decoded`` () =
    let body = Convert.ToBase64String(Encoding.UTF8.GetBytes """{"application":"x"}""")
    let request = Events.read (Events.json "POST" "/v1/token" "$default" [] (Some body) true) |> Translation.toHostRequest
    Assert.Equal("""{"application":"x"}""", request.Body)

[<Fact>]
let ``an undecodable base64 body cannot be mistaken for a request`` () =
    let request = Events.read (Events.json "POST" "/v1/token" "$default" [] (Some "%%%") true) |> Translation.toHostRequest
    Assert.Equal(None, Protocol.decodeTokenRequest request.Body)

[<Fact>]
let ``an event without body or headers is an empty request`` () =
    let request = Events.read (Events.json "OPTIONS" "/v1/token" "$default" [] None false) |> Translation.toHostRequest
    Assert.Equal("", request.Body)
    Assert.Equal("OPTIONS", request.Method)

[<Fact>]
let ``the response keeps status, headers and body`` () =
    let response =
        Translation.toLambdaResponse
            { Status = 403
              Headers = [ "Cache-Control", "no-store"; "Content-Type", "application/json" ]
              Body = """{"error":"origin_not_allowed"}""" }

    Assert.Equal(403, response.StatusCode)
    Assert.Equal("no-store", response.Headers["cache-control"])
    Assert.False response.IsBase64Encoded
    Assert.Contains("\"statusCode\":403", Events.write response)

// ---------------------------------------------------------------------------
// Cookies (WI-0064, FID-SES-008): payload format 2.0 lists them apart.

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``the cookies API Gateway lists apart become one Cookie header, exactly as the browser sent them`` () =
    let request =
        Events.json "POST" "/v2/refresh" "$default" [ "origin", "https://chrona.example" ] None false
        |> fun json -> json.TrimEnd('}') + ",\"cookies\":[\"a=1\",\"__Secure-fides-chrona-test=fsc1.k.n.c\"]}"
        |> Events.read
        |> Translation.toHostRequest

    Assert.Equal(Some "a=1; __Secure-fides-chrona-test=fsc1.k.n.c", Service.header "Cookie" request)
    Assert.Equal(Some "https://chrona.example", Service.header "Origin" request)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``an event without cookies has no Cookie header`` () =
    let request = Events.event "POST" "/v2/refresh" [] None |> Translation.toHostRequest
    Assert.Equal(None, Service.header "Cookie" request)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a Set-Cookie header becomes an entry of the response's cookies list, byte for byte, and not a header`` () =
    let setCookie = "__Secure-fides-chrona-test=fsc1.k.n.c; Path=/v2; Secure; HttpOnly; SameSite=Strict; Max-Age=15811200"
    let deleting = "__Secure-fides-chrona-admin=; Path=/v2; Secure; HttpOnly; SameSite=Strict; Max-Age=0"

    let response =
        Translation.toLambdaResponse
            { Status = 200
              Headers = [ "Cache-Control", "no-store"; "Set-Cookie", setCookie; "set-cookie", deleting ]
              Body = "{}" }

    Assert.Equal<string list>([ setCookie; deleting ], List.ofArray response.Cookies)
    Assert.False(response.Headers.ContainsKey "Set-Cookie")
    Assert.Equal("no-store", response.Headers["Cache-Control"])
    // And on the wire API Gateway reads: a `cookies` array, no Set-Cookie header.
    let wire = Events.write response
    Assert.Contains("\"cookies\":[", wire)
    Assert.Contains(setCookie, wire)

[<Fact>]
[<Trait("Verifies", "FID-SES-008")>]
let ``a response without cookies has none`` () =
    let response = Translation.toLambdaResponse { Status = 204; Headers = []; Body = "" }
    Assert.True(isNull response.Cookies || response.Cookies.Length = 0)
