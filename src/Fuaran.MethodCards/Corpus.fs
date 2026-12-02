// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

open Fuaran.Core

/// One validator vector: a call over a data profile, and the refusal names it is expected to draw
/// (none for a call the validator admits).
type Vector =
    { Name: string
      Data: DataProfile
      Call: JVal
      Expect: string list }

/// The corpus (METHOD_CARD.md §14): a card directory holds three authored inputs — `card.json`,
/// `vectors.json` and `run.json` — and the four artefacts the library generates from them, each the
/// canonical text of its value and one newline: `tool.json`, `prompt.json`, `validation.json` and
/// `envelope.json`. The gate regenerates the four and compares them byte for byte.
[<RequireQualifiedAccess>]
module Corpus =

    open Wire

    /// The authored inputs of a card directory.
    let inputs = [ "card.json"; "vectors.json"; "run.json" ]

    /// The generated artefacts of a card directory, in the order the text introduces them.
    let artefacts = [ "tool.json"; "prompt.json"; "validation.json"; "envelope.json" ]

    let decodeVectors (v: JVal) : Vector list Read =
        members "vectors" [ "vectors" ] v
        |> Result.bind (fun m ->
            required "vectors" m "vectors"
            |> Result.bind (
                listOf "vectors.vectors" (fun at x ->
                    members at [ "name"; "data"; "call"; "expect" ] x
                    |> Result.bind (fun vm ->
                        let n = requiredMember at vm "name" asString
                        let d = requiredMember at vm "data" Validator.decodeProfile
                        let c = required at vm "call"
                        let e = required at vm "expect" |> Result.bind (listOf (at + ".expect") asString)

                        match n, d, c, e with
                        | Ok n, Ok d, Ok c, Ok e ->
                            Ok
                                { Name = n
                                  Data = d
                                  Call = c
                                  Expect = e }
                        | _ -> Error(errorsOf n @ errorsOf d @ errorsOf c @ errorsOf e)))
            ))

    /// The validator's verdict on every vector, in the vectors' order.
    let validation (card: Card) (vectors: Vector list) : Result<JVal, Refusal list> =
        CardHash.ofCard card
        |> Result.map (fun hash ->
            let verdict (v: Vector) =
                match Validator.validate card v.Data v.Call with
                | Ok call ->
                    obj
                        [ "vector", Some(JStr v.Name)
                          "admitted", Some(JBool true)
                          "call", Some(Validator.encodeResolved card call)
                          "paramHash", Some(JStr(Validator.paramHash card call)) ]
                | Error refusals ->
                    obj
                        [ "vector", Some(JStr v.Name)
                          "admitted", Some(JBool false)
                          "refusals", Some(JArr(refusals |> List.map Validator.encodeRefusal)) ]

            obj
                [ "family", Some(JStr Specification.Family)
                  "kind", Some(JStr "validation")
                  "card", Some(CardRef.encode card hash)
                  "verdicts", Some(JArr(vectors |> List.map verdict)) ])

    let private readWith (decode: JVal -> 'a Read) (where: string) (text: string) : 'a Read =
        match Wire.read text with
        | Error reason -> Error [ fault where reason ]
        | Ok v -> decode v

    /// The four artefacts of a card directory, from its three inputs' texts: `(file, text)` in the
    /// order of `artefacts`, or every fault met on the way.
    let generate
        (cardText: string)
        (vectorsText: string)
        (runText: string)
        : Result<(string * string) list, Refusal list> =
        let file (name: string) (r: Result<JVal, Refusal list>) =
            r
            |> Result.bind (fun v ->
                match writeFile v with
                | Ok text -> Ok(name, text)
                | Error reason -> Error [ fault name reason ])

        CardCodec.read cardText
        |> Result.bind (fun card ->
            let vectors = readWith decodeVectors "vectors" vectorsText
            let run = readWith ResultEnvelope.decodeRun "run" runText

            let results =
                [ file "tool.json" (ToolDefinition.generate card)
                  file "prompt.json" (PromptFragment.generate card)
                  file "validation.json" (vectors |> Result.bind (validation card))
                  file "envelope.json" (run |> Result.bind (ResultEnvelope.generate card)) ]

            match results |> List.collect errorsOf with
            | [] ->
                Ok(
                    results
                    |> List.choose (fun r ->
                        match r with
                        | Ok x -> Some x
                        | Error _ -> None)
                )
            | faults -> Error(List.distinct faults))
