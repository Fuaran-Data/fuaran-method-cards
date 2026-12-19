// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// Cross-host parity suite compiled by Fable and executed under Node: verifies corpus byte-equality
/// and every validator, rule, codec and result-envelope hardening invariant on JavaScript.
module Fuaran.MethodCards.FableParity.Program

open Fuaran.Core
open Fuaran.MethodCards

#if FABLE_COMPILER
open Fable.Core

[<Import("readFileSync", "node:fs")>]
let private readFileSync (path: string) (encoding: string) : string = jsNative

[<Import("readdirSync", "node:fs")>]
let private readdirSync (path: string) : string[] = jsNative

[<Import("statSync", "node:fs")>]
let private statSync (path: string) : obj = jsNative

[<Emit("$0.isDirectory()")>]
let private isDirectory (stat: obj) : bool = jsNative

[<Import("join", "node:path")>]
let private joinPath (a: string) (b: string) : string = jsNative

let private readText (path: string) =
    (readFileSync path "utf8").Replace("\r\n", "\n")

let private subdirs (dir: string) =
    readdirSync dir
    |> Array.sort
    |> Array.choose (fun name ->
        let full = joinPath dir name

        if isDirectory (statSync full) then
            Some(name, full)
        else
            None)
    |> Array.toList
#else
open System.IO

let private joinPath (a: string) (b: string) = Path.Combine(a, b)

let private readText (path: string) =
    File.ReadAllText(path).Replace("\r\n", "\n")

let private subdirs (dir: string) =
    Directory.GetDirectories dir
    |> Array.sort
    |> Array.map (fun full -> Path.GetFileName full, full)
    |> Array.toList
#endif

let mutable private passed = 0

let private check (label: string) (cond: bool) =
    if not cond then
        failwith ("FAIL: " + label)

    passed <- passed + 1

let private okOrFail (label: string) (r: Result<'a, Refusal list>) =
    match r with
    | Ok x -> x
    | Error faults ->
        let msg =
            faults
            |> List.map (fun f -> f.Name + "@" + f.At + ":" + f.Remedy)
            |> String.concat "; "

        failwith ("FAIL (" + label + "): " + msg)

let private namesOf (faults: Refusal list) = faults |> List.map (fun f -> f.Name)
let private pathsOf (faults: Refusal list) = faults |> List.map (fun f -> f.At)

let private runCorpusParity (corpusDir: string) =
    let dirs = subdirs corpusDir
    check "at least three corpus card fixtures" (dirs.Length >= 3)

    for name, dir in dirs do
        let read f = readText (joinPath dir f)

        let generated =
            Corpus.generate (read "card.json") (read "vectors.json") (read "run.json")
            |> okOrFail ("corpus " + name)

        for artefact, text in generated do
            let committed = read artefact
            check (name + "/" + artefact + " byte-equal") (committed = text)

let private runHardeningParity (corpusDir: string) =
    let kmeansDir = joinPath corpusDir "kmeans"

    let card =
        CardCodec.read (readText (joinPath kmeansDir "card.json"))
        |> okOrFail "kmeans card"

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

    // (a) Check.MinRowsPer 64-bit multiplication prevents 32-bit overflow bypass.
    let unboundedK =
        { card with
            Signature =
                { card.Signature with
                    Parameters =
                        card.Signature.Parameters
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
    | Error faults -> check "MinRowsPer overflow refused" (List.contains "FiveEntitiesPerGroup" (namesOf faults))
    | Ok _ -> check "MinRowsPer overflow refused" false

    // (b) Duplicate column names cannot bypass Check.MinColumns.
    let dupColCall =
        JObj
            [ "seed", JInt 7
              "roles", JObj [ "id", JStr "entity"; "features", JArr [ JStr "item1"; JStr "item1" ] ] ]

    match Validator.validate card profile dupColCall with
    | Error faults -> check "duplicate columns refused by MinColumns" (List.contains "TwoItems" (namesOf faults))
    | Ok _ -> check "duplicate columns refused by MinColumns" false

    // (c) Duplicate JObj keys in arguments and roles are refused.
    let dupArgCall = JObj [ "seed", JInt 7; "seed", JInt 8; "roles", validRoles ]

    match Validator.validate card profile dupArgCall with
    | Error faults -> check "duplicate argument key refused" (List.contains "Malformed" (namesOf faults))
    | Ok _ -> check "duplicate argument key refused" false

    let dupRolesKeyCall =
        JObj [ "seed", JInt 7; "roles", validRoles; "roles", validRoles ]

    match Validator.validate card profile dupRolesKeyCall with
    | Error faults -> check "duplicate roles key refused" (List.contains "Malformed" (namesOf faults))
    | Ok _ -> check "duplicate roles key refused" false

    let dupRoleKeyCall =
        JObj
            [ "seed", JInt 7
              "roles",
              JObj
                  [ "id", JStr "entity"
                    "id", JStr "entity"
                    "features", JArr [ JStr "item1"; JStr "item2" ] ] ]

    match Validator.validate card profile dupRoleKeyCall with
    | Error faults -> check "duplicate role key refused" (List.contains "Malformed" (namesOf faults))
    | Ok _ -> check "duplicate role key refused" false

    // (d) Defaulted parameter cannot bypass Choice.Judgement; parameter = evidence is refused by Rules.
    let defaultedK =
        { card with
            Signature =
                { card.Signature with
                    Parameters =
                        card.Signature.Parameters
                        |> List.map (fun p ->
                            if p.Name = "k" then
                                { p with
                                    Default = Some(DefaultValue.Integer 3) }
                            else
                                p) } }

    let omittedKCall = JObj [ "seed", JInt 7; "roles", validRoles ]

    match Validator.validate defaultedK profile omittedKCall with
    | Error faults ->
        check
            "defaulted parameter triggers Choice.Judgement"
            (List.contains "KChosenWithoutExploration" (namesOf faults))
    | Ok _ -> check "defaulted parameter triggers Choice.Judgement" false

    let sameEvidence =
        { card with
            Applicability =
                { card.Applicability with
                    Choice =
                        match card.Applicability.Choice with
                        | Choice.Judgement(_, _, c) -> Choice.Judgement("exploration", "exploration", c)
                        | other -> other } }

    check
        "Rules refuses parameter = evidence"
        (List.contains "card.applicability.choice.evidence" (pathsOf (Rules.check sameEvidence)))

    // (e) Unclosed '{' cannot bypass figureOutsideSlots and is refused by Rules.
    let unclosedWithFigure =
        { card with
            Interpretation =
                { card.Interpretation with
                    Say = [ "{k} groups; {silhouette above 0.5." ] } }

    check
        "Rules refuses unclosed slot hiding figure"
        (List.contains "card.interpretation.say[0]" (pathsOf (Rules.check unclosedWithFigure)))

    let unclosedNoFigure =
        { card with
            Interpretation =
                { card.Interpretation with
                    Say = [ "{k} groups; {silhouette" ] } }

    check
        "Rules refuses unclosed slot without figure"
        (List.contains "card.interpretation.say[0]" (pathsOf (Rules.check unclosedNoFigure)))

    // (f) Empty string default is refused by CardCodec.decodeParameter.
    let emptyDefaultJson =
        """{"name":"exploration","meaning":"note","type":"string","required":false,"default":""}"""

    let emptyDefaultVal =
        match Wire.read emptyDefaultJson with
        | Ok v -> v
        | Error e -> failwith e

    match CardCodec.decodeParameter "card.signature.parameters[0]" emptyDefaultVal with
    | Error faults -> check "CardCodec refuses empty string default" (namesOf faults = [ "Malformed" ])
    | Ok _ -> check "CardCodec refuses empty string default" false

    // (g) Mismatched ParameterType / DefaultValue kind is refused by Rules.check.
    let mismatchedDefault =
        { card with
            Signature =
                { card.Signature with
                    Parameters =
                        card.Signature.Parameters
                        |> List.map (fun p ->
                            if p.Name = "restarts" then
                                { p with
                                    Default = Some(DefaultValue.String "20") }
                            else
                                p) } }

    check
        "Rules refuses mismatched default kind"
        (List.contains "card.signature.parameters[2].default" (pathsOf (Rules.check mismatchedDefault)))

    // (h) Profile bounds and duplicate run tables/diagnostics are refused.
    let negRows = { profile with Rows = -1 }

    match Validator.decodeProfile "data" (Validator.encodeProfile negRows) with
    | Error faults -> check "decodeProfile refuses negative rows" (List.contains "Malformed" (namesOf faults))
    | Ok _ -> check "decodeProfile refuses negative rows" false

    let badMissing =
        { profile with
            Columns =
                [ { Name = "entity"
                    Level = Level.Nominal
                    MissingPercent = 101 } ] }

    match Validator.decodeProfile "data" (Validator.encodeProfile badMissing) with
    | Error faults -> check "decodeProfile refuses missingPercent > 100" (List.contains "Malformed" (namesOf faults))
    | Ok _ -> check "decodeProfile refuses missingPercent > 100" false

    let dupCols =
        { profile with
            Columns =
                [ { Name = "item1"
                    Level = Level.Numeric
                    MissingPercent = 0 }
                  { Name = "item1"
                    Level = Level.Numeric
                    MissingPercent = 0 } ] }

    match Validator.decodeProfile "data" (Validator.encodeProfile dupCols) with
    | Error faults -> check "decodeProfile refuses duplicate columns" (List.contains "Malformed" (namesOf faults))
    | Ok _ -> check "decodeProfile refuses duplicate columns" false

    let runVal =
        match Wire.read (readText (joinPath kmeansDir "run.json")) with
        | Ok v -> v
        | Error e -> failwith e

    let baseRun = ResultEnvelope.decodeRun runVal |> okOrFail "kmeans run"

    let dupTablesRun =
        { baseRun with
            Tables = baseRun.Tables @ [ baseRun.Tables.Head ] }

    match ResultEnvelope.generate card dupTablesRun with
    | Error faults -> check "ResultEnvelope refuses duplicate tables" (List.contains "EnvelopeInvalid" (namesOf faults))
    | Ok _ -> check "ResultEnvelope refuses duplicate tables" false

    let dupDiagsRun =
        { baseRun with
            Diagnostics = baseRun.Diagnostics @ [ baseRun.Diagnostics.Head ] }

    match ResultEnvelope.generate card dupDiagsRun with
    | Error faults ->
        check "ResultEnvelope refuses duplicate diagnostics" (List.contains "EnvelopeInvalid" (namesOf faults))
    | Ok _ -> check "ResultEnvelope refuses duplicate diagnostics" false

    // (i) EpistemicRung lattice ordering, fail-safe Observation default, codec/hash/envelope parity under Fable.
    check
        "unannotated card defaults fail-safe to Observation"
        (card.Interpretation.EpistemicRung = None
         && EpistemicRung.ofCard card = EpistemicRung.Observation)

    check
        "Association never authorizes Causal"
        (not (EpistemicRung.allows EpistemicRung.Causal EpistemicRung.Association))

    check
        "meet of Association and Causal is Association"
        (EpistemicRung.meet EpistemicRung.Association EpistemicRung.Causal = EpistemicRung.Association)

    let baseCardHash = CardHash.ofCard card |> okOrFail "base card hash"

    for idx, rung in List.indexed EpistemicRung.all do
        check "EpistemicRung rank matches order" (EpistemicRung.rank rung = idx)

        check "EpistemicRung wire round-trips" (EpistemicRung.tryParse (EpistemicRung.toWire rung) = Some rung)

        let annotated =
            { card with
                Interpretation =
                    { card.Interpretation with
                        EpistemicRung = Some rung } }

        let encoded = CardCodec.write annotated
        let decoded = CardCodec.read encoded |> okOrFail "annotated card decode"
        check "annotated card round-trips on Fable" (decoded = annotated)
        let movedHash = CardHash.ofCard annotated |> okOrFail "annotated card hash"
        check "declaring epistemicRung moves CardHash on Fable" (movedHash <> baseCardHash)
        let env = ResultEnvelope.generate annotated baseRun |> okOrFail "annotated envelope"

        let carriesRung =
            match env with
            | JObj ms ->
                match ms |> List.tryFind (fun (k, _) -> k = "interpretation") with
                | Some(_, JObj ims) -> List.contains ("epistemicRung", JStr(EpistemicRung.toWire rung)) ims
                | _ -> false
            | _ -> false

        check "ResultEnvelope carries declared epistemicRung on Fable" carriesRung

    let badRungJson =
        (CardCodec.write card).Replace("\"neverSay\":", "\"epistemicRung\":\"speculative\",\"neverSay\":")

    match CardCodec.read badRungJson with
    | Error faults -> check "CardCodec refuses unknown epistemicRung on Fable" (namesOf faults = [ "Malformed" ])
    | Ok _ -> check "CardCodec refuses unknown epistemicRung on Fable" false

[<EntryPoint>]
let main _ =
    runCorpusParity "card-fixtures"
    runHardeningParity "card-fixtures"
    printfn "fable-parity: %d check(s) passed" passed
    0
