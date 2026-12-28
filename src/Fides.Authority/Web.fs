namespace Fides.Authority

open System
open Fides
open Fides.Service

/// The HTTP shapes the authority's endpoints share.
module Web =
    /// The name of the central session cookie. The `__Host-` prefix makes a
    /// browser accept it only over https, for this host alone, with `Path=/`.
    [<Literal>]
    let SessionCookie = "__Host-fides-session"

    /// The cookie that ties an upstream sign-in to the browser that began it.
    [<Literal>]
    let FlowCookie = "__Host-fides-flow"

    let private decode (text: string) =
        try
            Some(Uri.UnescapeDataString(text.Replace('+', ' ')))
        with _ ->
            None

    /// `a=b&c=d` as pairs. A name given twice is refused (`None`): which
    /// value counts must never be a matter of interpretation.
    let pairs (text: string) : Map<string, string> option =
        let parts =
            text.Split('&', StringSplitOptions.RemoveEmptyEntries)
            |> Array.toList
            |> List.map (fun part ->
                match part.Split('=', 2) with
                | [| name; value |] -> Option.map2 (fun n v -> n, v) (decode name) (decode value)
                | [| name |] -> decode name |> Option.map (fun n -> n, "")
                | _ -> None)

        if parts |> List.exists Option.isNone then
            None
        else
            let found = parts |> List.choose id
            if (found |> List.distinctBy fst).Length <> found.Length then None else Some(Map.ofList found)

    /// The path and the query of a request's address.
    let split (path: string) =
        match path.Split('?', 2) with
        | [| path; query |] -> path, query
        | _ -> path, ""

    let private encode (text: string) = Uri.EscapeDataString text

    /// An address with parameters added to its query.
    let withQuery (address: string) (parameters: (string * string) list) =
        let query = parameters |> List.map (fun (name, value) -> encode name + "=" + encode value) |> String.concat "&"
        address + (if address.Contains '?' then "&" else "?") + query

    /// A cookie's value from the request, if it is sent exactly once.
    let cookie (name: string) (request: HostRequest) =
        let values =
            request.Headers
            |> List.filter (fun (header, _) -> String.Equals(header, "Cookie", StringComparison.OrdinalIgnoreCase))
            |> List.collect (fun (_, value) -> value.Split(';', StringSplitOptions.RemoveEmptyEntries) |> Array.toList)
            |> List.choose (fun part ->
                match part.Trim().Split('=', 2) with
                | [| found; value |] when found = name -> Some value
                | _ -> None)

        match values with
        | [ value ] when value <> "" -> Some value
        | _ -> None

    /// `Set-Cookie` for a host-only cookie no script can read. `SameSite=Lax`
    /// sends it on a top-level navigation from another site, which is how an
    /// application on a different domain reaches the session without a
    /// third-party cookie (FID-CEN-005), and withholds it from cross-site
    /// subrequests and form posts.
    let setCookie (name: string) (value: string) (maxAge: TimeSpan) =
        "Set-Cookie", $"{name}={value}; Path=/; Max-Age={int64 maxAge.TotalSeconds}; Secure; HttpOnly; SameSite=Lax"

    let clearCookie (name: string) = "Set-Cookie", $"{name}=; Path=/; Max-Age=0; Secure; HttpOnly; SameSite=Lax"

    /// Headers on every answer: nothing is cached, framed or sniffed.
    /// Do not add `form-action 'self'` to the policy: Chromium applies it to
    /// the redirect after a form post too, so it would block the return to the
    /// application from the sign-out question, after the session has ended.
    let baseHeaders =
        [ "Cache-Control", "no-store"
          "Pragma", "no-cache"
          "Referrer-Policy", "no-referrer"
          "X-Content-Type-Options", "nosniff"
          "X-Frame-Options", "DENY"
          "Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'"
          "Strict-Transport-Security", "max-age=31536000; includeSubDomains" ]

    let json (status: int) (headers: (string * string) list) (body: JsonWrite.Value) : HostResponse =
        { Status = status
          Headers = baseHeaders @ [ "Content-Type", "application/json" ] @ headers
          Body = JsonWrite.render body }

    /// An OAuth error answer (RFC 6749 section 5.2).
    let oauthError (status: int) (headers: (string * string) list) (code: string) =
        json status headers (JsonWrite.Object [ "error", JsonWrite.String code ])

    /// Text as it may stand in a page, in an element or a quoted attribute.
    let text (value: string) = Net.WebUtility.HtmlEncode value |> string

    let private document (status: int) (headers: (string * string) list) (title: string) (body: string) : HostResponse =
        { Status = status
          Headers = baseHeaders @ [ "Content-Type", "text/html; charset=utf-8" ] @ headers
          Body = $"<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>{title}</title></head><body><main><h1>{title}</h1>{body}</main></body></html>" }

    /// A page for a person, when there is no safe address to send them to.
    /// It never repeats anything from the request.
    let page (status: int) (headers: (string * string) list) (title: string) (message: string) : HostResponse =
        document status headers title $"<p>{message}</p>"

    /// A page that asks a person one question. `action` is where the answer
    /// is posted, `ticket` the one-time value that names this question, and
    /// each choice is an answer's value and its label.
    let question (status: int) (title: string) (message: string) (action: string) (ticket: string) (choices: (string * string) list) : HostResponse =
        let buttons =
            choices
            |> List.map (fun (value, label) -> $"<button type=\"submit\" name=\"answer\" value=\"{text value}\">{label}</button>")
            |> String.concat " "

        document status [] title $"<p>{message}</p><form method=\"post\" action=\"{action}\"><input type=\"hidden\" name=\"ticket\" value=\"{text ticket}\"><p>{buttons}</p></form>"

    let redirect (headers: (string * string) list) (location: string) : HostResponse =
        { Status = 302
          Headers = baseHeaders @ [ "Location", location ] @ headers
          Body = "" }

    /// The request's `Origin`, if it sent one.
    let origin (request: HostRequest) = Service.header "Origin" request

    /// Whether a browser says that another site sent this request. The
    /// authority's pages have the referrer policy `no-referrer`, so a browser
    /// sends their own forms with the origin `null`; `Sec-Fetch-Site`, which
    /// no page can set, then tells the two apart.
    let crossSite (issuer: string) (request: HostRequest) =
        (origin request |> Option.exists (fun origin -> origin <> issuer && origin <> "null"))
        || (Service.header "Sec-Fetch-Site" request |> Option.exists (fun site -> site <> "same-origin" && site <> "none"))

    /// CORS headers for a registered application's origin. Credentials are
    /// never allowed: no endpoint a script calls reads a cookie.
    let cors (origin: string) =
        [ "Access-Control-Allow-Origin", origin
          "Vary", "Origin"
          "Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE, OPTIONS"
          "Access-Control-Allow-Headers", "Authorization, Content-Type, Accept, If-None-Match, X-GitHub-Api-Version"
          "Access-Control-Max-Age", "600" ]

    /// The bearer token of a request.
    let bearer (request: HostRequest) =
        Service.header "Authorization" request
        |> Option.bind (fun value -> if value.StartsWith("Bearer ", StringComparison.Ordinal) then Some(value.Substring 7) else None)

    let audit (operation: string) (client: string option) (principal: string option) (outcome: string) : AuditRecord =
        { Operation = operation
          Application = client
          Outcome = outcome
          Principal = principal }
