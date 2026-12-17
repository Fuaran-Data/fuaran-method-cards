// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// A JSON Schema validator for exactly the keywords the family's schemas use, so the suite validates
/// the corpus against the schemas without taking a dependency the library does not need. The schema
/// stage also holds that no schema uses a keyword outside `supported`: a keyword this validator did
/// not implement would otherwise be ignored and read as a pass.
module Fuaran.MethodCards.Tests.JsonSchema

open System
open System.IO
open System.Text.Json
open System.Text.RegularExpressions

/// Every keyword the validator implements, and the annotations it reads and ignores.
let supported =
    set
        [ "$schema"
          "$id"
          "$ref"
          "$defs"
          "title"
          "description"
          "type"
          "properties"
          "required"
          "additionalProperties"
          "items"
          "enum"
          "const"
          "minimum"
          "maximum"
          "minLength"
          "minItems"
          "pattern"
          "oneOf" ]

/// Every keyword a schema document uses, at any depth (the keys under `properties` and `$defs` are
/// names, not keywords).
let rec keywords (e: JsonElement) : Set<string> =
    match e.ValueKind with
    | JsonValueKind.Object ->
        e.EnumerateObject()
        |> Seq.fold
            (fun acc p ->
                let inner =
                    match p.Name with
                    | "properties"
                    | "$defs" ->
                        p.Value.EnumerateObject()
                        |> Seq.fold (fun a q -> Set.union a (keywords q.Value)) Set.empty
                    | "enum"
                    | "const"
                    | "required" -> Set.empty
                    | _ -> keywords p.Value

                Set.add p.Name (Set.union acc inner))
            Set.empty
    | JsonValueKind.Array -> e.EnumerateArray() |> Seq.fold (fun a x -> Set.union a (keywords x)) Set.empty
    | _ -> Set.empty

/// A loaded family of schemas, keyed by file name.
type Family =
    { Directory: string
      Docs: Map<string, JsonElement> }

let load (dir: string) : Family =
    { Directory = dir
      Docs =
        Directory.GetFiles(dir, "*.schema.json")
        |> Array.map (fun f -> Path.GetFileName f, JsonDocument.Parse(File.ReadAllText f).RootElement)
        |> Map.ofArray }

let private resolve (family: Family) (currentFile: string) (reference: string) : string * JsonElement =
    let file, pointer =
        match reference.IndexOf '#' with
        | -1 -> reference, ""
        | 0 -> currentFile, reference.Substring 1
        | i -> reference.Substring(0, i), reference.Substring(i + 1)

    let doc =
        match Map.tryFind file family.Docs with
        | Some d -> d
        | None -> failwithf "unresolved $ref %s from %s" reference currentFile

    let target =
        pointer.Split('/', StringSplitOptions.RemoveEmptyEntries)
        |> Array.fold (fun (e: JsonElement) seg -> e.GetProperty seg) doc

    file, target

let private isInteger (e: JsonElement) =
    e.ValueKind = JsonValueKind.Number
    && (let d = e.GetDouble() in Math.Floor d = d && not (Double.IsInfinity d))

let private typeMatches (e: JsonElement) (t: string) =
    match t, e.ValueKind with
    | "object", JsonValueKind.Object
    | "array", JsonValueKind.Array
    | "string", JsonValueKind.String
    | "number", JsonValueKind.Number
    | "boolean", (JsonValueKind.True | JsonValueKind.False)
    | "null", JsonValueKind.Null -> true
    | "integer", _ -> isInteger e
    | _ -> false

let rec private jsonEqual (a: JsonElement) (b: JsonElement) =
    match a.ValueKind, b.ValueKind with
    | JsonValueKind.Number, JsonValueKind.Number -> a.GetDouble() = b.GetDouble()
    | JsonValueKind.String, JsonValueKind.String -> a.GetString() = b.GetString()
    | JsonValueKind.True, JsonValueKind.True
    | JsonValueKind.False, JsonValueKind.False
    | JsonValueKind.Null, JsonValueKind.Null -> true
    | JsonValueKind.Array, JsonValueKind.Array ->
        let xs = Seq.toList (a.EnumerateArray())
        let ys = Seq.toList (b.EnumerateArray())
        xs.Length = ys.Length && List.forall2 jsonEqual xs ys
    | JsonValueKind.Object, JsonValueKind.Object ->
        let xs = a.EnumerateObject() |> Seq.map (fun p -> p.Name, p.Value) |> Map.ofSeq
        let ys = b.EnumerateObject() |> Seq.map (fun p -> p.Name, p.Value) |> Map.ofSeq

        Set.ofSeq xs.Keys = Set.ofSeq ys.Keys
        && xs |> Map.forall (fun k v -> jsonEqual v ys.[k])
    | _ -> false

/// Every violation of `value` against `schema` (found in `file`), each with its path.
let rec errors (family: Family) (file: string) (schema: JsonElement) (path: string) (value: JsonElement) : string list =
    let has (k: string) =
        let mutable v = Unchecked.defaultof<JsonElement>
        if schema.TryGetProperty(k, &v) then Some v else None

    [ match has "$ref" with
      | Some r ->
          let f, target = resolve family file (r.GetString())
          yield! errors family f target path value
      | None -> ()
      match has "type" with
      | Some t ->
          let types =
              if t.ValueKind = JsonValueKind.Array then
                  [ for x in t.EnumerateArray() -> x.GetString() ]
              else
                  [ t.GetString() ]

          if not (types |> List.exists (typeMatches value)) then
              yield sprintf "%s: expected %s, found %A" path (String.Join("|", types)) value.ValueKind
      | None -> ()
      match has "const" with
      | Some c when not (jsonEqual c value) -> yield sprintf "%s: expected the constant %s" path (c.GetRawText())
      | _ -> ()
      match has "enum" with
      | Some e when not (e.EnumerateArray() |> Seq.exists (jsonEqual value)) ->
          yield sprintf "%s: %s is not in the enumeration" path (value.GetRawText())
      | _ -> ()
      if value.ValueKind = JsonValueKind.Number then
          match has "minimum" with
          | Some m when value.GetDouble() < m.GetDouble() -> yield sprintf "%s: below the minimum" path
          | _ -> ()

          match has "maximum" with
          | Some m when value.GetDouble() > m.GetDouble() -> yield sprintf "%s: above the maximum" path
          | _ -> ()
      if value.ValueKind = JsonValueKind.String then
          let s = value.GetString()

          match has "minLength" with
          | Some m when s.Length < m.GetInt32() -> yield sprintf "%s: shorter than %d" path (m.GetInt32())
          | _ -> ()

          // A schema's pattern is ECMA-262, where `$` ends the input; .NET's `$` also matches before a
          // final newline, so a closing `$` is read as `\z`.
          let ecma (p: string) =
              if p.EndsWith "$" && not (p.EndsWith "\\$") then
                  p.Substring(0, p.Length - 1) + "\\z"
              else
                  p

          match has "pattern" with
          | Some p when not (Regex.IsMatch(s, ecma (p.GetString()))) ->
              yield sprintf "%s: '%s' does not match %s" path s (p.GetString())
          | _ -> ()
      if value.ValueKind = JsonValueKind.Array then
          let items = Seq.toList (value.EnumerateArray())

          match has "minItems" with
          | Some m when items.Length < m.GetInt32() -> yield sprintf "%s: fewer than %d items" path (m.GetInt32())
          | _ -> ()

          match has "items" with
          | Some s ->
              yield!
                  items
                  |> List.mapi (fun i x -> errors family file s (sprintf "%s[%d]" path i) x)
                  |> List.concat
          | None -> ()
      if value.ValueKind = JsonValueKind.Object then
          let members =
              value.EnumerateObject() |> Seq.map (fun p -> p.Name, p.Value) |> Seq.toList

          let props = has "properties"

          match has "required" with
          | Some r ->
              for name in r.EnumerateArray() do
                  if not (members |> List.exists (fun (k, _) -> k = name.GetString())) then
                      yield sprintf "%s: '%s' is required" path (name.GetString())
          | None -> ()

          for k, v in members do
              let declared =
                  match props with
                  | Some p ->
                      let mutable s = Unchecked.defaultof<JsonElement>
                      if p.TryGetProperty(k, &s) then Some s else None
                  | None -> None

              match declared, has "additionalProperties" with
              | Some s, _ -> yield! errors family file s (path + "." + k) v
              | None, Some a when a.ValueKind = JsonValueKind.False -> yield sprintf "%s: '%s' is not allowed" path k
              | None, Some a when a.ValueKind = JsonValueKind.Object -> yield! errors family file a (path + "." + k) v
              | None, _ -> ()
      match has "oneOf" with
      | Some branches ->
          let passing =
              branches.EnumerateArray()
              |> Seq.filter (fun b -> List.isEmpty (errors family file b path value))
              |> Seq.length

          if passing <> 1 then
              yield sprintf "%s: matches %d of the oneOf branches, not exactly one" path passing
      | None -> () ]

/// Validate a JSON text against a schema file of the family.
let validate (family: Family) (schemaFile: string) (text: string) : string list =
    let value = JsonDocument.Parse(text).RootElement
    errors family schemaFile family.Docs.[schemaFile] "$" value
