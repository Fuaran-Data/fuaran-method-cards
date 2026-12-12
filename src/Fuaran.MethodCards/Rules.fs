// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

/// The rules a decoded card must keep beyond its shape (METHOD_CARD.md §12.1), each refused as
/// `CardInvalid` with the path and the rule broken. A card that breaks none is well formed, and only
/// a well-formed card is hashed or generated from.
[<RequireQualifiedAccess>]
module Rules =

    let private invalid (at: string) (reason: string) : Refusal =
        { Name = "CardInvalid"
          Remedy = reason
          At = at }

    let private isLower (c: char) = c >= 'a' && c <= 'z'
    let private isUpper (c: char) = c >= 'A' && c <= 'Z'
    let private isDigit (c: char) = c >= '0' && c <= '9'

    /// A method id: a lower-case letter, then lower-case letters, digits, `.`, `-` and `_`.
    let isMethodId (s: string) =
        s.Length > 0
        && isLower s.[0]
        && s
           |> Seq.forall (fun c -> isLower c || isDigit c || c = '.' || c = '-' || c = '_')

    /// A tool name: a lower-case letter, then lower-case letters, digits and `_`, at most 64.
    let isToolName (s: string) =
        s.Length > 0
        && s.Length <= 64
        && isLower s.[0]
        && s |> Seq.forall (fun c -> isLower c || isDigit c || c = '_')

    /// A condition name: an upper-case letter, then letters and digits.
    let isConditionName (s: string) =
        s.Length > 0
        && isUpper s.[0]
        && s |> Seq.forall (fun c -> isLower c || isUpper c || isDigit c)

    /// An argument name: a lower-case letter, then letters and digits.
    let isArgumentName (s: string) =
        s.Length > 0
        && isLower s.[0]
        && s |> Seq.forall (fun c -> isLower c || isUpper c || isDigit c)

    /// A version: dot-separated numbers, three of them.
    let isVersion (s: string) =
        let parts = s.Split '.'

        parts.Length = 3
        && parts |> Array.forall (fun p -> p.Length > 0 && p |> Seq.forall isDigit)

    /// The specification's own refusal names (§12.2). A card declares none of them.
    let reservedNames =
        [ "Malformed"
          "CardInvalid"
          "UnknownArgument"
          "MissingArgument"
          "ArgumentMistyped"
          "ArgumentOutOfRange"
          "ArgumentNotAdmitted"
          "UnknownRole"
          "MissingRole"
          "RoleArity"
          "UnknownColumn"
          "RoleLevelNotAdmitted"
          "FragmentOverBudget"
          "EnvelopeInvalid" ]

    /// The `{name}` slots of a template.
    let slots (template: string) : string list =
        let rec scan (i: int) (acc: string list) =
            match template.IndexOf('{', i) with
            | -1 -> List.rev acc
            | o ->
                match template.IndexOf('}', o) with
                | -1 -> List.rev acc
                | c -> scan (c + 1) (template.Substring(o + 1, c - o - 1) :: acc)

        scan 0 []

    let private duplicates (at: string) (what: string) (names: string list) =
        names
        |> List.countBy id
        |> List.filter (fun (_, n) -> n > 1)
        |> List.map (fun (k, _) -> invalid at (what + " '" + k + "' is declared more than once"))

    let private finite (f: float) =
        not (System.Double.IsNaN f || System.Double.IsInfinity f)

    /// Every rule the card breaks, in the order the text states the rules; empty when it is well formed.
    let check (card: Card) : Refusal list =
        let i = card.Identity
        let s = card.Signature
        let a = card.Applicability

        let parameter name =
            s.Parameters |> List.tryFind (fun p -> p.Name = name)

        let hasRole r =
            s.Roles |> List.exists (fun x -> x.Role = r)

        let identity =
            [ if not (isMethodId i.Id) then
                  invalid
                      "card.identity.id"
                      "an id is a lower-case letter, then lower-case letters, digits, '.', '-' and '_'"
              if not (isVersion i.Version) then
                  invalid "card.identity.version" "a version is three dot-separated numbers"
              if not (Wire.isAddress i.DefinitionHash) then
                  invalid "card.identity.definitionHash" "a definition hash is 'sha256:' and 64 lower-case hex digits"
              match i.Determinism, i.Exactness with
              | Determinism.Pinned, Some Exactness.HostRounded
              | Determinism.SeededReplayable, Some Exactness.HostRounded ->
                  invalid
                      "card.identity.determinism"
                      "a method bound to a host-rounded kernel is HostRounded: its determinism cannot claim more than its kernel's exactness"
              | Determinism.HostRounded, Some Exactness.Pinned ->
                  invalid
                      "card.identity.determinism"
                      "a method bound to a pinned kernel is Pinned or SeededReplayable, never HostRounded"
              | _ -> () ]

        let condition (at: string) (c: Condition) =
            [ if not (isConditionName c.Name) then
                  invalid (at + ".name") "a condition name is an upper-case letter, then letters and digits"
              if List.contains c.Name reservedNames then
                  invalid (at + ".name") ("'" + c.Name + "' is one of the specification's own refusal names") ]

        let checks (at: string) (c: Condition) =
            match c.Check with
            | None -> []
            | Some(Check.MinRows n) when n < 1 -> [ invalid (at + ".check.rows") "a row floor is at least 1" ]
            | Some(Check.MinRowsPer(p, f)) ->
                [ match parameter p with
                  | Some { Type = ParameterType.Integer _ } -> ()
                  | _ -> invalid (at + ".check.parameter") ("'" + p + "' is not an integer argument of the card")
                  if f < 1 then
                      invalid (at + ".check.factor") "a factor is at least 1" ]
            | Some(Check.MinColumns(r, n)) ->
                [ if not (hasRole r) then
                      invalid (at + ".check.role") ("the card declares no '" + CardCodec.roleName r + "' role")
                  if n < 1 then
                      invalid (at + ".check.columns") "a column floor is at least 1" ]
            | Some(Check.MaxMissingPercent(r, n)) ->
                [ if not (hasRole r) then
                      invalid (at + ".check.role") ("the card declares no '" + CardCodec.roleName r + "' role")
                  if n < 0 || n > 100 then
                      invalid (at + ".check.percent") "a percentage is 0 to 100" ]
            | Some _ -> []

        let applicability =
            [ yield!
                  a.Preconditions
                  |> List.mapi (fun n c ->
                      let at = "card.applicability.preconditions[" + string n + "]"
                      condition at c @ checks at c)
                  |> List.concat
              match a.Choice with
              | Choice.Mechanical -> ()
              | Choice.Judgement(p, e, c) ->
                  yield! condition "card.applicability.choice" c

                  if (parameter p).IsNone then
                      yield invalid "card.applicability.choice.parameter" ("'" + p + "' is not an argument of the card")

                  match parameter e with
                  | Some { Required = false
                           Type = ParameterType.String _ } -> ()
                  | _ ->
                      yield
                          invalid
                              "card.applicability.choice.evidence"
                              ("'" + e + "' is not an optional string argument of the card")

                  if p = e then
                      yield
                          invalid
                              "card.applicability.choice.evidence"
                              "the evidence argument must be distinct from the judgement parameter" ]

        let parameters =
            s.Parameters
            |> List.mapi (fun n p ->
                let at = "card.signature.parameters[" + string n + "]"

                [ if not (isArgumentName p.Name) || p.Name = "roles" then
                      invalid
                          (at + ".name")
                          "an argument name is a lower-case letter, then letters and digits, and not 'roles'"
                  if p.Required && p.Default.IsSome then
                      invalid (at + ".default") "a required argument has no default"
                  match p.Type with
                  | ParameterType.Integer(Some lo, Some hi) when lo > hi ->
                      invalid (at + ".minimum") "the minimum is above the maximum"
                  | ParameterType.Number(lo, hi) ->
                      if [ lo; hi ] |> List.choose id |> List.exists (finite >> not) then
                          invalid (at + ".minimum") "a bound is a finite number"
                      else
                          match lo, hi with
                          | Some lo, Some hi when lo > hi ->
                              invalid (at + ".minimum") "the minimum is above the maximum"
                          | _ -> ()
                  | _ -> ()
                  match p.Type, p.Default with
                  | _, None -> ()
                  | ParameterType.Integer(lo, hi), Some(DefaultValue.Integer d) ->
                      if
                          (lo |> Option.exists (fun lo -> d < lo))
                          || (hi |> Option.exists (fun hi -> d > hi))
                      then
                          invalid (at + ".default") "the default is outside the admissible range"
                  | ParameterType.Number(lo, hi), Some(DefaultValue.Number d) ->
                      if
                          not (finite d)
                          || (lo |> Option.exists (fun lo -> d < lo))
                          || (hi |> Option.exists (fun hi -> d > hi))
                      then
                          invalid (at + ".default") "the default is outside the admissible range"
                  | ParameterType.Boolean, Some(DefaultValue.Boolean _) -> ()
                  | ParameterType.String xs, Some(DefaultValue.String d) ->
                      if d.Length = 0 then
                          invalid (at + ".default") "a string default cannot be empty"
                      elif not xs.IsEmpty && not (List.contains d xs) then
                          invalid (at + ".default") "the default is not one of the admissible values"
                  | _, Some _ -> invalid (at + ".default") "the default does not match the argument's type" ])
            |> List.concat

        let signature =
            [ if not (isToolName s.ToolName) then
                  yield
                      invalid
                          "card.signature.toolName"
                          "a tool name is a lower-case letter, then lower-case letters, digits and '_', at most 64"
              yield! parameters
              yield! duplicates "card.signature.parameters" "the argument" (s.Parameters |> List.map (fun p -> p.Name))
              yield!
                  duplicates
                      "card.signature.roles"
                      "the role"
                      (s.Roles |> List.map (fun r -> CardCodec.roleName r.Role))
              match i.Determinism, s.Seed with
              | Determinism.SeededReplayable, None ->
                  yield invalid "card.signature.seed" "a SeededReplayable card names the argument that carries its seed"
              | Determinism.SeededReplayable, Some seed ->
                  match parameter seed with
                  | Some { Required = true
                           Type = ParameterType.Integer _ } -> ()
                  | _ ->
                      yield
                          invalid
                              "card.signature.seed"
                              ("'" + seed + "' is not a required integer argument of the card")
              | _, Some _ -> yield invalid "card.signature.seed" "only a SeededReplayable card names a seed argument"
              | _, None -> ()
              yield!
                  s.Refusals
                  |> List.mapi (fun n c ->
                      let at = "card.signature.refusals[" + string n + "]"

                      condition at c
                      @ (if c.Check.IsSome then
                             [ invalid (at + ".check") "an evaluator's refusal carries no check" ]
                         else
                             []))
                  |> List.concat
              let judgement =
                  match a.Choice with
                  | Choice.Judgement(_, _, c) -> [ c.Name ]
                  | Choice.Mechanical -> []

              yield!
                  duplicates
                      "card"
                      "the condition"
                      ((a.Preconditions @ s.Refusals |> List.map (fun c -> c.Name)) @ judgement) ]

        let outputs =
            let o = card.Outputs

            [ yield! duplicates "card.outputs.tables" "the table" (o.Tables |> List.map (fun t -> t.Name))
              yield!
                  duplicates "card.outputs.diagnostics" "the diagnostic" (o.Diagnostics |> List.map (fun d -> d.Name))
              for n, d in List.indexed o.Diagnostics do
                  let at = "card.outputs.diagnostics[" + string n + "].bands"

                  if d.Bands |> List.exists (fun b -> not (finite b.AtLeast)) then
                      yield invalid at "a band's bound is a finite number"
                  elif d.Bands |> List.pairwise |> List.exists (fun (x, y) -> x.AtLeast <= y.AtLeast) then
                      yield invalid at "bands are listed highest bound first, each bound below the one before" ]

        let names =
            (s.Parameters |> List.map (fun p -> p.Name))
            @ (card.Outputs.Diagnostics |> List.map (fun d -> d.Name))
            @ (card.Outputs.Tables |> List.map (fun t -> t.Name))

        // An unclosed '{' (or nested '{' inside a slot) is malformed and must not swallow text.
        let hasUnclosedSlot (template: string) =
            let rec scan (i: int) (inSlot: bool) =
                if i >= template.Length then
                    inSlot
                else
                    match template.[i] with
                    | '{' -> if inSlot then true else scan (i + 1) true
                    | '}' -> if not inSlot then false else scan (i + 1) false
                    | _ -> scan (i + 1) inSlot

            scan 0 false

        // A template's figures come from the result through its slots, never from the text itself.
        let figureOutsideSlots (template: string) =
            let rec scan (i: int) =
                if i >= template.Length then
                    false
                else
                    match template.[i] with
                    | '{' ->
                        match template.IndexOf('}', i + 1) with
                        | -1 -> scan (i + 1)
                        | c ->
                            match template.IndexOf('{', i + 1) with
                            | n when n <> -1 && n < c -> scan (i + 1)
                            | _ -> scan (c + 1)
                    | c when isDigit c -> true
                    | _ -> scan (i + 1)

            scan 0

        let interpretation =
            card.Interpretation.Say
            |> List.mapi (fun n t ->
                let at = "card.interpretation.say[" + string n + "]"

                (if hasUnclosedSlot t then
                     [ invalid at "a template contains an unclosed slot '{'" ]
                 else
                     [])
                @ (slots t
                   |> List.filter (fun x -> not (List.contains x names))
                   |> List.map (fun x ->
                       invalid at ("the slot '{" + x + "}' names no parameter, diagnostic or table of the card")))
                @ (if figureOutsideSlots t then
                       [ invalid at "a template carries no figure of its own: a number enters through a slot" ]
                   else
                       []))
            |> List.concat

        identity @ applicability @ signature @ outputs @ interpretation

/// A card's identity on the wire (METHOD_CARD.md §2.3).
[<RequireQualifiedAccess>]
module CardHash =

    /// The card's hash: the content address of its canonical wire form, `sha256:<64 hex>`. Refused
    /// when the card breaks a rule (§12.1), because only a well-formed card has an identity.
    let ofCard (card: Card) : Result<string, Refusal list> =
        match Rules.check card with
        | [] ->
            Wire.address (CardCodec.encode card)
            |> Result.mapError (fun reason -> [ Wire.fault "card" reason ])
        | faults -> Error faults

    /// Read, check and hash a card's text in one step.
    let ofText (text: string) : Result<Card * string, Refusal list> =
        CardCodec.read text
        |> Result.bind (fun card -> ofCard card |> Result.map (fun h -> card, h))
