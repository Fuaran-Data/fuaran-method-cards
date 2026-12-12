// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

open Fuaran.Core

/// One column of the data a call reads, as the host profiles it (METHOD_CARD.md §6.4).
type ColumnProfile =
    {
        Name: string
        Level: Level
        /// The share of rows with no value, as a whole percentage, 0 to 100.
        MissingPercent: int
    }

/// What the host knows of the data a call reads, before the method runs: the validator reads this
/// and never the data itself.
type DataProfile =
    { Rows: int
      Columns: ColumnProfile list }

/// A call the validator admitted: every argument in the signature's order (defaults filled, an
/// omitted optional argument with no default left out), and the columns bound to each role.
type ResolvedCall =
    { Arguments: (string * JVal) list
      Roles: (Role * string list) list }

/// Generator 3 (METHOD_CARD.md §13.3): the validator. It refuses a call outside the signature's
/// ranges, the data contract or the applicability preconditions, each by name, and reports every
/// refusal at once so a caller repairs the whole call in one turn.
[<RequireQualifiedAccess>]
module Validator =

    open Wire

    let private refuse name remedy at : Refusal =
        { Name = name
          Remedy = remedy
          At = at }

    // ─── the data profile's wire ───────────────────────────────────────────────────────────────

    let encodeProfile (p: DataProfile) : JVal =
        obj
            [ "rows", Some(JInt p.Rows)
              "columns",
              Some(
                  JArr(
                      p.Columns
                      |> List.map (fun c ->
                          obj
                              [ "name", Some(JStr c.Name)
                                "level", Some(JStr(CardCodec.levelName c.Level))
                                "missingPercent", Some(JInt c.MissingPercent) ])
                  )
              ) ]

    let private checkProfile (at: string) (p: DataProfile) : Refusal list =
        [ if p.Rows < 0 then
              yield fault (at + ".rows") "row count must be non-negative"
          for i, c in List.indexed p.Columns do
              let cat = at + ".columns[" + string i + "]"

              if c.Name.Length = 0 then
                  yield fault (cat + ".name") "expected a non-empty string"

              if c.MissingPercent < 0 || c.MissingPercent > 100 then
                  yield fault (cat + ".missingPercent") "missingPercent must be between 0 and 100"
          yield!
              p.Columns
              |> List.countBy (fun c -> c.Name)
              |> List.filter (fun (_, n) -> n > 1)
              |> List.map (fun (name, _) -> fault (at + ".columns") ("column '" + name + "' appears more than once")) ]

    let decodeProfile (at: string) (v: JVal) : DataProfile Read =
        members at [ "rows"; "columns" ] v
        |> Result.bind (fun m ->
            let rows = requiredMember at m "rows" asInt

            let column (a: string) (c: JVal) =
                members a [ "name"; "level"; "missingPercent" ] c
                |> Result.bind (fun cm ->
                    let n = requiredMember a cm "name" asString
                    let l = requiredMember a cm "level" (fun x -> closed x CardCodec.levels)
                    let p = requiredMember a cm "missingPercent" asInt

                    match errorsOf n @ errorsOf l @ errorsOf p with
                    | [] ->
                        match n, l, p with
                        | Ok n, Ok l, Ok p ->
                            Ok
                                { Name = n
                                  Level = l
                                  MissingPercent = p }
                        | _ -> Error []
                    | fs -> Error fs)

            let columns =
                required at m "columns" |> Result.bind (listOf (at + ".columns") column)

            match rows, columns with
            | Ok r, Ok c ->
                let profile = { Rows = r; Columns = c }

                match checkProfile at profile with
                | [] -> Ok profile
                | fs -> Error fs
            | _ -> Error(errorsOf rows @ errorsOf columns))

    // ─── the resolved call's wire ──────────────────────────────────────────────────────────────

    /// The resolved call's wire value: `arguments` in the signature's order, then `roles` in the
    /// data contract's order; a role of one column as a string, of many as a list.
    let encodeResolved (card: Card) (call: ResolvedCall) : JVal =
        let many r =
            card.Signature.Roles |> List.exists (fun x -> x.Role = r && x.Many)

        JObj
            [ "arguments", JObj call.Arguments
              "roles",
              JObj(
                  call.Roles
                  |> List.map (fun (r, cols) ->
                      CardCodec.roleName r, (if many r then strs cols else JStr(List.head cols)))
              ) ]

    /// The parameter hash: the content address of the resolved call (§13.4). Two calls that resolve
    /// alike — an argument given at its default or left to it, members in another order — share it.
    let paramHash (card: Card) (call: ResolvedCall) : string =
        match address (encodeResolved card call) with
        | Ok h -> h
        | Error reason -> failwith ("a resolved call has no canonical text: " + reason)

    // ─── the checks ────────────────────────────────────────────────────────────────────────────

    let private argument (p: Parameter) (v: JVal) : Result<JVal, Refusal> =
        let at = "call." + p.Name

        let mistyped () =
            Error(
                refuse
                    "ArgumentMistyped"
                    ("'"
                     + p.Name
                     + "' is "
                     + CardCodec.typeName p.Type
                     + ", and the call gave "
                     + kind v)
                    at
            )

        let outOfRange (lo: string option) (hi: string option) =
            let range =
                match lo, hi with
                | Some lo, Some hi -> "from " + lo + " to " + hi
                | Some lo, None -> "at least " + lo
                | None, Some hi -> "at most " + hi
                | None, None -> "any value"

            Error(refuse "ArgumentOutOfRange" ("'" + p.Name + "' admits " + range) at)

        match p.Type, v with
        | ParameterType.Integer(lo, hi), JInt i ->
            if
                (lo |> Option.exists (fun lo -> i < lo))
                || (hi |> Option.exists (fun hi -> i > hi))
            then
                outOfRange (lo |> Option.map string) (hi |> Option.map string)
            else
                Ok v
        | ParameterType.Number(lo, hi), (JInt _ | JFloat _) ->
            let f =
                match v with
                | JInt i -> float i
                | JFloat f -> f
                | _ -> nan

            if System.Double.IsNaN f || System.Double.IsInfinity f then
                mistyped ()
            elif
                (lo |> Option.exists (fun lo -> f < lo))
                || (hi |> Option.exists (fun hi -> f > hi))
            then
                outOfRange (lo |> Option.map string) (hi |> Option.map string)
            else
                Ok(JFloat f)
        | ParameterType.Boolean, JBool _ -> Ok v
        | ParameterType.String admissible, JStr s ->
            if s.Length = 0 then
                mistyped ()
            elif not admissible.IsEmpty && not (List.contains s admissible) then
                Error(
                    refuse "ArgumentNotAdmitted" ("'" + p.Name + "' is one of " + (admissible |> String.concat ", ")) at
                )
            else
                Ok v
        | _ -> mistyped ()

    let private arguments (card: Card) (given: (string * JVal) list) =
        let declared = card.Signature.Parameters |> List.map (fun p -> p.Name)

        let repeated =
            given
            |> List.countBy fst
            |> List.filter (fun (_, n) -> n > 1)
            |> List.map (fun (k, _) -> fault ("call." + k) ("'" + k + "' appears more than once"))

        let unknown =
            given
            |> List.map fst
            |> List.filter (fun k -> k <> "roles" && not (List.contains k declared))
            |> List.map (fun k ->
                refuse
                    "UnknownArgument"
                    ("the method takes no argument '"
                     + k
                     + "'; its arguments are "
                     + String.concat ", " declared)
                    ("call." + k))

        let resolved =
            card.Signature.Parameters
            |> List.map (fun p ->
                match List.tryFind (fun (k, _) -> k = p.Name) given with
                | Some(_, v) -> argument p v |> Result.map (fun v -> Some(p.Name, v))
                | None when p.Required ->
                    Error(
                        refuse
                            "MissingArgument"
                            ("the method requires the argument '" + p.Name + "'")
                            ("call." + p.Name)
                    )
                | None -> Ok(p.Default |> Option.map (fun d -> p.Name, CardCodec.encodeDefault d)))

        let faults =
            resolved
            |> List.choose (fun r ->
                match r with
                | Error f -> Some f
                | Ok _ -> None)

        let args =
            resolved
            |> List.choose (fun r ->
                match r with
                | Ok x -> x
                | Error _ -> None)

        args, repeated @ unknown @ faults

    let private roles (card: Card) (profile: DataProfile) (given: JVal option) =
        let specs = card.Signature.Roles

        let missing (spec: RoleSpec) =
            refuse
                "MissingRole"
                ("the method reads a '"
                 + CardCodec.roleName spec.Role
                 + "' column: "
                 + spec.Meaning)
                ("call.roles." + CardCodec.roleName spec.Role)

        match given with
        | None -> [], specs |> List.filter (fun s -> s.Required) |> List.map missing
        | Some(JObj bound) ->
            let declared = specs |> List.map (fun s -> CardCodec.roleName s.Role)

            let repeated =
                bound
                |> List.countBy fst
                |> List.filter (fun (_, n) -> n > 1)
                |> List.map (fun (k, _) -> fault ("call.roles." + k) ("'" + k + "' appears more than once"))

            let unknown =
                bound
                |> List.map fst
                |> List.filter (fun k -> not (List.contains k declared))
                |> List.map (fun k ->
                    refuse
                        "UnknownRole"
                        ("the method reads no '"
                         + k
                         + "' role; its roles are "
                         + String.concat ", " declared)
                        ("call.roles." + k))

            let each =
                specs
                |> List.map (fun spec ->
                    let name = CardCodec.roleName spec.Role
                    let at = "call.roles." + name

                    match List.tryFind (fun (k, _) -> k = name) bound with
                    | None when spec.Required -> None, [ missing spec ]
                    | None -> None, []
                    | Some(_, v) ->
                        let columns =
                            match spec.Many, v with
                            | true, JArr(_ :: _ as xs) when
                                xs
                                |> List.forall (fun x ->
                                    match x with
                                    | JStr _ -> true
                                    | _ -> false)
                                ->
                                Some(
                                    xs
                                    |> List.map (fun x ->
                                        match x with
                                        | JStr s -> s
                                        | _ -> "")
                                )
                            | false, JStr s -> Some [ s ]
                            | _ -> None

                        match columns with
                        | None ->
                            let shape =
                                if spec.Many then
                                    "a non-empty list of column names"
                                else
                                    "one column name"

                            None, [ refuse "RoleArity" ("the '" + name + "' role binds " + shape) at ]
                        | Some cols ->
                            let faults =
                                cols
                                |> List.collect (fun col ->
                                    match profile.Columns |> List.tryFind (fun c -> c.Name = col) with
                                    | None -> [ refuse "UnknownColumn" ("the data has no column '" + col + "'") at ]
                                    | Some c when not spec.Levels.IsEmpty && not (List.contains c.Level spec.Levels) ->
                                        [ refuse
                                              "RoleLevelNotAdmitted"
                                              ("'"
                                               + col
                                               + "' is "
                                               + CardCodec.levelName c.Level
                                               + ", and the '"
                                               + name
                                               + "' role admits "
                                               + (spec.Levels |> List.map CardCodec.levelName |> String.concat ", "))
                                              at ]
                                    | Some _ -> [])

                            Some(spec.Role, cols), faults)

            (each |> List.choose fst), repeated @ unknown @ (each |> List.collect snd)
        | Some other ->
            [],
            [ refuse
                  "RoleArity"
                  ("'roles' is an object naming the columns of each role, not " + kind other)
                  "call.roles" ]

    let private preconditions
        (card: Card)
        (profile: DataProfile)
        (args: (string * JVal) list)
        (bound: (Role * string list) list)
        =
        let columnsOf role =
            bound |> List.tryFind (fun (r, _) -> r = role) |> Option.map snd

        card.Applicability.Preconditions
        |> List.choose (fun c ->
            let unmet () =
                Some(refuse c.Name (c.Statement + "; " + c.Remedy) "data")

            match c.Check with
            | None -> None
            | Some(Check.MinRows n) -> if profile.Rows < n then unmet () else None
            | Some(Check.MinRowsPer(p, f)) ->
                match List.tryFind (fun (k, _) -> k = p) args with
                | Some(_, JInt v) when int64 profile.Rows < int64 f * int64 v -> unmet ()
                | _ -> None
            | Some(Check.MinColumns(role, n)) ->
                match columnsOf role with
                | Some cols when (cols |> List.distinct).Length < n -> unmet ()
                | _ -> None
            | Some(Check.MaxMissingPercent(role, pct)) ->
                match columnsOf role with
                | Some cols when
                    cols
                    |> List.exists (fun col ->
                        profile.Columns |> List.exists (fun x -> x.Name = col && x.MissingPercent > pct))
                    ->
                    unmet ()
                | _ -> None)

    let private judgement (card: Card) (given: (string * JVal) list) (resolved: (string * JVal) list) =
        match card.Applicability.Choice with
        | Choice.Mechanical -> []
        | Choice.Judgement(p, e, c) ->
            let hasParam =
                (resolved |> List.exists (fun (x, _) -> x = p))
                || (given |> List.exists (fun (x, _) -> x = p))

            let hasEvidence = resolved |> List.exists (fun (x, _) -> x = e)

            if hasParam && not hasEvidence then
                [ refuse c.Name (c.Statement + "; " + c.Remedy) ("call." + p) ]
            else
                []

    /// Validate a call against a card and the profile of the data it reads.
    let validate (card: Card) (profile: DataProfile) (call: JVal) : Result<ResolvedCall, Refusal list> =
        match call with
        | JObj given ->
            let profileFaults = checkProfile "data" profile
            let args, argFaults = arguments card given

            let bound, roleFaults =
                roles card profile (given |> List.tryFind (fun (k, _) -> k = "roles") |> Option.map snd)

            let dataFaults =
                if profileFaults.IsEmpty && argFaults.IsEmpty && roleFaults.IsEmpty then
                    preconditions card profile args bound
                else
                    []

            match profileFaults @ argFaults @ roleFaults @ dataFaults @ judgement card given args with
            | [] -> Ok { Arguments = args; Roles = bound }
            | faults -> Error faults
        | other -> Error [ refuse "ArgumentMistyped" ("a call is an object of arguments, not " + kind other) "call" ]

    /// A refusal's wire value.
    let encodeRefusal (r: Refusal) : JVal =
        obj
            [ "name", Some(JStr r.Name)
              "remedy", Some(JStr r.Remedy)
              "at", Some(JStr r.At) ]
