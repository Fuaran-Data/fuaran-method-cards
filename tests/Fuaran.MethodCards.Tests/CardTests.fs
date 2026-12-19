// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// The card: its codec is a fixed point, its hash is the content address of its canonical text as the
/// text states it, and every rule of METHOD_CARD.md §12.1 refuses the card that breaks it.
module Fuaran.MethodCards.Tests.CardTests

open System.IO
open System.Security.Cryptography
open System.Text
open Expecto
open Fuaran.Core
open Fuaran.MethodCards

let private hashOf card = CardHash.ofCard card |> Repo.ok "hash"

/// The rule a card breaks, by the path it is refused at.
let private brokenAt (card: Card) =
    match CardHash.ofCard card with
    | Ok _ -> []
    | Error faults ->
        Expect.all faults (fun f -> f.Name = "CardInvalid") "a broken rule is CardInvalid"
        faults |> List.map (fun f -> f.At)

let tests =
    testList
        "Card"
        [ test "every corpus card reads, writes and reads again to the same card and the same text" {
              for dir in Repo.cardDirs () do
                  let card = Repo.cardOf dir
                  let text = CardCodec.write card
                  let again = CardCodec.read text |> Repo.ok "re-read"
                  Expect.equal again card $"{Path.GetFileName dir} round-trips"
                  Expect.equal (CardCodec.write again) text $"{Path.GetFileName dir}'s canonical text is a fixed point"
          }

          test "a card's hash is sha256 over the UTF-8 bytes of its canonical text, as §2.3 states it" {
              for dir in Repo.cardDirs () do
                  let card = Repo.cardOf dir
                  let canonical = (CardCodec.write card).TrimEnd '\n'

                  let independent =
                      "sha256:"
                      + (SHA256.HashData(Encoding.UTF8.GetBytes canonical)
                         |> Array.map (fun b -> b.ToString "x2")
                         |> String.concat "")

                  Expect.equal (hashOf card) independent $"{Path.GetFileName dir}"
          }

          test "the hash ignores how the card's text is laid out and moves with what it says" {
              let card = Repo.kmeans ()
              let text = Repo.readText (Path.Combine(Repo.corpus, "kmeans", "card.json"))
              let node = System.Text.Json.Nodes.JsonNode.Parse(text).AsObject()
              let identity = node["identity"].DeepClone()
              node.Remove "identity" |> ignore
              node.Add("identity", identity)

              let reordered = CardHash.ofText (node.ToJsonString()) |> Repo.ok "reordered"
              Expect.equal (snd reordered) (hashOf card) "member order and whitespace do not move the hash"

              let edited =
                  { card with
                      Meaning =
                          { card.Meaning with
                              Answers = card.Meaning.Answers + " " } }

              Expect.notEqual (hashOf edited) (hashOf card) "a changed word moves the hash"

              let bumped =
                  { card with
                      Identity = { card.Identity with Version = "1.0.1" } }

              Expect.notEqual (hashOf bumped) (hashOf card) "a new version is a new hash"
          }

          test "the codec reports its faults with their paths" {
              let at (text: string) =
                  match CardCodec.read text with
                  | Ok _ -> failtest "admitted"
                  | Error faults -> faults |> List.map (fun f -> f.At)

              Expect.equal
                  (at """{"family":"method-card/v1","extra":1}""")
                  [ "card.extra" ]
                  "an unknown member refuses its object before its members are read"

              let missing = at """{"family":"method-card/v1","identity":{"id":"x"}}"""
              Expect.contains missing "card.identity.version" "a missing member inside a part"
              Expect.contains missing "card.meaning" "a missing part"
          }

          test "each rule of §12.1 refuses the card that breaks it, at its path" {
              let k = Repo.kmeans ()
              let i = k.Identity
              let s = k.Signature
              let a = k.Applicability

              let p (name: string) =
                  s.Parameters |> List.find (fun x -> x.Name = name)

              let cases =
                  [ "a bad id",
                    { k with
                        Identity = { i with Id = "K-Means" } },
                    "card.identity.id"
                    "a bad version",
                    { k with
                        Identity = { i with Version = "1.0" } },
                    "card.identity.version"
                    "a bad definition hash",
                    { k with
                        Identity = { i with DefinitionHash = "sha256:abc" } },
                    "card.identity.definitionHash"
                    "more determinism than the kernel's exactness",
                    { k with
                        Identity =
                            { i with
                                Exactness = Some Exactness.HostRounded } },
                    "card.identity.determinism"
                    "a seeded card with no seed argument",
                    { k with
                        Signature = { s with Seed = None } },
                    "card.signature.seed"
                    "a seed argument that is optional",
                    { k with
                        Signature = { s with Seed = Some "restarts" } },
                    "card.signature.seed"
                    "a pinned card naming a seed",
                    { k with
                        Identity =
                            { i with
                                Determinism = Determinism.Pinned } },
                    "card.signature.seed"
                    "a bad tool name",
                    { k with
                        Signature = { s with ToolName = "Cluster" } },
                    "card.signature.toolName"
                    "an argument named twice",
                    { k with
                        Signature =
                            { s with
                                Parameters = s.Parameters @ [ p "k" ] } },
                    "card.signature.parameters"
                    "a required argument with a default",
                    { k with
                        Signature =
                            { s with
                                Parameters =
                                    s.Parameters
                                    |> List.map (fun x ->
                                        if x.Name = "restarts" then
                                            { x with Required = true }
                                        else
                                            x) } },
                    "card.signature.parameters[2].default"
                    "a default outside the range",
                    { k with
                        Signature =
                            { s with
                                Parameters =
                                    s.Parameters
                                    |> List.map (fun x ->
                                        if x.Name = "restarts" then
                                            { x with
                                                Default = Some(DefaultValue.Integer 0) }
                                        else
                                            x) } },
                    "card.signature.parameters[2].default"
                    "a condition with a reserved name",
                    { k with
                        Signature =
                            { s with
                                Refusals =
                                    [ { s.Refusals.Head with
                                          Name = "MissingRole" } ] } },
                    "card.signature.refusals[0].name"
                    "a condition named twice",
                    { k with
                        Signature =
                            { s with
                                Refusals =
                                    [ { s.Refusals.Head with
                                          Name = "TwoItems" } ] } },
                    "card"
                    "a check on an argument the card does not have",
                    { k with
                        Applicability =
                            { a with
                                Preconditions =
                                    [ { a.Preconditions.Head with
                                          Check = Some(Check.MinRowsPer("groups", 5)) } ] } },
                    "card.applicability.preconditions[0].check.parameter"
                    "a check on a role the card does not declare",
                    { k with
                        Applicability =
                            { a with
                                Preconditions =
                                    [ { a.Preconditions.Head with
                                          Check = Some(Check.MinColumns(Role.Wave, 2)) } ] } },
                    "card.applicability.preconditions[0].check.role"
                    "a judgement whose evidence is required",
                    { k with
                        Applicability =
                            { a with
                                Choice =
                                    match a.Choice with
                                    | Choice.Judgement(_, _, c) -> Choice.Judgement("k", "seed", c)
                                    | other -> other } },
                    "card.applicability.choice.evidence"
                    "bands out of order",
                    { k with
                        Outputs =
                            { k.Outputs with
                                Diagnostics =
                                    k.Outputs.Diagnostics |> List.map (fun d -> { d with Bands = List.rev d.Bands }) } },
                    "card.outputs.diagnostics[0].bands"
                    "a slot that names nothing",
                    { k with
                        Interpretation =
                            { k.Interpretation with
                                Say = [ "{groups} groups." ] } },
                    "card.interpretation.say[0]"
                    "a figure outside a slot",
                    { k with
                        Interpretation =
                            { k.Interpretation with
                                Say = [ "{k} groups; silhouette above 0.5." ] } },
                    "card.interpretation.say[0]"
                    "an unclosed slot hiding a figure",
                    { k with
                        Interpretation =
                            { k.Interpretation with
                                Say = [ "{k} groups; {silhouette above 0.5." ] } },
                    "card.interpretation.say[0]"
                    "an unclosed slot without a figure",
                    { k with
                        Interpretation =
                            { k.Interpretation with
                                Say = [ "{k} groups; {silhouette" ] } },
                    "card.interpretation.say[0]"
                    "a judgement whose parameter and evidence are the same argument",
                    { k with
                        Applicability =
                            { a with
                                Choice =
                                    match a.Choice with
                                    | Choice.Judgement(_, _, c) -> Choice.Judgement("exploration", "exploration", c)
                                    | other -> other } },
                    "card.applicability.choice.evidence"
                    "a default whose kind mismatches its integer parameter",
                    { k with
                        Signature =
                            { s with
                                Parameters =
                                    s.Parameters
                                    |> List.map (fun x ->
                                        if x.Name = "restarts" then
                                            { x with
                                                Default = Some(DefaultValue.String "20") }
                                        else
                                            x) } },
                    "card.signature.parameters[2].default"
                    "a default whose kind mismatches its boolean parameter",
                    { k with
                        Signature =
                            { s with
                                Parameters =
                                    s.Parameters
                                    |> List.map (fun x ->
                                        if x.Name = "standardise" then
                                            { x with
                                                Default = Some(DefaultValue.Integer 1) }
                                        else
                                            x) } },
                    "card.signature.parameters[4].default"
                    "an empty string default on a string parameter",
                    { k with
                        Signature =
                            { s with
                                Parameters =
                                    s.Parameters
                                    |> List.map (fun x ->
                                        if x.Name = "exploration" then
                                            { x with
                                                Default = Some(DefaultValue.String "") }
                                        else
                                            x) } },
                    "card.signature.parameters[1].default" ]

              Expect.isEmpty (brokenAt k) "the worked example is well formed"

              for what, card, at in cases do
                  Expect.contains (brokenAt card) at what
          }

          test "CardCodec.decodeParameter refuses an empty string default" {
              let json =
                  """{"name":"exploration","meaning":"note","type":"string","required":false,"default":""}"""

              let v =
                  match Wire.read json with
                  | Ok x -> x
                  | Error e -> failwith e

              match CardCodec.decodeParameter "card.signature.parameters[0]" v with
              | Ok _ -> failtest "empty string default was admitted"
              | Error faults ->
                  Expect.equal (faults |> List.map (fun f -> f.Name)) [ "Malformed" ] "refused as Malformed"

                  Expect.equal
                      (faults |> List.map (fun f -> f.At))
                      [ "card.signature.parameters[0].default" ]
                      "at default"
          }

          test "Validator refuses MinRowsPer overflow, duplicate columns, duplicate keys, and defaulted judgement" {
              let k = Repo.kmeans ()

              let profile =
                  { Rows = 15
                    Columns =
                      [ { Name = "entity"
                          Level = Level.Nominal
                          MissingPercent = 0 }
                        { Name = "item1"
                          Level = Level.Numeric
                          MissingPercent = 0 }
                        { Name = "item2"
                          Level = Level.Numeric
                          MissingPercent = 0 } ] }

              let validRoles =
                  JObj [ "id", JStr "entity"; "features", JArr [ JStr "item1"; JStr "item2" ] ]

              // (a) MinRowsPer 32-bit multiplication overflow: 5 * 500_000_000 overflows int32 to negative.
              let unboundedK =
                  { k with
                      Signature =
                          { k.Signature with
                              Parameters =
                                  k.Signature.Parameters
                                  |> List.map (fun p ->
                                      if p.Name = "k" then
                                          { p with
                                              Type = ParameterType.Integer(Some 2, None) }
                                      else
                                          p) } }

              let overflowCall =
                  JObj
                      [ "k", JInt 500_000_000
                        "exploration", JStr "checked"
                        "seed", JInt 7
                        "roles", validRoles ]

              match Validator.validate unboundedK profile overflowCall with
              | Ok _ -> failtest "MinRowsPer overflow bypassed row floor"
              | Error faults -> Expect.contains (Repo.names faults) "FiveEntitiesPerGroup" "overflow refused"

              // (b) Duplicate column names bypassing MinColumns.
              let dupColCall =
                  JObj
                      [ "seed", JInt 7
                        "roles", JObj [ "id", JStr "entity"; "features", JArr [ JStr "item1"; JStr "item1" ] ] ]

              match Validator.validate k profile dupColCall with
              | Ok _ -> failtest "duplicate columns bypassed MinColumns"
              | Error faults -> Expect.contains (Repo.names faults) "TwoItems" "duplicate columns refused"

              // (c) Duplicate JObj keys in arguments and roles.
              let dupArgCall = JObj [ "seed", JInt 7; "seed", JInt 8; "roles", validRoles ]

              match Validator.validate k profile dupArgCall with
              | Ok _ -> failtest "duplicate argument key admitted"
              | Error faults -> Expect.contains (Repo.names faults) "Malformed" "duplicate arg key refused"

              let dupRolesKeyCall =
                  JObj [ "seed", JInt 7; "roles", validRoles; "roles", validRoles ]

              match Validator.validate k profile dupRolesKeyCall with
              | Ok _ -> failtest "duplicate roles key admitted"
              | Error faults -> Expect.contains (Repo.names faults) "Malformed" "duplicate roles key refused"

              let dupRoleEntryCall =
                  JObj
                      [ "seed", JInt 7
                        "roles",
                        JObj
                            [ "id", JStr "entity"
                              "id", JStr "entity"
                              "features", JArr [ JStr "item1"; JStr "item2" ] ] ]

              match Validator.validate k profile dupRoleEntryCall with
              | Ok _ -> failtest "duplicate role entry admitted"
              | Error faults -> Expect.contains (Repo.names faults) "Malformed" "duplicate role entry refused"

              // (d) Defaulted parameter bypassing Choice.Judgement.
              let defaultedK =
                  { k with
                      Signature =
                          { k.Signature with
                              Parameters =
                                  k.Signature.Parameters
                                  |> List.map (fun p ->
                                      if p.Name = "k" then
                                          { p with
                                              Default = Some(DefaultValue.Integer 3) }
                                      else
                                          p) } }

              let omittedKCall = JObj [ "seed", JInt 7; "roles", validRoles ]

              match Validator.validate defaultedK profile omittedKCall with
              | Ok _ -> failtest "defaulted parameter bypassed Choice.Judgement"
              | Error faults ->
                  Expect.contains (Repo.names faults) "KChosenWithoutExploration" "defaulted judgement refused"
          }

          test "Validator and ResultEnvelope refuse invalid data profiles and duplicate run outputs" {
              let k = Repo.kmeans ()

              let validCall =
                  JObj
                      [ "seed", JInt 7
                        "roles", JObj [ "id", JStr "entity"; "features", JArr [ JStr "item1"; JStr "item2" ] ] ]

              let negRows =
                  { Rows = -1
                    Columns =
                      [ { Name = "entity"
                          Level = Level.Nominal
                          MissingPercent = 0 }
                        { Name = "item1"
                          Level = Level.Numeric
                          MissingPercent = 0 }
                        { Name = "item2"
                          Level = Level.Numeric
                          MissingPercent = 0 } ] }

              match Validator.decodeProfile "data" (Validator.encodeProfile negRows) with
              | Ok _ -> failtest "negative rows decoded"
              | Error faults -> Expect.contains (Repo.names faults) "Malformed" "negative rows refused at decode"

              match Validator.validate k negRows validCall with
              | Ok _ -> failtest "negative rows validated"
              | Error faults -> Expect.contains (Repo.names faults) "Malformed" "negative rows refused at validate"

              let badMissing =
                  { negRows with
                      Rows = 15
                      Columns =
                          [ { Name = "entity"
                              Level = Level.Nominal
                              MissingPercent = 101 }
                            { Name = "item1"
                              Level = Level.Numeric
                              MissingPercent = 0 }
                            { Name = "item2"
                              Level = Level.Numeric
                              MissingPercent = 0 } ] }

              match Validator.decodeProfile "data" (Validator.encodeProfile badMissing) with
              | Ok _ -> failtest "missingPercent > 100 decoded"
              | Error faults -> Expect.contains (Repo.names faults) "Malformed" "missingPercent > 100 refused"

              let dupColProfile =
                  { negRows with
                      Rows = 15
                      Columns =
                          [ { Name = "entity"
                              Level = Level.Nominal
                              MissingPercent = 0 }
                            { Name = "item1"
                              Level = Level.Numeric
                              MissingPercent = 0 }
                            { Name = "item1"
                              Level = Level.Numeric
                              MissingPercent = 0 } ] }

              match Validator.decodeProfile "data" (Validator.encodeProfile dupColProfile) with
              | Ok _ -> failtest "duplicate profile column decoded"
              | Error faults -> Expect.contains (Repo.names faults) "Malformed" "duplicate profile column refused"

              let runJson = Repo.readText (Path.Combine(Repo.corpus, "kmeans", "run.json"))

              let baseRun =
                  match Wire.read runJson with
                  | Ok v -> ResultEnvelope.decodeRun v |> Repo.ok "run"
                  | Error e -> failwith e

              let dupTablesRun =
                  { baseRun with
                      Tables = baseRun.Tables @ [ baseRun.Tables.Head ] }

              match ResultEnvelope.generate k dupTablesRun with
              | Ok _ -> failtest "duplicate table names admitted"
              | Error faults -> Expect.contains (Repo.names faults) "EnvelopeInvalid" "duplicate table names refused"

              let dupDiagsRun =
                  { baseRun with
                      Diagnostics = baseRun.Diagnostics @ [ baseRun.Diagnostics.Head ] }

              match ResultEnvelope.generate k dupDiagsRun with
              | Ok _ -> failtest "duplicate diagnostic names admitted"
              | Error faults ->
                  Expect.contains (Repo.names faults) "EnvelopeInvalid" "duplicate diagnostic names refused"
          }

          test
              "EpistemicRung forms a total lattice, defaults fail-safe to Observation on unannotated cards, and round-trips through codec, hash and envelope" {
              Expect.equal
                  EpistemicRung.all
                  [ EpistemicRung.Observation
                    EpistemicRung.Comparison
                    EpistemicRung.Association
                    EpistemicRung.QuasiExperimental
                    EpistemicRung.Causal ]
                  "ascending five-rung order"

              Expect.equal
                  (EpistemicRung.all |> List.map EpistemicRung.toWire)
                  [ "observation"; "comparison"; "association"; "quasiExperimental"; "causal" ]
                  "canonical wire tokens"

              for i, a in List.indexed EpistemicRung.all do
                  Expect.equal (EpistemicRung.rank a) i "rank matches ascending index"
                  Expect.equal (EpistemicRung.tryParse (EpistemicRung.toWire a)) (Some a) "toWire/tryParse round-trip"

                  for j, b in List.indexed EpistemicRung.all do
                      Expect.equal (EpistemicRung.allows a b) (i <= j) "allows matches rank order"
                      Expect.equal (EpistemicRung.meet a b) (if i <= j then a else b) "meet is rank minimum"
                      Expect.equal (EpistemicRung.join a b) (if i >= j then a else b) "join is rank maximum"

              Expect.isNone (EpistemicRung.tryParse "Causal") "wire tokens are case-sensitive"

              Expect.equal
                  (EpistemicRung.ofOption None)
                  EpistemicRung.Observation
                  "None defaults fail-safe to Observation"

              Expect.notEqual (EpistemicRung.ofOption None) EpistemicRung.Causal "None never defaults to Causal"

              Expect.equal
                  (EpistemicRung.minOf [])
                  EpistemicRung.Observation
                  "empty minOf defaults fail-safe to Observation"

              Expect.isFalse
                  (EpistemicRung.allows EpistemicRung.Causal EpistemicRung.Association)
                  "Association never authorizes Causal"

              for dir in Repo.cardDirs () do
                  let card = Repo.cardOf dir
                  Expect.isNone card.Interpretation.EpistemicRung $"{Path.GetFileName dir} omits epistemicRung"

                  Expect.equal
                      (EpistemicRung.ofCard card)
                      EpistemicRung.Observation
                      $"{Path.GetFileName dir} resolves fail-safe to Observation"

              let k = Repo.kmeans ()

              let run =
                  match Wire.read (Repo.readText (Path.Combine(Repo.corpus, "kmeans", "run.json"))) with
                  | Ok v -> ResultEnvelope.decodeRun v |> Repo.ok "run"
                  | Error e -> failwith e

              let family = JsonSchema.load Repo.schemas
              let baseHash = hashOf k

              for rung in EpistemicRung.all do
                  let annotated =
                      { k with
                          Interpretation =
                              { k.Interpretation with
                                  EpistemicRung = Some rung } }

                  let wireText = CardCodec.write annotated

                  Expect.isEmpty
                      (JsonSchema.validate family "card.schema.json" wireText)
                      "annotated card validates against schema"

                  let decoded = CardCodec.read wireText |> Repo.ok "decoded annotated card"
                  Expect.equal decoded annotated "annotated card round-trips"
                  Expect.equal (EpistemicRung.ofCard decoded) rung "ofCard returns declared rung"
                  Expect.notEqual (hashOf annotated) baseHash "declaring epistemicRung moves CardHash"

                  let env = ResultEnvelope.generate annotated run |> Repo.ok "annotated envelope"
                  let envText = Wire.writeFile env |> Result.defaultWith failwith

                  Expect.isEmpty
                      (JsonSchema.validate family "result-envelope.schema.json" envText)
                      "annotated result envelope validates against schema"

                  match env with
                  | JObj ms ->
                      match ms |> List.find (fun (name, _) -> name = "interpretation") |> snd with
                      | JObj ims ->
                          Expect.contains
                              ims
                              ("epistemicRung", JStr(EpistemicRung.toWire rung))
                              "result envelope carries declared epistemicRung"
                      | _ -> failtest "envelope interpretation is not an object"
                  | _ -> failtest "envelope is not an object"
          } ]
