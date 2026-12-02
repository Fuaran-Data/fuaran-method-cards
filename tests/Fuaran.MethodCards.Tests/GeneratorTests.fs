// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// The four generators, against what METHOD_CARD.md §13 says of each beyond the byte-equal corpus.
module Fuaran.MethodCards.Tests.GeneratorTests

open System.IO
open Expecto
open Fuaran.Core
open Fuaran.MethodCards

let private member' (name: string) (v: JVal) =
    match v with
    | JObj ms -> ms |> List.find (fun (k, _) -> k = name) |> snd
    | _ -> failwithf "not an object at %s" name

let private keys (v: JVal) =
    match v with
    | JObj ms -> ms |> List.map fst
    | _ -> []

let private text (v: JVal) =
    match v with
    | JStr s -> s
    | _ -> failwith "not a string"

let private data rows =
    { Rows = rows
      Columns =
        [ { Name = "entity"
            Level = Level.Nominal
            MissingPercent = 0 } ]
        @ [ for n in 1..4 ->
                { Name = $"item{n}"
                  Level = Level.Numeric
                  MissingPercent = 0 } ] }

let private call (json: string) =
    match Wire.read json with
    | Ok v -> v
    | Error e -> failwith e

let private roles =
    """"roles":{"id":"entity","features":["item1","item2","item3","item4"]}"""

let private runOf (dir: string) =
    match Wire.read (Repo.readText (Path.Combine(Repo.corpus, dir, "run.json"))) with
    | Ok v -> ResultEnvelope.decodeRun v |> Repo.ok "run"
    | Error e -> failwith e

let tests =
    testList
        "Generators"
        [ test "the tool definition: arguments in the signature's order, then roles; required as declared" {
              let tool = ToolDefinition.generate (Repo.kmeans ()) |> Repo.ok "tool"
              Expect.equal (text (member' "name" tool)) "cluster_kmeans" "the tool name"
              let schema = member' "inputSchema" tool

              Expect.equal
                  (keys (member' "properties" schema))
                  [ "k"; "exploration"; "restarts"; "seed"; "standardise"; "roles" ]
                  "properties"

              Expect.equal (member' "required" schema) (JArr [ JStr "seed"; JStr "roles" ]) "required"
              Expect.equal (member' "additionalProperties" schema) (JBool false) "closed"
          }

          test "the prompt fragment fits its budget, drops sections in the declared order, and holds no example" {
              let card = Repo.kmeans ()
              let full = PromptFragment.generate card |> Repo.ok "fragment"
              let fullText = text (member' "text" full)
              Expect.isLessThanOrEqual fullText.Length PromptFragment.DefaultBudget "within the default budget"
              Expect.isFalse (fullText.Contains card.Examples.Head.Result) "no worked example in the prompt"
              Expect.stringContains fullText "describe kmeans" "the describe surface is named"

              let lengths =
                  [ 900; 700; 500; 300 ]
                  |> List.map (fun budget ->
                      let entry = PromptFragment.generateAt budget card |> Repo.ok $"at {budget}"
                      let t = text (member' "text" entry)
                      Expect.isLessThanOrEqual t.Length budget $"within {budget}"

                      let omitted =
                          match member' "omitted" entry with
                          | JArr xs -> xs |> List.map text
                          | _ -> []

                      // Nothing was left out that would still have fitted.
                      for name in omitted do
                          let line =
                              PromptFragment.sections card
                              |> List.pick (fun (k, v) -> if k = name then v else None)

                          Expect.isGreaterThan (t.Length + 1 + line.Length) budget $"{name} did not fit at {budget}"

                      omitted.Length)

              Expect.isTrue (lengths = List.sort lengths) "a smaller budget omits at least as much"

              match PromptFragment.generateAt 40 card with
              | Ok _ -> failtest "a budget below the header was admitted"
              | Error faults -> Expect.equal (Repo.names faults) [ "FragmentOverBudget" ] "refused by name"
          }

          test "the validator resolves defaults, and the parameter hash is the resolved call's" {
              let card = Repo.kmeans ()

              let resolve json =
                  Validator.validate card (data 15) (call json) |> Repo.ok json

              let bare = resolve ("""{"seed":7,""" + roles + "}")

              let spelled =
                  resolve ("""{""" + roles + ""","standardise":true,"restarts":20,"seed":7}""")

              let other = resolve ("""{"seed":8,""" + roles + "}")

              Expect.equal
                  (Validator.paramHash card bare)
                  (Validator.paramHash card spelled)
                  "defaults and order do not move it"

              Expect.notEqual (Validator.paramHash card bare) (Validator.paramHash card other) "a different seed does"

              Expect.equal
                  (bare.Arguments |> List.map fst)
                  [ "restarts"; "seed"; "standardise" ]
                  "an unset optional argument with no default is left out"
          }

          test "the validator reports every refusal of a call at once" {
              let card = Repo.kmeans ()

              match Validator.validate card (data 15) (call """{"k":1,"standardise":3,"roles":{"id":"entity"}}""") with
              | Ok _ -> failtest "admitted"
              | Error faults ->
                  Expect.equal
                      (Repo.names faults)
                      [ "ArgumentOutOfRange"
                        "MissingArgument"
                        "ArgumentMistyped"
                        "MissingRole"
                        "KChosenWithoutExploration" ]
                      "every refusal, in the order of §13.3"
          }

          test "the result envelope's method is the card identity, the parameter hash and the vintage" {
              let card = Repo.kmeans ()
              let run = runOf "kmeans"
              let envelope = ResultEnvelope.generate card run |> Repo.ok "envelope"
              let resolved = Validator.validate card run.Data run.Call |> Repo.ok "call"
              let paramHash = Validator.paramHash card resolved
              let m = member' "method" envelope
              Expect.equal (text (member' "operation" m)) card.Identity.Id "operation"
              Expect.equal (text (member' "version" m)) card.Identity.Version "version"
              Expect.equal (text (member' "card" m)) (CardHash.ofCard card |> Repo.ok "hash") "card hash"
              Expect.equal (text (member' "paramHash" m)) paramHash "parameter hash"
              Expect.equal (text (member' "vintage" m)) run.Vintage "vintage"

              let fact = member' "fact" m

              Expect.equal
                  (member' "method" fact)
                  (ResultEnvelope.encodeFactMethod (
                      Fuaran.Facts.MethodRef.Computed(card.Identity.Id, card.Identity.Version, paramHash)
                  ))
                  "the Fact method field"

              Expect.equal (member' "inputHashes" fact) (JArr [ JStr run.Vintage ]) "the vintage is the Fact's input"
              Expect.isTrue (Fuaran.Facts.InputHash.isContentHash paramHash) "the parameter hash is a content hash"
          }

          test "the result envelope reads each diagnostic against its bands and keeps the numbers out of prose" {
              let card = Repo.kmeans ()
              let run = runOf "kmeans"
              let envelope = ResultEnvelope.generate card run |> Repo.ok "envelope"

              let diagnostics =
                  match member' "diagnostics" envelope with
                  | JArr xs -> xs
                  | _ -> []

              let silhouette =
                  diagnostics |> List.find (fun d -> text (member' "name" d) = "silhouette")

              Expect.equal (text (member' "reads" silhouette)) "clear structure" "0.62 reads as clear structure"
              Expect.equal (member' "withinHealthy" silhouette) (JBool true) "and is healthy"

              let prose =
                  match member' "interpretation" envelope with
                  | JObj ms ->
                      ms
                      |> List.collect (fun (_, v) ->
                          match v with
                          | JArr xs -> xs |> List.map text
                          | _ -> [])
                  | _ -> []

              for d in run.Diagnostics do
                  let figure = string d.Value
                  Expect.isFalse (prose |> List.exists (fun p -> p.Contains figure)) $"{figure} is not in the prose"
          }

          test "the result envelope refuses a run the card does not describe" {
              let card = Repo.kmeans ()
              let run = runOf "kmeans"

              let refused (r: Run) =
                  match ResultEnvelope.generate card r with
                  | Ok _ -> []
                  | Error faults -> Repo.names faults

              Expect.equal
                  (refused { run with Vintage = "yesterday" })
                  [ "EnvelopeInvalid" ]
                  "a vintage that is no content hash"

              Expect.equal
                  (refused
                      { run with
                          Tables =
                              [ { Name = "loadings"
                                  Kind = "fact"
                                  Rows = [] } ] })
                  [ "EnvelopeInvalid" ]
                  "an undeclared table"

              Expect.equal
                  (refused
                      { run with
                          Warnings = [ "something else" ] })
                  [ "EnvelopeInvalid" ]
                  "an undeclared warning"

              Expect.equal
                  (refused
                      { run with
                          Call = call ("""{"k":3,"seed":7,""" + roles + "}") })
                  [ "KChosenWithoutExploration" ]
                  "a call the validator refuses"
          } ]
