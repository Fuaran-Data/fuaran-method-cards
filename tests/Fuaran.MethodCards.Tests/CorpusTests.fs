// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// The corpus stage of the gate: every directory under card-fixtures is a card with its authored inputs
/// and its four generated artefacts committed beside it. The stage regenerates the artefacts through the
/// library and compares them byte for byte, holds that the corpus covers every determinism class, and
/// that every validator vector draws exactly the refusals it names.
///
/// To regenerate after a deliberate change, run the suite with METHOD_CARDS_REGENERATE=1, read the
/// diff, and commit the artefacts with the change that moved them.
module Fuaran.MethodCards.Tests.CorpusTests

open System
open System.IO
open Expecto
open Fuaran.MethodCards

let private regenerate =
    Environment.GetEnvironmentVariable "METHOD_CARDS_REGENERATE" = "1"

let private generated (dir: string) =
    let read name = Repo.readText (Path.Combine(dir, name))

    Corpus.generate (read "card.json") (read "vectors.json") (read "run.json")
    |> Repo.ok (Path.GetFileName dir)

let private vectorsOf (dir: string) =
    match Fuaran.MethodCards.Wire.read (Repo.readText (Path.Combine(dir, "vectors.json"))) with
    | Error e -> failwith e
    | Ok v -> Corpus.decodeVectors v |> Repo.ok "vectors"

let tests =
    testList
        "Corpus"
        [ test "card-fixtures holds card directories, each with its three inputs" {
              let dirs = Repo.cardDirs ()
              Expect.isGreaterThanOrEqual dirs.Length 3 "at least three cards"

              for d in dirs do
                  for name in Corpus.inputs do
                      Expect.isTrue (File.Exists(Path.Combine(d, name))) $"{Path.GetFileName d}/{name} exists"

              printfn "corpus: %d card fixture(s)" dirs.Length
          }

          test "every generated artefact regenerates byte for byte" {
              let mutable compared = 0

              for dir in Repo.cardDirs () do
                  for name, text in generated dir do
                      let path = Path.Combine(dir, name)

                      if regenerate then
                          Repo.writeText path text

                      Expect.isTrue (File.Exists path) $"{Path.GetFileName dir}/{name} is committed"
                      Expect.equal (Repo.readText path) text $"{Path.GetFileName dir}/{name} regenerates byte for byte"
                      compared <- compared + 1

              Expect.equal compared (Repo.cardDirs().Length * Corpus.artefacts.Length) "four artefacts per card"
          }

          test "the corpus holds one complete card per determinism class" {
              let classes =
                  Repo.cardDirs ()
                  |> List.map (fun d -> (Repo.cardOf d).Identity.Determinism)
                  |> Set.ofList

              Expect.equal
                  classes
                  (set [ Determinism.Pinned; Determinism.SeededReplayable; Determinism.HostRounded ])
                  "Pinned, SeededReplayable and HostRounded"
          }

          test "every validator vector draws exactly the refusals it names, in order" {
              for dir in Repo.cardDirs () do
                  let card = Repo.cardOf dir

                  for v in vectorsOf dir do
                      let drawn =
                          match Validator.validate card v.Data v.Call with
                          | Ok _ -> []
                          | Error faults -> Repo.names faults

                      Expect.equal drawn v.Expect $"{Path.GetFileName dir}: {v.Name}"
          }

          test "the negative vectors cover a range, a missing role, a breached precondition and an unexplored judgement" {
              let drawn =
                  [ for dir in Repo.cardDirs () do
                        let card = Repo.cardOf dir

                        for v in vectorsOf dir do
                            for name in v.Expect do
                                card, name ]

              let isPrecondition (card: Card, name: string) =
                  card.Applicability.Preconditions
                  |> List.exists (fun c -> c.Name = name && c.Check.IsSome)

              let isJudgement (card: Card, name: string) =
                  match card.Applicability.Choice with
                  | Choice.Judgement(_, _, c) -> c.Name = name
                  | Choice.Mechanical -> false

              Expect.exists drawn (fun (_, n) -> n = "ArgumentOutOfRange") "a parameter outside its range"
              Expect.exists drawn (fun (_, n) -> n = "MissingRole") "a missing role"
              Expect.exists drawn isPrecondition "a precondition breached"
              Expect.exists drawn isJudgement "a judgement made without the exploration the card names"

              for dir in Repo.cardDirs () do
                  Expect.exists
                      (vectorsOf dir)
                      (fun v -> v.Expect.IsEmpty)
                      $"{Path.GetFileName dir} has an admitted vector"
          } ]
