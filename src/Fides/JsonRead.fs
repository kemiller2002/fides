namespace Fides

open System
open System.Text.Json

/// Total readers for untrusted JSON: every failure is `None`, never an exception.
module JsonRead =
    /// The text of a string element. A string can be well-formed JSON and still
    /// hold half of a surrogate pair written as an escape (`"\ud800"`), which
    /// no UTF-16 text can represent: `GetString` throws for it, so it is
    /// `None`, like any other value that is not usable text.
    let private textOf (element: JsonElement) =
        try
            element.GetString() |> Option.ofObj
        with :? InvalidOperationException ->
            None

    /// Parses a JSON object and applies `read` to its root, or `None`.
    let object (read: JsonElement -> 'a option) (text: string) =
        try
            use document = JsonDocument.Parse text

            if document.RootElement.ValueKind = JsonValueKind.Object then
                read document.RootElement
            else
                None
        with :? JsonException ->
            None

    /// Parses a JSON array and applies `read` to its elements, or `None`.
    let items (read: JsonElement list -> 'a option) (text: string) =
        try
            use document = JsonDocument.Parse text

            if document.RootElement.ValueKind = JsonValueKind.Array then
                read (document.RootElement.EnumerateArray() |> List.ofSeq)
            else
                None
        with :? JsonException ->
            None

    // Total: an element that is not an object has no properties.
    let private property (name: string) (element: JsonElement) =
        if element.ValueKind <> JsonValueKind.Object then
            None
        else
            match element.TryGetProperty name with
            | true, value -> Some value
            | _ -> None

    /// A string property.
    let string (name: string) (element: JsonElement) =
        property name element
        |> Option.filter (fun v -> v.ValueKind = JsonValueKind.String)
        |> Option.bind textOf

    /// An integer property.
    let int64 (name: string) (element: JsonElement) =
        property name element
        |> Option.filter (fun v -> v.ValueKind = JsonValueKind.Number)
        |> Option.bind (fun v ->
            match v.TryGetInt64() with
            | true, n -> Some n
            | _ -> None)

    /// Whether the property is present (with any value, including null).
    let has (name: string) (element: JsonElement) = (property name element).IsSome

    /// A boolean property.
    let bool (name: string) (element: JsonElement) =
        property name element
        |> Option.bind (fun v ->
            match v.ValueKind with
            | JsonValueKind.True -> Some true
            | JsonValueKind.False -> Some false
            | _ -> None)

    /// A nested object property.
    let child (name: string) (element: JsonElement) =
        property name element |> Option.filter (fun v -> v.ValueKind = JsonValueKind.Object)

    /// The elements of an array property.
    let array (name: string) (element: JsonElement) =
        property name element
        |> Option.filter (fun v -> v.ValueKind = JsonValueKind.Array)
        |> Option.map (fun v -> v.EnumerateArray() |> List.ofSeq)

    /// An array of strings; `None` if any element is not a string.
    let strings (name: string) (element: JsonElement) =
        array name element
        |> Option.bind (fun items ->
            let values = items |> List.choose (fun i -> if i.ValueKind = JsonValueKind.String then textOf i else None)
            if values.Length = items.Length then Some values else None)

    /// The members of an object property, by name.
    let members (name: string) (element: JsonElement) =
        child name element
        |> Option.bind (fun v ->
            try
                v.EnumerateObject() |> Seq.map (fun p -> p.Name, p.Value) |> List.ofSeq |> Some
            with :? InvalidOperationException ->
                // A member name that is not text, for the same reason as a value.
                None)
