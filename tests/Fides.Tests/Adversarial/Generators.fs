/// Seeded, pure generators for the adversarial suite (FID-TEST-008). The
/// repository carries no property-testing library and adds none
/// (docs/requirements dependency policy): a generator here is a function from
/// a state to a value and the next state, built on SplitMix64, so every run
/// of a seed draws the same inputs and a failure is reproduced by its seed.
module Fides.Tests.Adversarial.Generators

open System
open System.Text

/// The generator's state. SplitMix64 needs nothing but a 64-bit counter.
type Seed = Seed of uint64

/// A generator: draws a value and returns the state after it.
type Gen<'a> = Seed -> 'a * Seed

let private mix (z0: uint64) =
    let z1 = (z0 ^^^ (z0 >>> 30)) * 0xBF58476D1CE4E5B9UL
    let z2 = (z1 ^^^ (z1 >>> 27)) * 0x94D049BB133111EBUL
    z2 ^^^ (z2 >>> 31)

let private next (Seed s) =
    let s' = s + 0x9E3779B97F4A7C15UL
    mix s', Seed s'

let ret (value: 'a) : Gen<'a> = fun seed -> value, seed

let map (f: 'a -> 'b) (g: Gen<'a>) : Gen<'b> =
    fun seed ->
        let a, seed' = g seed
        f a, seed'

let bind (f: 'a -> Gen<'b>) (g: Gen<'a>) : Gen<'b> =
    fun seed ->
        let a, seed' = g seed
        f a seed'

type GenBuilder() =
    member _.Return(value) = ret value
    member _.ReturnFrom(g: Gen<_>) = g
    member _.Bind(g, f) = bind f g

let gen = GenBuilder()

/// A uniform integer in `[low, high]`.
let between (low: int) (high: int) : Gen<int> =
    fun seed ->
        let raw, seed' = next seed
        low + int (raw % uint64 (high - low + 1)), seed'

/// One of the given generators, chosen uniformly.
let oneOf (choices: Gen<'a> list) : Gen<'a> =
    between 0 (choices.Length - 1) |> bind (fun i -> choices[i])

/// One of the given values, chosen uniformly.
let elements (values: 'a list) : Gen<'a> = oneOf (values |> List.map ret)

/// `n` independent draws.
let listOfLength (n: int) (g: Gen<'a>) : Gen<'a list> =
    fun seed ->
        let folder (acc, s) _ =
            let a, s' = g s
            a :: acc, s'

        let items, seed' = List.fold folder ([], seed) [ 1..n ]
        List.rev items, seed'

/// A list of between `low` and `high` draws.
let listOf (low: int) (high: int) (g: Gen<'a>) : Gen<'a list> =
    between low high |> bind (fun n -> listOfLength n g)

/// The first `count` values drawn from `seed`. The suite runs a fixed set of
/// seeds so a build is reproducible (FID-TEST-008).
let samples (count: int) (seed: uint64) (g: Gen<'a>) : 'a list =
    let folder (acc, s) _ =
        let a, s' = g s
        a :: acc, s'

    List.fold folder ([], Seed seed) [ 1..count ] |> fst |> List.rev

/// The fixed seed set every generator-driven test runs under.
let seeds = [ 1UL; 7UL; 42UL; 1337UL; 20261130UL ]

/// Every sample of every fixed seed, as `(seed, value)` so an assertion can
/// name the seed that produced it.
let corpus (perSeed: int) (g: Gen<'a>) : (uint64 * 'a) list =
    seeds |> List.collect (fun seed -> samples perSeed seed g |> List.map (fun value -> seed, value))

// ---------------------------------------------------------------------------
// Text.

let private printable = [ for c in '!' .. '~' -> c ]

/// Characters that break parsers, loggers, headers and forms.
let private hostile =
    [ "\u0000"; "\r\n"; "\n"; "\t"; " "; "\\"; "\""; "'"; "<"; ">"; "&"; "="; "%"; "%00"; "%0d%0a"; "../"; "..\\"; "${x}"; "{{x}}"; " "; "‮"
      "é"; "е"; "😀"; "​"; "﻿"; "; DROP TABLE users; --"; "<script>alert(1)</script>"; "\u0001\u0002\u007f" ]

let private character : Gen<string> =
    oneOf [ elements printable |> map string; elements hostile ]

/// Text of up to `maxLength` units drawn from printable and hostile pieces.
let text (maxLength: int) : Gen<string> =
    between 0 maxLength |> bind (fun n -> listOfLength n character) |> map (String.concat "")

/// Non-empty text.
let nonEmptyText (maxLength: int) : Gen<string> =
    gen {
        let! head = elements printable |> map string
        let! tail = text (maxLength - 1)
        return head + tail
    }

/// Text of the length class an attacker uses: empty, tiny, ordinary, or far
/// beyond what any field needs.
let anyText : Gen<string> =
    oneOf [ ret ""; text 4; text 64; text 600; between 8000 12000 |> map (fun n -> String('x', n)) ]

/// A well-formed PKCE verifier: 43 to 128 characters of the unreserved set.
let validVerifier : Gen<string> =
    let alphabet = [ for c in 'A' .. 'Z' -> c ] @ [ for c in 'a' .. 'z' -> c ] @ [ for c in '0' .. '9' -> c ] @ [ '-'; '.'; '_'; '~' ]

    between 43 128
    |> bind (fun n -> listOfLength n (elements alphabet))
    |> map (fun chars -> String(Array.ofList chars))

/// A string that is not a valid PKCE verifier: the wrong length, or one
/// character outside the unreserved set.
let invalidVerifier : Gen<string> =
    let offending = [ "\n"; " "; "="; "+"; "/"; "&"; "%"; "\u00e9"; "\u0000"; "\ud83d\ude00"; "\u200b" ]

    oneOf
        [ between 1 42 |> map (fun n -> String('a', n))
          between 129 400 |> map (fun n -> String('a', n))
          gen {
              let! valid = validVerifier
              let! bad = elements offending
              let! at = between 0 (valid.Length - 1)
              return valid.Substring(0, at) + bad + valid.Substring(at + 1)
          } ]

// ---------------------------------------------------------------------------
// JSON bodies.

/// A JSON value written by hand, so a generator can write what no serializer
/// would: duplicate keys, wrong types, truncation.
type Json =
    | JNull
    | JBool of bool
    | JNumber of string
    | JString of string
    /// Text written as is: how a body carries what no .NET string can, such
    /// as an escape for half of a surrogate pair.
    | JRaw of string
    | JArray of Json list
    | JObject of (string * Json) list

let private escape (value: string) =
    let builder = StringBuilder("\"")

    for c in value do
        match c with
        | '"' -> builder.Append "\\\"" |> ignore
        | '\\' -> builder.Append "\\\\" |> ignore
        | c when c < ' ' -> builder.Append($"\\u{int c:x4}") |> ignore
        | c -> builder.Append c |> ignore

    builder.Append('"').ToString()

let rec render (value: Json) : string =
    match value with
    | JNull -> "null"
    | JBool b -> if b then "true" else "false"
    | JNumber n -> n
    | JString s -> escape s
    | JRaw raw -> raw
    | JArray items -> "[" + String.Join(",", items |> List.map render) + "]"
    | JObject members -> "{" + String.Join(",", members |> List.map (fun (k, v) -> escape k + ":" + render v)) + "}"

/// A JSON value of the wrong type for a text field.
let wrongType : Gen<Json> =
    oneOf
        [ ret JNull
          elements [ true; false ] |> map JBool
          elements [ "0"; "-1"; "1.5"; "1e999"; "9223372036854775808"; "-0" ] |> map JNumber
          ret (JArray [])
          ret (JArray [ JString "a" ])
          ret (JObject [])
          ret (JObject [ "a", JString "b" ]) ]

/// Why a body is malformed: what was done to a valid one.
type Mutation =
    | Dropped of field: string
    | Emptied of field: string
    | WrongTyped of field: string
    | Wrapped
    | NotAnObject of string
    | Truncated of keep: int
    | Nested of depth: int
    | Junk of string
    /// A string holding an escape for half of a surrogate pair.
    | HalfSurrogate of field: string

/// A body no exchange endpoint can read as a request, built from the fields
/// of a valid one by one mutation. `required` are the fields the endpoint
/// needs; each of them is dropped, emptied or retyped in turn by the draw.
let malformedBody (required: string list) (valid: (string * string) list) : Gen<Mutation * string> =
    let fields = valid |> List.map (fun (k, v) -> k, JString v)
    let render' members = render (JObject members)

    let without field = fields |> List.filter (fun (k, _) -> k <> field)

    gen {
        let! field = elements required
        let! kind = between 0 8

        match kind with
        | 0 -> return Dropped field, render' (without field)
        | 1 -> return Emptied field, render' (without field @ [ field, JString "" ])
        | 2 ->
            let! bad = wrongType
            return WrongTyped field, render' (fields |> List.map (fun (k, v) -> if k = field then k, bad else k, v))
        | 3 -> return Wrapped, render (JArray [ JObject fields ])
        | 4 ->
            let! junk = elements [ ""; "null"; "true"; "42"; "\"text\""; "[]"; "{"; "}"; "{]"; "{\"a\":"; "not json"; "\u0000"; "﻿{}"; "{'application':'x'}"; "{\"a\":1,}" ]
            return NotAnObject junk, junk
        | 5 ->
            let whole = render' fields
            let! keep = between 0 (max 0 (whole.Length - 1))
            return Truncated keep, whole.Substring(0, keep)
        | 6 ->
            let! depth = elements [ 70; 200; 5000 ]
            return Nested depth, String('[', depth) + String(']', depth)
        | 7 ->
            let! junk = text 40
            return Junk junk, render' fields + junk + "}"
        | _ ->
            let! half = elements [ "\"\\ud800\""; "\"\\udc00\""; "\"a\\ud83dz\""; "\"\\udfff\\ud800\"" ]
            return HalfSurrogate field, render' (fields |> List.map (fun (k, v) -> if k = field then k, JRaw half else k, v))
    }
