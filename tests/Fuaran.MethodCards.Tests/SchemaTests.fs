// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// The schema stage of the gate: the manifest under schemas/v1 names every family and every schema
/// file beside it; each schema uses only keywords the suite's validator implements; every corpus file
/// validates against the schema its kind names; and the schemas and the codec agree on what they refuse.
module Fuaran.MethodCards.Tests.SchemaTests

open System.IO
open System.Text.Json
open Expecto
open Fuaran.MethodCards

let private manifest () =
    let path = Path.Combine(Repo.schemas, "manifest.json")
    Expect.isTrue (File.Exists path) $"schemas/v1/manifest.json exists ({path})"
    JsonDocument.Parse(File.ReadAllText path).RootElement

let private listed () =
    [ for s in manifest().GetProperty("schemas").EnumerateArray() ->
          s.GetProperty("name").GetString(), s.GetProperty("file").GetString() ]

/// Which schema each corpus file validates against.
let private schemaOf =
    [ "card.json", "card.schema.json"
      "tool.json", "tool-definition.schema.json"
      "prompt.json", "prompt-fragment.schema.json"
      "validation.json", "validation.schema.json"
      "envelope.json", "result-envelope.schema.json" ]

let private mutate (text: string) (f: Nodes.JsonObject -> unit) =
    let node = Nodes.JsonNode.Parse(text).AsObject()
    f node
    node.ToJsonString()

/// Set the member at a path of member names and list indices.
let private setAt (path: string list) (value: Nodes.JsonNode) (o: Nodes.JsonObject) =
    let step (n: Nodes.JsonNode) (k: string) =
        match System.Int32.TryParse k with
        | true, i -> n.AsArray().[i]
        | _ -> n.AsObject().[k]

    let parent =
        path |> List.take (path.Length - 1) |> List.fold step (o :> Nodes.JsonNode)

    parent.AsObject().[List.last path] <- value

let tests =
    testList
        "Schemas"
        [ test "the manifest names the specification's family and lists its schemas" {
              let m = manifest ()
              Expect.equal (m.GetProperty("family").GetString()) Specification.Family "family"
              Expect.equal (m.GetProperty("schemas").ValueKind) JsonValueKind.Array "schemas is a list"
              Expect.equal (listed () |> List.map fst |> List.head) "card" "the card first"
          }

          test "every schema the manifest lists is a file beside it, and every schema file is listed" {
              let files = listed () |> List.map snd

              for file in files do
                  Expect.isTrue (File.Exists(Path.Combine(Repo.schemas, file))) $"schemas/v1/{file} exists"

              let onDisk =
                  Directory.GetFiles(Repo.schemas, "*.schema.json")
                  |> Array.map Path.GetFileName
                  |> Set.ofArray

              Expect.equal (Set.ofList files) onDisk "the manifest and the directory agree"
              Expect.equal (List.distinct files) files "no schema listed twice"
              printfn "schemas: %d listed in the manifest" files.Length
          }

          test "the manifest lists the card, its eight parts and the five artefact families" {
              let names = listed () |> List.map fst

              for part in Specification.parts do
                  Expect.contains names part $"{part} has a schema"

              for family in
                  [ "toolDefinition"
                    "promptFragment"
                    "validation"
                    "refusal"
                    "resultEnvelope" ] do
                  Expect.contains names family $"{family} has a schema"
          }

          test "every schema uses only the keywords the suite's validator implements" {
              let family = JsonSchema.load Repo.schemas

              for KeyValue(file, doc) in family.Docs do
                  let unsupported = Set.difference (JsonSchema.keywords doc) JsonSchema.supported
                  Expect.isEmpty unsupported $"{file} uses only supported keywords"
          }

          test "every corpus file validates against the schema its kind names" {
              let family = JsonSchema.load Repo.schemas
              let mutable checkedFiles = 0

              for dir in Repo.cardDirs () do
                  for file, schema in schemaOf do
                      let path = Path.Combine(dir, file)
                      Expect.isTrue (File.Exists path) $"{Path.GetFileName dir}/{file} exists"
                      let errors = JsonSchema.validate family schema (Repo.readText path)
                      Expect.isEmpty errors $"{Path.GetFileName dir}/{file} validates against {schema}"
                      checkedFiles <- checkedFiles + 1

              Expect.isGreaterThan checkedFiles 0 "files were validated"
          }

          test "the schemas and the codec refuse the same broken cards" {
              let family = JsonSchema.load Repo.schemas
              let text = Repo.readText (Path.Combine(Repo.corpus, "kmeans", "card.json"))

              let broken =
                  [ "an unknown top-level member", mutate text (setAt [ "notes" ] (Nodes.JsonValue.Create "x"))
                    "no identity", mutate text (fun o -> o.Remove "identity" |> ignore)
                    "an unknown determinism",
                    mutate text (setAt [ "identity"; "determinism" ] (Nodes.JsonValue.Create "Random"))
                    "another family", mutate text (setAt [ "family" ] (Nodes.JsonValue.Create "method-card/v2"))
                    "a parameter of no type",
                    mutate text (setAt [ "signature"; "parameters"; "0"; "type" ] (Nodes.JsonValue.Create "date"))
                    "an integer bound on a boolean",
                    mutate text (setAt [ "signature"; "parameters"; "4"; "minimum" ] (Nodes.JsonValue.Create 1))
                    "an empty summary", mutate text (setAt [ "meaning"; "summary" ] (Nodes.JsonValue.Create ""))
                    "an unknown epistemic rung",
                    mutate text (setAt [ "interpretation"; "epistemicRung" ] (Nodes.JsonValue.Create "speculative")) ]

              Expect.isEmpty (JsonSchema.validate family "card.schema.json" text) "the unbroken card validates"

              for what, b in broken do
                  Expect.isNonEmpty (JsonSchema.validate family "card.schema.json" b) $"the schema refuses {what}"

                  match CardCodec.read b with
                  | Ok _ -> failtest $"the codec admits {what}"
                  | Error faults ->
                      Expect.all faults (fun f -> f.Name = "Malformed") $"the codec refuses {what} as Malformed"
          }

          test "a string ending in a newline is refused by a pattern ending in a closing dollar, as ECMA-262 reads it" {
              let schema =
                  JsonDocument.Parse("""{ "type": "string", "pattern": "^[a-z]+$" }""").RootElement

              let family =
                  { JsonSchema.Family.Directory = ""
                    JsonSchema.Family.Docs = Map.ofList [ "s.schema.json", schema ] }

              let check (text: string) =
                  JsonSchema.validate family "s.schema.json" (JsonSerializer.Serialize text)

              Expect.isEmpty (check "abc") "a plain match is admitted"
              Expect.isNonEmpty (check "abc\n") "a final newline is no part of a match"
              Expect.isNonEmpty (check "abc\ndef") "an inner newline is refused"
          } ]
