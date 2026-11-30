/// A browser's cookie jar, reduced to the rules the sealed refresh cookie
/// depends on (WI-0064): what a `Set-Cookie` stores, what `document.cookie`
/// can see, what the browser sends back to which path, and how `Max-Age=0`
/// deletes. The rules are the browser's (RFC 6265bis); a real browser is the
/// separate browser level.
module Fides.Tests.CookieJar

open System

type Cookie =
    { Name: string
      Value: string
      Path: string
      HttpOnly: bool
      Secure: bool
      SameSite: string option
      Domain: string option
      /// Seconds from receipt; `None` is a session cookie.
      MaxAge: int64 option }

/// Reads one `Set-Cookie` value.
let parse (header: string) : Cookie option =
    match header.Split(';') |> Array.map _.Trim() |> List.ofArray with
    | first :: attributes when first.Contains '=' ->
        let at = first.IndexOf '='

        let attribute (name: string) =
            attributes
            |> List.tryPick (fun a ->
                let key, value = (match a.IndexOf '=' with | -1 -> a, "" | i -> a.Substring(0, i), a.Substring(i + 1))
                if String.Equals(key, name, StringComparison.OrdinalIgnoreCase) then Some value else None)

        Some
            { Name = first.Substring(0, at)
              Value = first.Substring(at + 1)
              Path = attribute "Path" |> Option.defaultValue "/"
              HttpOnly = (attribute "HttpOnly").IsSome
              Secure = (attribute "Secure").IsSome
              SameSite = attribute "SameSite"
              Domain = attribute "Domain"
              MaxAge = attribute "Max-Age" |> Option.bind (fun v -> match Int64.TryParse v with | true, n -> Some n | _ -> None) }
    | _ -> None

/// The `Set-Cookie` headers of a response.
let setCookies (headers: (string * string) list) =
    headers |> List.filter (fun (name, _) -> String.Equals(name, "Set-Cookie", StringComparison.OrdinalIgnoreCase)) |> List.map snd

type Jar() =
    let mutable cookies: Cookie list = []

    member _.Cookies = cookies

    /// Applies a response's `Set-Cookie` headers: a cookie with `Max-Age=0`
    /// deletes the stored one of the same name and path, another replaces it.
    member _.Receive(headers: (string * string) list) =
        for header in setCookies headers do
            match parse header with
            | Some cookie ->
                let others = cookies |> List.filter (fun c -> not (c.Name = cookie.Name && c.Path = cookie.Path))
                cookies <- if cookie.MaxAge = Some 0L then others else others @ [ cookie ]
            | None -> ()

    /// The `Cookie` header for a same-site request to `path` over https, or none.
    member _.HeaderFor(path: string) =
        let matching = cookies |> List.filter (fun c -> path = c.Path || path.StartsWith(c.Path.TrimEnd('/') + "/"))

        match matching with
        | [] -> []
        | some -> [ "Cookie", some |> List.map (fun c -> $"{c.Name}={c.Value}") |> String.concat "; " ]

    /// What page script reads from `document.cookie`: HttpOnly cookies are absent.
    member _.ScriptVisible = cookies |> List.filter (fun c -> not c.HttpOnly)

    member _.Clear() = cookies <- []
