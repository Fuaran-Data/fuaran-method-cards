// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

open Fuaran.Core

/// A card's wire form (METHOD_CARD.md §2–§11): written member by member in the order the text
/// declares, an absent optional member and an empty optional list left out, and read strictly — an
/// unknown member, a missing required one or a value of the wrong kind is refused with its path. An
/// object with an unknown member is refused before its members are read; otherwise every fault of
/// every member is reported.
[<RequireQualifiedAccess>]
module CardCodec =

    open Wire

    let private ok (r: 'a Read) =
        match r with
        | Ok x -> x
        | Error _ -> failwith "read after a fault"

    let private gather (faults: Refusal list list) = List.concat faults

    // ─── spellings ─────────────────────────────────────────────────────────────────────────────

    let bindings = [ "kernel", Binding.Kernel; "routine", Binding.Routine ]

    let determinisms =
        [ "Pinned", Determinism.Pinned
          "SeededReplayable", Determinism.SeededReplayable
          "HostRounded", Determinism.HostRounded ]

    let exactnesses =
        [ "Pinned", Exactness.Pinned; "HostRounded", Exactness.HostRounded ]

    let roles =
        [ "features", Role.Features
          "weight", Role.Weight
          "group", Role.Group
          "id", Role.Id
          "wave", Role.Wave ]

    let levels =
        [ "numeric", Level.Numeric
          "ordinal", Level.Ordinal
          "nominal", Level.Nominal
          "binary", Level.Binary ]

    let epistemicRungs =
        [ "observation", EpistemicRung.Observation
          "comparison", EpistemicRung.Comparison
          "association", EpistemicRung.Association
          "quasiExperimental", EpistemicRung.QuasiExperimental
          "causal", EpistemicRung.Causal ]

    let roleName (r: Role) = spell roles r
    let levelName (l: Level) = spell levels l

    // ─── writing ───────────────────────────────────────────────────────────────────────────────

    let private nonEmpty (xs: 'a list) (f: 'a list -> JVal) =
        if List.isEmpty xs then None else Some(f xs)

    let encodeCheck (c: Check) : JVal =
        match c with
        | Check.MinRows rows -> obj [ "kind", Some(str "minRows"); "rows", Some(JInt rows) ]
        | Check.MinRowsPer(parameter, factor) ->
            obj
                [ "kind", Some(str "minRowsPer")
                  "parameter", Some(str parameter)
                  "factor", Some(JInt factor) ]
        | Check.MinColumns(role, columns) ->
            obj
                [ "kind", Some(str "minColumns")
                  "role", Some(str (roleName role))
                  "columns", Some(JInt columns) ]
        | Check.MaxMissingPercent(role, percent) ->
            obj
                [ "kind", Some(str "maxMissingPercent")
                  "role", Some(str (roleName role))
                  "percent", Some(JInt percent) ]

    let encodeCondition (c: Condition) : JVal =
        obj
            [ "name", Some(str c.Name)
              "statement", Some(str c.Statement)
              "remedy", Some(str c.Remedy)
              "check", c.Check |> Option.map encodeCheck ]

    let encodeIdentity (i: Identity) : JVal =
        obj
            [ "id", Some(str i.Id)
              "version", Some(str i.Version)
              "definitionHash", Some(str i.DefinitionHash)
              "binding", Some(str (spell bindings i.Binding))
              "package", Some(str i.Package)
              "determinism", Some(str (spell determinisms i.Determinism))
              "exactness", i.Exactness |> Option.map (spell exactnesses >> str) ]

    let encodeMeaning (m: Meaning) : JVal =
        obj
            [ "summary", Some(str m.Summary)
              "answers", Some(str m.Answers)
              "assumes", Some(strs m.Assumes) ]

    let encodeChoice (c: Choice) : JVal =
        match c with
        | Choice.Mechanical -> obj [ "kind", Some(str "Mechanical") ]
        | Choice.Judgement(parameter, evidence, condition) ->
            obj
                [ "kind", Some(str "Judgement")
                  "parameter", Some(str parameter)
                  "evidence", Some(str evidence)
                  "name", Some(str condition.Name)
                  "statement", Some(str condition.Statement)
                  "remedy", Some(str condition.Remedy) ]

    let encodeApplicability (a: Applicability) : JVal =
        obj
            [ "preconditions", Some(JArr(a.Preconditions |> List.map encodeCondition))
              "doesNotApply", Some(strs a.DoesNotApply)
              "alternatives",
              Some(
                  JArr(
                      a.Alternatives
                      |> List.map (fun x -> obj [ "method", Some(str x.Method); "preferWhen", Some(str x.PreferWhen) ])
                  )
              )
              "choice", Some(encodeChoice a.Choice) ]

    let encodeDefault (d: DefaultValue) : JVal =
        match d with
        | DefaultValue.Integer i -> JInt i
        | DefaultValue.Number f -> JFloat f
        | DefaultValue.Boolean b -> JBool b
        | DefaultValue.String s -> JStr s

    let typeName (t: ParameterType) =
        match t with
        | ParameterType.Integer _ -> "integer"
        | ParameterType.Number _ -> "number"
        | ParameterType.Boolean -> "boolean"
        | ParameterType.String _ -> "string"

    let encodeParameter (p: Parameter) : JVal =
        let minimum, maximum, admissible =
            match p.Type with
            | ParameterType.Integer(lo, hi) -> lo |> Option.map JInt, hi |> Option.map JInt, None
            | ParameterType.Number(lo, hi) -> lo |> Option.map JFloat, hi |> Option.map JFloat, None
            | ParameterType.Boolean -> None, None, None
            | ParameterType.String xs -> None, None, nonEmpty xs strs

        obj
            [ "name", Some(str p.Name)
              "meaning", Some(str p.Meaning)
              "type", Some(str (typeName p.Type))
              "minimum", minimum
              "maximum", maximum
              "admissible", admissible
              "required", Some(JBool p.Required)
              "default", p.Default |> Option.map encodeDefault ]

    let encodeRole (r: RoleSpec) : JVal =
        obj
            [ "role", Some(str (roleName r.Role))
              "meaning", Some(str r.Meaning)
              "required", Some(JBool r.Required)
              "many", Some(JBool r.Many)
              "levels", nonEmpty r.Levels (List.map (levelName >> str) >> JArr) ]

    let encodeSignature (s: Signature) : JVal =
        obj
            [ "toolName", Some(str s.ToolName)
              "parameters", Some(JArr(s.Parameters |> List.map encodeParameter))
              "roles", Some(JArr(s.Roles |> List.map encodeRole))
              "seed", s.Seed |> Option.map str
              "refusals", Some(JArr(s.Refusals |> List.map encodeCondition)) ]

    let encodeBand (b: Band) : JVal =
        obj
            [ "atLeast", Some(JFloat b.AtLeast)
              "reads", Some(str b.Reads)
              "healthy", Some(JBool b.Healthy) ]

    let encodeOutputs (o: Outputs) : JVal =
        obj
            [ "tables",
              Some(
                  JArr(
                      o.Tables
                      |> List.map (fun t ->
                          obj
                              [ "name", Some(str t.Name)
                                "meaning", Some(str t.Meaning)
                                "columns",
                                Some(
                                    JArr(
                                        t.Columns
                                        |> List.map (fun c ->
                                            obj [ "name", Some(str c.Name); "meaning", Some(str c.Meaning) ])
                                    )
                                ) ])
                  )
              )
              "diagnostics",
              Some(
                  JArr(
                      o.Diagnostics
                      |> List.map (fun d ->
                          obj
                              [ "name", Some(str d.Name)
                                "meaning", Some(str d.Meaning)
                                "healthy", Some(str d.Healthy)
                                "bands", nonEmpty d.Bands (List.map encodeBand >> JArr) ])
                  )
              )
              "warnings", Some(strs o.Warnings) ]

    let encodeInterpretation (i: Interpretation) : JVal =
        obj
            [ "rules", Some(strs i.Rules)
              "say", Some(strs i.Say)
              "neverSay", Some(strs i.NeverSay)
              "epistemicRung", i.EpistemicRung |> Option.map (spell epistemicRungs >> str) ]

    let encodePresentation (p: Presentation) : JVal =
        obj [ "blocks", Some(strs p.Blocks); "baseCard", p.BaseCard |> Option.map str ]

    let encodeExample (e: Example) : JVal =
        obj
            [ "title", Some(str e.Title)
              "call", Some e.Call
              "result", Some(str e.Result)
              "explanation", Some(str e.Explanation) ]

    /// The card's wire value: the family, then the eight parts in the text's order.
    let encode (c: Card) : JVal =
        obj
            [ "family", Some(str Specification.Family)
              "identity", Some(encodeIdentity c.Identity)
              "meaning", Some(encodeMeaning c.Meaning)
              "applicability", Some(encodeApplicability c.Applicability)
              "signature", Some(encodeSignature c.Signature)
              "outputs", Some(encodeOutputs c.Outputs)
              "interpretation", Some(encodeInterpretation c.Interpretation)
              "presentation", Some(encodePresentation c.Presentation)
              "examples", Some(JArr(c.Examples |> List.map encodeExample)) ]

    // ─── reading ───────────────────────────────────────────────────────────────────────────────

    let private strings at m name = listMember at m name asString

    let decodeCheck (at: string) (v: JVal) : Check Read =
        members at [ "kind"; "rows"; "parameter"; "factor"; "role"; "columns"; "percent" ] v
        |> Result.bind (fun m ->
            let allowedFor =
                function
                | "minRows" -> [ "kind"; "rows" ]
                | "minRowsPer" -> [ "kind"; "parameter"; "factor" ]
                | "minColumns" -> [ "kind"; "role"; "columns" ]
                | _ -> [ "kind"; "role"; "percent" ]

            requiredMember at m "kind" asString
            |> Result.bind (fun k ->
                members at (allowedFor k) v
                |> Result.bind (fun _ ->
                    match k with
                    | "minRows" -> requiredMember at m "rows" asInt |> Result.map Check.MinRows
                    | "minRowsPer" ->
                        let p = requiredMember at m "parameter" asString
                        let f = requiredMember at m "factor" asInt

                        match gather [ errorsOf p; errorsOf f ] with
                        | [] -> Ok(Check.MinRowsPer(ok p, ok f))
                        | fs -> Error fs
                    | "minColumns"
                    | "maxMissingPercent" ->
                        let r = requiredMember at m "role" (fun a -> closed a roles)

                        let n =
                            requiredMember at m (if k = "minColumns" then "columns" else "percent") asInt

                        match gather [ errorsOf r; errorsOf n ] with
                        | [] when k = "minColumns" -> Ok(Check.MinColumns(ok r, ok n))
                        | [] -> Ok(Check.MaxMissingPercent(ok r, ok n))
                        | fs -> Error fs
                    | other ->
                        Error
                            [ fault
                                  (at + ".kind")
                                  ("'"
                                   + other
                                   + "' is not one of minRows, minRowsPer, minColumns, maxMissingPercent") ])))

    let decodeCondition (at: string) (v: JVal) : Condition Read =
        members at [ "name"; "statement"; "remedy"; "check" ] v
        |> Result.bind (fun m ->
            let n = requiredMember at m "name" asString
            let s = requiredMember at m "statement" asString
            let r = requiredMember at m "remedy" asString
            let c = optionMember at m "check" decodeCheck

            match gather [ errorsOf n; errorsOf s; errorsOf r; errorsOf c ] with
            | [] ->
                Ok
                    { Name = ok n
                      Statement = ok s
                      Remedy = ok r
                      Check = ok c }
            | fs -> Error fs)

    let decodeIdentity (at: string) (v: JVal) : Identity Read =
        members
            at
            [ "id"
              "version"
              "definitionHash"
              "binding"
              "package"
              "determinism"
              "exactness" ]
            v
        |> Result.bind (fun m ->
            let id = requiredMember at m "id" asString
            let version = requiredMember at m "version" asString
            let hash = requiredMember at m "definitionHash" asString
            let binding = requiredMember at m "binding" (fun a -> closed a bindings)
            let package = requiredMember at m "package" asString
            let det = requiredMember at m "determinism" (fun a -> closed a determinisms)
            let ex = optionMember at m "exactness" (fun a -> closed a exactnesses)

            match
                gather
                    [ errorsOf id
                      errorsOf version
                      errorsOf hash
                      errorsOf binding
                      errorsOf package
                      errorsOf det
                      errorsOf ex ]
            with
            | [] ->
                Ok
                    { Id = ok id
                      Version = ok version
                      DefinitionHash = ok hash
                      Binding = ok binding
                      Package = ok package
                      Determinism = ok det
                      Exactness = ok ex }
            | fs -> Error fs)

    let decodeMeaning (at: string) (v: JVal) : Meaning Read =
        members at [ "summary"; "answers"; "assumes" ] v
        |> Result.bind (fun m ->
            let s = requiredMember at m "summary" asString
            let a = requiredMember at m "answers" asString
            let x = required at m "assumes" |> Result.bind (listOf (at + ".assumes") asString)

            match gather [ errorsOf s; errorsOf a; errorsOf x ] with
            | [] ->
                Ok
                    { Summary = ok s
                      Answers = ok a
                      Assumes = ok x }
            | fs -> Error fs)

    let decodeChoice (at: string) (v: JVal) : Choice Read =
        members at [ "kind"; "parameter"; "evidence"; "name"; "statement"; "remedy" ] v
        |> Result.bind (fun m ->
            requiredMember at m "kind" (fun a -> closed a [ "Mechanical", false; "Judgement", true ])
            |> Result.bind (fun judgement ->
                if not judgement then
                    members at [ "kind" ] v |> Result.map (fun _ -> Choice.Mechanical)
                else
                    let p = requiredMember at m "parameter" asString
                    let e = requiredMember at m "evidence" asString
                    let n = requiredMember at m "name" asString
                    let s = requiredMember at m "statement" asString
                    let r = requiredMember at m "remedy" asString

                    match gather [ errorsOf p; errorsOf e; errorsOf n; errorsOf s; errorsOf r ] with
                    | [] ->
                        Ok(
                            Choice.Judgement(
                                ok p,
                                ok e,
                                { Name = ok n
                                  Statement = ok s
                                  Remedy = ok r
                                  Check = None }
                            )
                        )
                    | fs -> Error fs))

    let decodeAlternative (at: string) (v: JVal) : Alternative Read =
        members at [ "method"; "preferWhen" ] v
        |> Result.bind (fun m ->
            let x = requiredMember at m "method" asString
            let w = requiredMember at m "preferWhen" asString

            match gather [ errorsOf x; errorsOf w ] with
            | [] -> Ok { Method = ok x; PreferWhen = ok w }
            | fs -> Error fs)

    let decodeApplicability (at: string) (v: JVal) : Applicability Read =
        members at [ "preconditions"; "doesNotApply"; "alternatives"; "choice" ] v
        |> Result.bind (fun m ->
            let p =
                required at m "preconditions"
                |> Result.bind (listOf (at + ".preconditions") decodeCondition)

            let d =
                required at m "doesNotApply"
                |> Result.bind (listOf (at + ".doesNotApply") asString)

            let a =
                required at m "alternatives"
                |> Result.bind (listOf (at + ".alternatives") decodeAlternative)

            let c = requiredMember at m "choice" decodeChoice

            match gather [ errorsOf p; errorsOf d; errorsOf a; errorsOf c ] with
            | [] ->
                Ok
                    { Preconditions = ok p
                      DoesNotApply = ok d
                      Alternatives = ok a
                      Choice = ok c }
            | fs -> Error fs)

    let decodeParameter (at: string) (v: JVal) : Parameter Read =
        members
            at
            [ "name"
              "meaning"
              "type"
              "minimum"
              "maximum"
              "admissible"
              "required"
              "default" ]
            v
        |> Result.bind (fun m ->
            let n = requiredMember at m "name" asString
            let meaning = requiredMember at m "meaning" asString
            let req = requiredMember at m "required" asBool

            let typ =
                requiredMember at m "type" asString
                |> Result.bind (fun t ->
                    let notFor (names: string list) =
                        names
                        |> List.filter (fun k -> Map.containsKey k m)
                        |> List.map (fun k -> fault (at + "." + k) ("'" + k + "' does not apply to a " + t))

                    match t with
                    | "integer" ->
                        match notFor [ "admissible" ] with
                        | [] ->
                            let lo = optionMember at m "minimum" asInt
                            let hi = optionMember at m "maximum" asInt

                            match gather [ errorsOf lo; errorsOf hi ] with
                            | [] -> Ok(ParameterType.Integer(ok lo, ok hi))
                            | fs -> Error fs
                        | fs -> Error fs
                    | "number" ->
                        match notFor [ "admissible" ] with
                        | [] ->
                            let lo = optionMember at m "minimum" asFloat
                            let hi = optionMember at m "maximum" asFloat

                            match gather [ errorsOf lo; errorsOf hi ] with
                            | [] -> Ok(ParameterType.Number(ok lo, ok hi))
                            | fs -> Error fs
                        | fs -> Error fs
                    | "boolean" ->
                        match notFor [ "minimum"; "maximum"; "admissible" ] with
                        | [] -> Ok ParameterType.Boolean
                        | fs -> Error fs
                    | "string" ->
                        match notFor [ "minimum"; "maximum" ] with
                        | [] -> listMember at m "admissible" asString |> Result.map ParameterType.String
                        | fs -> Error fs
                    | other ->
                        Error
                            [ fault (at + ".type") ("'" + other + "' is not one of integer, number, boolean, string") ])

            let def =
                match typ with
                | Error _ -> Ok None
                | Ok t ->
                    optionMember at m "default" (fun a d ->
                        match t, d with
                        | ParameterType.Integer _, JInt i -> Ok(DefaultValue.Integer i)
                        | ParameterType.Number _, (JInt _ | JFloat _) -> asFloat a d |> Result.map DefaultValue.Number
                        | ParameterType.Boolean, JBool b -> Ok(DefaultValue.Boolean b)
                        | ParameterType.String _, JStr _ -> asString a d |> Result.map DefaultValue.String
                        | _ -> Error [ fault a ("the default is not a " + typeName t) ])

            match gather [ errorsOf n; errorsOf meaning; errorsOf req; errorsOf typ; errorsOf def ] with
            | [] ->
                Ok
                    { Name = ok n
                      Meaning = ok meaning
                      Type = ok typ
                      Required = ok req
                      Default = ok def }
            | fs -> Error fs)

    let decodeRole (at: string) (v: JVal) : RoleSpec Read =
        members at [ "role"; "meaning"; "required"; "many"; "levels" ] v
        |> Result.bind (fun m ->
            let r = requiredMember at m "role" (fun a -> closed a roles)
            let meaning = requiredMember at m "meaning" asString
            let req = requiredMember at m "required" asBool
            let many = requiredMember at m "many" asBool
            let lv = listMember at m "levels" (fun a -> closed a levels)

            match gather [ errorsOf r; errorsOf meaning; errorsOf req; errorsOf many; errorsOf lv ] with
            | [] ->
                Ok
                    { Role = ok r
                      Meaning = ok meaning
                      Required = ok req
                      Many = ok many
                      Levels = ok lv }
            | fs -> Error fs)

    let decodeSignature (at: string) (v: JVal) : Signature Read =
        members at [ "toolName"; "parameters"; "roles"; "seed"; "refusals" ] v
        |> Result.bind (fun m ->
            let t = requiredMember at m "toolName" asString

            let p =
                required at m "parameters"
                |> Result.bind (listOf (at + ".parameters") decodeParameter)

            let r = required at m "roles" |> Result.bind (listOf (at + ".roles") decodeRole)
            let s = optionMember at m "seed" asString

            let x =
                required at m "refusals"
                |> Result.bind (listOf (at + ".refusals") decodeCondition)

            match gather [ errorsOf t; errorsOf p; errorsOf r; errorsOf s; errorsOf x ] with
            | [] ->
                Ok
                    { ToolName = ok t
                      Parameters = ok p
                      Roles = ok r
                      Seed = ok s
                      Refusals = ok x }
            | fs -> Error fs)

    let private named (at: string) (v: JVal) : Column Read =
        members at [ "name"; "meaning" ] v
        |> Result.bind (fun m ->
            let n = requiredMember at m "name" asString
            let x = requiredMember at m "meaning" asString

            match gather [ errorsOf n; errorsOf x ] with
            | [] -> Ok { Name = ok n; Meaning = ok x }
            | fs -> Error fs)

    let decodeTable (at: string) (v: JVal) : Table Read =
        members at [ "name"; "meaning"; "columns" ] v
        |> Result.bind (fun m ->
            let n = requiredMember at m "name" asString
            let x = requiredMember at m "meaning" asString
            let c = required at m "columns" |> Result.bind (listOf (at + ".columns") named)

            match gather [ errorsOf n; errorsOf x; errorsOf c ] with
            | [] ->
                Ok
                    { Name = ok n
                      Meaning = ok x
                      Columns = ok c }
            | fs -> Error fs)

    let decodeBand (at: string) (v: JVal) : Band Read =
        members at [ "atLeast"; "reads"; "healthy" ] v
        |> Result.bind (fun m ->
            let a = requiredMember at m "atLeast" asFloat
            let r = requiredMember at m "reads" asString
            let h = requiredMember at m "healthy" asBool

            match gather [ errorsOf a; errorsOf r; errorsOf h ] with
            | [] ->
                Ok
                    { AtLeast = ok a
                      Reads = ok r
                      Healthy = ok h }
            | fs -> Error fs)

    let decodeDiagnostic (at: string) (v: JVal) : Diagnostic Read =
        members at [ "name"; "meaning"; "healthy"; "bands" ] v
        |> Result.bind (fun m ->
            let n = requiredMember at m "name" asString
            let x = requiredMember at m "meaning" asString
            let h = requiredMember at m "healthy" asString
            let b = listMember at m "bands" decodeBand

            match gather [ errorsOf n; errorsOf x; errorsOf h; errorsOf b ] with
            | [] ->
                Ok
                    { Name = ok n
                      Meaning = ok x
                      Healthy = ok h
                      Bands = ok b }
            | fs -> Error fs)

    let decodeOutputs (at: string) (v: JVal) : Outputs Read =
        members at [ "tables"; "diagnostics"; "warnings" ] v
        |> Result.bind (fun m ->
            let t = required at m "tables" |> Result.bind (listOf (at + ".tables") decodeTable)

            let d =
                required at m "diagnostics"
                |> Result.bind (listOf (at + ".diagnostics") decodeDiagnostic)

            let w = required at m "warnings" |> Result.bind (listOf (at + ".warnings") asString)

            match gather [ errorsOf t; errorsOf d; errorsOf w ] with
            | [] ->
                Ok
                    { Tables = ok t
                      Diagnostics = ok d
                      Warnings = ok w }
            | fs -> Error fs)

    let decodeInterpretation (at: string) (v: JVal) : Interpretation Read =
        members at [ "rules"; "say"; "neverSay"; "epistemicRung" ] v
        |> Result.bind (fun m ->
            let r = required at m "rules" |> Result.bind (listOf (at + ".rules") asString)
            let s = required at m "say" |> Result.bind (listOf (at + ".say") asString)
            let n = required at m "neverSay" |> Result.bind (listOf (at + ".neverSay") asString)
            let er = optionMember at m "epistemicRung" (fun a -> closed a epistemicRungs)

            match gather [ errorsOf r; errorsOf s; errorsOf n; errorsOf er ] with
            | [] ->
                Ok
                    { Rules = ok r
                      Say = ok s
                      NeverSay = ok n
                      EpistemicRung = ok er }
            | fs -> Error fs)

    let decodePresentation (at: string) (v: JVal) : Presentation Read =
        members at [ "blocks"; "baseCard" ] v
        |> Result.bind (fun m ->
            let b = required at m "blocks" |> Result.bind (listOf (at + ".blocks") asString)
            let c = optionMember at m "baseCard" asString

            match gather [ errorsOf b; errorsOf c ] with
            | [] -> Ok { Blocks = ok b; BaseCard = ok c }
            | fs -> Error fs)

    let decodeExample (at: string) (v: JVal) : Example Read =
        members at [ "title"; "call"; "result"; "explanation" ] v
        |> Result.bind (fun m ->
            let t = requiredMember at m "title" asString

            let c =
                required at m "call"
                |> Result.bind (fun c ->
                    match c with
                    | JObj _ -> Ok c
                    | other -> Error [ fault (at + ".call") ("expected an object, found " + kind other) ])

            let r = requiredMember at m "result" asString
            let e = requiredMember at m "explanation" asString

            match gather [ errorsOf t; errorsOf c; errorsOf r; errorsOf e ] with
            | [] ->
                Ok
                    { Title = ok t
                      Call = ok c
                      Result = ok r
                      Explanation = ok e }
            | fs -> Error fs)

    /// Read a card's wire value, every fault with its path.
    let decode (v: JVal) : Card Read =
        let at = "card"

        members
            at
            [ "family"
              "identity"
              "meaning"
              "applicability"
              "signature"
              "outputs"
              "interpretation"
              "presentation"
              "examples" ]
            v
        |> Result.bind (fun m ->
            let family =
                requiredMember at m "family" asString
                |> Result.bind (fun f ->
                    if f = Specification.Family then
                        Ok f
                    else
                        Error [ fault (at + ".family") ("'" + f + "' is not " + Specification.Family) ])

            let i = requiredMember at m "identity" decodeIdentity
            let me = requiredMember at m "meaning" decodeMeaning
            let a = requiredMember at m "applicability" decodeApplicability
            let s = requiredMember at m "signature" decodeSignature
            let o = requiredMember at m "outputs" decodeOutputs
            let ip = requiredMember at m "interpretation" decodeInterpretation
            let p = requiredMember at m "presentation" decodePresentation

            let e =
                required at m "examples"
                |> Result.bind (listOf (at + ".examples") decodeExample)

            match
                gather
                    [ errorsOf family
                      errorsOf i
                      errorsOf me
                      errorsOf a
                      errorsOf s
                      errorsOf o
                      errorsOf ip
                      errorsOf p
                      errorsOf e ]
            with
            | [] ->
                Ok
                    { Identity = ok i
                      Meaning = ok me
                      Applicability = ok a
                      Signature = ok s
                      Outputs = ok o
                      Interpretation = ok ip
                      Presentation = ok p
                      Examples = ok e }
            | fs -> Error fs)

    /// Read a card from JSON text.
    let read (text: string) : Card Read =
        match Wire.read text with
        | Error reason -> Error [ fault "card" reason ]
        | Ok v -> decode v

    /// A card's canonical text, as a file holds it.
    let write (c: Card) : string =
        match Wire.writeFile (encode c) with
        | Ok text -> text
        | Error reason -> failwith ("a card has no canonical text: " + reason)
