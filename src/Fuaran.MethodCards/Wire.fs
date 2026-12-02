// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

open Fuaran.Core

/// The wire mechanics every artefact shares: reading a value strictly, writing it canonically, and
/// addressing it by content. The value model, the reader, the canonical writer and the content
/// address are the public wire and content-address packages'; this module only names the one
/// rendering every artefact of the family is written and hashed under (METHOD_CARD.md §2).
module Wire =

    /// The encoding profile every artefact is written and hashed under: members in the order the
    /// text declares them, every control character escaped, no whitespace.
    let profile = EncodingProfile.V2

    /// The canonical text of a value, with no trailing newline.
    let write (v: JVal) : Result<string, string> =
        Canonical.tryWrite (Rendering.ofProfile profile) v

    /// The canonical text of a value as a file holds it: the text and one newline.
    let writeFile (v: JVal) : Result<string, string> =
        write v |> Result.map (fun t -> t + "\n")

    /// Read JSON text as a value, strictly.
    let read (text: string) : Result<JVal, string> =
        Canonical.read text |> Result.mapError DecodeError.describe

    /// The content address of a value: `sha256:<64 hex>` over its canonical text.
    let address (v: JVal) : Result<string, string> =
        ContentAddress.ofValue profile v |> Result.map Digest.print

    /// Whether `text` is a content address in the family's spelling.
    let isAddress (text: string) =
        not (isNull text)
        && text.Length = 71
        && text.StartsWith "sha256:"
        && text.Substring 7
           |> Seq.forall (fun c -> (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))

    // ─── building ──────────────────────────────────────────────────────────────────────────────

    let str (s: string) = JStr s
    let strs (xs: string list) = JArr(xs |> List.map JStr)

    /// An object, members in the order given, an absent optional member left out.
    let obj (members: (string * JVal option) list) =
        JObj(members |> List.choose (fun (k, v) -> v |> Option.map (fun v -> k, v)))

    // ─── reading ───────────────────────────────────────────────────────────────────────────────

    /// A reading fault, as a refusal named `Malformed` at a path.
    let fault (at: string) (reason: string) : Refusal =
        { Name = "Malformed"
          Remedy = reason
          At = at }

    type 'a Read = Result<'a, Refusal list>

    let kind (v: JVal) =
        match v with
        | JStr _ -> "a string"
        | JInt _ -> "an integer"
        | JFloat _ -> "a number"
        | JBool _ -> "a boolean"
        | JArr _ -> "a list"
        | JObj _ -> "an object"

    /// The members of an object, refusing any member not in `allowed` and any repeated member.
    let members (at: string) (allowed: string list) (v: JVal) : Map<string, JVal> Read =
        match v with
        | JObj ms ->
            let unknown =
                ms
                |> List.map fst
                |> List.filter (fun k -> not (List.contains k allowed))
                |> List.map (fun k -> fault (at + "." + k) ("'" + k + "' is not a member here"))

            let repeated =
                ms
                |> List.countBy fst
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map (fun (k, _) -> fault (at + "." + k) ("'" + k + "' appears more than once"))

            match unknown @ repeated with
            | [] -> Ok(Map.ofList ms)
            | faults -> Error faults
        | other -> Error [ fault at ("expected an object, found " + kind other) ]

    let optional (m: Map<string, JVal>) (name: string) = Map.tryFind name m

    let required (at: string) (m: Map<string, JVal>) (name: string) : JVal Read =
        match Map.tryFind name m with
        | Some v -> Ok v
        | None -> Error [ fault (at + "." + name) ("'" + name + "' is required") ]

    let asString (at: string) (v: JVal) : string Read =
        match v with
        | JStr s when s.Length > 0 -> Ok s
        | JStr _ -> Error [ fault at "expected a non-empty string" ]
        | other -> Error [ fault at ("expected a string, found " + kind other) ]

    let asInt (at: string) (v: JVal) : int Read =
        match v with
        | JInt i -> Ok i
        | other -> Error [ fault at ("expected an integer, found " + kind other) ]

    let asFloat (at: string) (v: JVal) : float Read =
        match v with
        | JInt i -> Ok(float i)
        | JFloat f -> Ok f
        | other -> Error [ fault at ("expected a number, found " + kind other) ]

    let asBool (at: string) (v: JVal) : bool Read =
        match v with
        | JBool b -> Ok b
        | other -> Error [ fault at ("expected a boolean, found " + kind other) ]

    let asList (at: string) (v: JVal) : JVal list Read =
        match v with
        | JArr xs -> Ok xs
        | other -> Error [ fault at ("expected a list, found " + kind other) ]

    /// Every item read, or every fault of every item.
    let all (results: 'a Read list) : 'a list Read =
        let faults =
            results
            |> List.collect (fun r ->
                match r with
                | Error fs -> fs
                | Ok _ -> [])

        if faults.IsEmpty then
            Ok(
                results
                |> List.choose (fun r ->
                    match r with
                    | Ok x -> Some x
                    | Error _ -> None)
            )
        else
            Error faults

    /// A list member, each item read by `item` at its index.
    let listOf (at: string) (item: string -> JVal -> 'a Read) (v: JVal) : 'a list Read =
        asList at v
        |> Result.bind (fun xs -> xs |> List.mapi (fun i x -> item (at + "[" + string i + "]") x) |> all)

    /// A member that defaults to the empty list when absent.
    let listMember at m name item =
        match optional m name with
        | None -> Ok []
        | Some v -> listOf (at + "." + name) item v

    let optionMember at m name item =
        match optional m name with
        | None -> Ok None
        | Some v -> item (at + "." + name) v |> Result.map Some

    let requiredMember at m name item =
        required at m name |> Result.bind (item (at + "." + name))

    /// Read one of a closed set of spellings.
    let closed (at: string) (cases: (string * 'a) list) (v: JVal) : 'a Read =
        match v with
        | JStr s ->
            match List.tryFind (fun (k, _) -> k = s) cases with
            | Some(_, x) -> Ok x
            | None -> Error [ fault at ("'" + s + "' is not one of " + (cases |> List.map fst |> String.concat ", ")) ]
        | other -> Error [ fault at ("expected a string, found " + kind other) ]

    /// The spelling of a closed-set value.
    let spell (cases: (string * 'a) list) (x: 'a) =
        cases |> List.find (fun (_, y) -> y = x) |> fst

    /// Combine reads: `Ok` only when every one is, every fault otherwise.
    let errorsOf (r: 'a Read) =
        match r with
        | Ok _ -> []
        | Error fs -> fs
