// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

open Fuaran.Core

/// One result table a run produced: every row's cells in the card's column order.
type RunTable =
    {
        Name: string
        /// `fact`, or the name of the quantity kind the host records the table's values as.
        Kind: string
        Rows: JVal list list
    }

/// One diagnostic value a run produced.
type RunDiagnostic =
    {
        Name: string
        /// `fact`, or the name of the quantity kind the host records the value as.
        Kind: string
        Value: float
    }

/// What a host hands the envelope generator after running a method (METHOD_CARD.md §13.4): the call
/// as it was made, the profile of the data it read, the data's vintage, and the numbers.
type Run =
    {
        Call: JVal
        Data: DataProfile
        /// The content address of the data the method read: `<algorithm>:<hex>`.
        Vintage: string
        Tables: RunTable list
        Diagnostics: RunDiagnostic list
        Warnings: string list
    }

/// Generator 4 (METHOD_CARD.md §13.4): the result envelope. Every output in it carries one method —
/// the card's identity, the parameter hash and the data's vintage — and arrives with the card's
/// diagnostics read against their bands and the card's interpretation rules attached. The numbers are
/// in the envelope and nowhere else: the rules and templates carry slots, never figures.
[<RequireQualifiedAccess>]
module ResultEnvelope =

    open Wire

    let private invalid (at: string) (reason: string) : Refusal =
        { Name = "EnvelopeInvalid"
          Remedy = reason
          At = at }

    /// The output kind every value takes unless the run names another.
    [<Literal>]
    let FactKind = "fact"

    let private isKind (s: string) = s = FactKind || Rules.isArgumentName s

    // ─── the run's wire ────────────────────────────────────────────────────────────────────────

    let decodeRun (v: JVal) : Run Read =
        let at = "run"

        members at [ "call"; "data"; "vintage"; "tables"; "diagnostics"; "warnings" ] v
        |> Result.bind (fun m ->
            let call = required at m "call"
            let data = requiredMember at m "data" Validator.decodeProfile
            let vintage = requiredMember at m "vintage" asString

            let kindOf a mm =
                optionMember a mm "kind" asString |> Result.map (Option.defaultValue FactKind)

            let table (a: string) (t: JVal) =
                members a [ "name"; "kind"; "rows" ] t
                |> Result.bind (fun tm ->
                    let n = requiredMember a tm "name" asString
                    let k = kindOf a tm
                    let rows = required a tm "rows" |> Result.bind (listOf (a + ".rows") asList)

                    match n, k, rows with
                    | Ok n, Ok k, Ok rows -> Ok { Name = n; Kind = k; Rows = rows }
                    | _ -> Error(errorsOf n @ errorsOf k @ errorsOf rows))

            let diagnostic (a: string) (d: JVal) =
                members a [ "name"; "kind"; "value" ] d
                |> Result.bind (fun dm ->
                    let n = requiredMember a dm "name" asString
                    let k = kindOf a dm
                    let x = requiredMember a dm "value" asFloat

                    match n, k, x with
                    | Ok n, Ok k, Ok x -> Ok { Name = n; Kind = k; Value = x }
                    | _ -> Error(errorsOf n @ errorsOf k @ errorsOf x))

            let tables = required at m "tables" |> Result.bind (listOf (at + ".tables") table)

            let diagnostics =
                required at m "diagnostics"
                |> Result.bind (listOf (at + ".diagnostics") diagnostic)

            let warnings =
                required at m "warnings" |> Result.bind (listOf (at + ".warnings") asString)

            match call, data, vintage, tables, diagnostics, warnings with
            | Ok c, Ok d, Ok v, Ok t, Ok x, Ok w ->
                Ok
                    { Call = c
                      Data = d
                      Vintage = v
                      Tables = t
                      Diagnostics = x
                      Warnings = w }
            | _ ->
                Error(
                    errorsOf call
                    @ errorsOf data
                    @ errorsOf vintage
                    @ errorsOf tables
                    @ errorsOf diagnostics
                    @ errorsOf warnings
                ))

    // ─── the Fact projection ───────────────────────────────────────────────────────────────────

    /// The method field of a Fact the envelope's outputs are asserted as: computed by the card's
    /// method id, at the card's version, with the parameter hash.
    let factMethod (card: Card) (paramHash: string) : Fuaran.Facts.MethodRef =
        Fuaran.Facts.MethodRef.Computed(card.Identity.Id, card.Identity.Version, paramHash)

    /// The evidence of such a Fact: the data's vintage is its one input.
    let factEvidence (vintage: string) : Fuaran.Facts.Evidence =
        { ResultRef = None
          InputHashes = [ vintage ]
          TriggerRef = None }

    /// A Fact's method field in the Fact wire's spelling.
    let encodeFactMethod (m: Fuaran.Facts.MethodRef) : JVal =
        match m with
        | Fuaran.Facts.MethodRef.Computed(operation, version, paramHash) ->
            obj
                [ "kind", Some(JStr "computed")
                  "operation", Some(JStr operation)
                  "version", Some(JStr version)
                  "paramHash", Some(JStr paramHash) ]
        | Fuaran.Facts.MethodRef.HumanAsserted principal ->
            obj [ "kind", Some(JStr "humanAsserted"); "principal", Some(JStr principal) ]
        | Fuaran.Facts.MethodRef.Imported certificate ->
            obj [ "kind", Some(JStr "imported"); "certificate", Some(JStr certificate) ]

    // ─── the envelope ──────────────────────────────────────────────────────────────────────────

    let private finite (f: float) =
        not (System.Double.IsNaN f || System.Double.IsInfinity f)

    let private isCell (v: JVal) =
        match v with
        | JStr _
        | JInt _
        | JBool _ -> true
        | JFloat f -> finite f
        | JArr _
        | JObj _ -> false

    let private checkRun (card: Card) (run: Run) : Refusal list =
        let o = card.Outputs

        [ if not (Fuaran.Facts.InputHash.isContentHash run.Vintage) then
              yield
                  invalid
                      "run.vintage"
                      "a vintage is a content hash: '<algorithm>:<hex>', at least 32 lower-case hex digits"
          for n, t in List.indexed run.Tables do
              let at = "run.tables[" + string n + "]"

              if not (isKind t.Kind) then
                  yield invalid (at + ".kind") ("'" + t.Kind + "' is not 'fact' or a quantity kind name")

              match o.Tables |> List.tryFind (fun x -> x.Name = t.Name) with
              | None -> yield invalid (at + ".name") ("the card declares no table '" + t.Name + "'")
              | Some declared ->
                  for r, row in List.indexed t.Rows do
                      if row.Length <> declared.Columns.Length then
                          yield
                              invalid
                                  (at + ".rows[" + string r + "]")
                                  ("a row of '" + t.Name + "' has " + string declared.Columns.Length + " cells")
                      elif not (List.forall isCell row) then
                          yield
                              invalid
                                  (at + ".rows[" + string r + "]")
                                  "a cell is a string, an integer, a finite number or a boolean"
          for n, d in List.indexed run.Diagnostics do
              let at = "run.diagnostics[" + string n + "]"

              if not (isKind d.Kind) then
                  yield invalid (at + ".kind") ("'" + d.Kind + "' is not 'fact' or a quantity kind name")

              if not (o.Diagnostics |> List.exists (fun x -> x.Name = d.Name)) then
                  yield invalid (at + ".name") ("the card declares no diagnostic '" + d.Name + "'")

              if not (finite d.Value) then
                  yield invalid (at + ".value") "a diagnostic's value is a finite number"
          yield!
              run.Tables
              |> List.countBy (fun t -> t.Name)
              |> List.filter (fun (_, n) -> n > 1)
              |> List.map (fun (name, _) -> invalid "run.tables" ("table '" + name + "' appears more than once"))
          yield!
              run.Diagnostics
              |> List.countBy (fun d -> d.Name)
              |> List.filter (fun (_, n) -> n > 1)
              |> List.map (fun (name, _) ->
                  invalid "run.diagnostics" ("diagnostic '" + name + "' appears more than once"))
          for n, w in List.indexed run.Warnings do
              if not (List.contains w o.Warnings) then
                  yield invalid ("run.warnings[" + string n + "]") "the card declares no such warning" ]

    /// The band a diagnostic's value falls in: the first, highest bound first, it reaches.
    let band (d: Diagnostic) (value: float) : Band option =
        d.Bands |> List.tryFind (fun b -> value >= b.AtLeast)

    /// The result envelope of a run of a well-formed card.
    let generate (card: Card) (run: Run) : Result<JVal, Refusal list> =
        CardHash.ofCard card
        |> Result.bind (fun hash ->
            Validator.validate card run.Data run.Call
            |> Result.bind (fun call ->
                match checkRun card run with
                | _ :: _ as faults -> Error faults
                | [] ->
                    let paramHash = Validator.paramHash card call
                    let i = card.Interpretation

                    let tables =
                        run.Tables
                        |> List.map (fun t ->
                            let declared = card.Outputs.Tables |> List.find (fun x -> x.Name = t.Name)

                            obj
                                [ "name", Some(JStr t.Name)
                                  "kind", Some(JStr t.Kind)
                                  "columns", Some(strs (declared.Columns |> List.map (fun c -> c.Name)))
                                  "rows", Some(JArr(t.Rows |> List.map JArr)) ])

                    let diagnostics =
                        run.Diagnostics
                        |> List.map (fun d ->
                            let declared = card.Outputs.Diagnostics |> List.find (fun x -> x.Name = d.Name)
                            let b = band declared d.Value

                            obj
                                [ "name", Some(JStr d.Name)
                                  "kind", Some(JStr d.Kind)
                                  "value", Some(JFloat d.Value)
                                  "healthy", Some(JStr declared.Healthy)
                                  "reads", b |> Option.map (fun b -> JStr b.Reads)
                                  "withinHealthy", b |> Option.map (fun b -> JBool b.Healthy) ])

                    Ok(
                        obj
                            [ "family", Some(JStr Specification.Family)
                              "kind", Some(JStr "resultEnvelope")
                              "card", Some(CardRef.encode card hash)
                              "method",
                              Some(
                                  obj
                                      [ "operation", Some(JStr card.Identity.Id)
                                        "version", Some(JStr card.Identity.Version)
                                        "card", Some(JStr hash)
                                        "paramHash", Some(JStr paramHash)
                                        "vintage", Some(JStr run.Vintage)
                                        "fact",
                                        Some(
                                            obj
                                                [ "method", Some(encodeFactMethod (factMethod card paramHash))
                                                  "inputHashes", Some(strs (factEvidence run.Vintage).InputHashes) ]
                                        ) ]
                              )
                              "determinism", Some(JStr(spell CardCodec.determinisms card.Identity.Determinism))
                              "call", Some(Validator.encodeResolved card call)
                              "tables", Some(JArr tables)
                              "diagnostics", Some(JArr diagnostics)
                              "warnings", Some(strs run.Warnings)
                              "interpretation",
                              Some(
                                  obj
                                      [ "rules", Some(strs i.Rules)
                                        "say", Some(strs i.Say)
                                        "neverSay", Some(strs i.NeverSay)
                                        "epistemicRung",
                                        i.EpistemicRung |> Option.map (spell CardCodec.epistemicRungs >> JStr) ]
                              ) ]
                    )))
