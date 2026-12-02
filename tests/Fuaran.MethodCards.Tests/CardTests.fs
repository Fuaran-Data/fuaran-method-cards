// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// The card: its codec is a fixed point, its hash is the content address of its canonical text as the
/// text states it, and every rule of METHOD_CARD.md §12.1 refuses the card that breaks it.
module Fuaran.MethodCards.Tests.CardTests

open System.IO
open System.Security.Cryptography
open System.Text
open Expecto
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
                    "card.interpretation.say[0]" ]

              Expect.isEmpty (brokenAt k) "the worked example is well formed"

              for what, card, at in cases do
                  Expect.contains (brokenAt card) at what
          } ]
