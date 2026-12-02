// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

open Fuaran.Core

/// Generator 2 (METHOD_CARD.md §13.2): the prompt fragment — the method profile's entry for one card,
/// read from the meaning, the applicability and the interpretation at a declared size. The examples are
/// never in it: the last line points at the host's describe surface, which answers them on demand.
[<RequireQualifiedAccess>]
module PromptFragment =

    /// The size an entry is written to when the caller declares none, in UTF-16 code units.
    [<Literal>]
    let DefaultBudget = 1600

    /// Items joined into one sentence: each item's own closing full stop dropped, one at the end.
    let private sentence (xs: string list) =
        xs |> List.map (fun x -> x.TrimEnd '.') |> String.concat "; "

    /// The sections of an entry: the name each is dropped under, and its line, in the order the entry
    /// reads. `None` for a section the card leaves empty.
    let sections (card: Card) : (string * string option) list =
        let a = card.Applicability
        let i = card.Interpretation

        let nonEmpty prefix (xs: string list) =
            if xs.IsEmpty then
                None
            else
                Some(prefix + sentence xs + ".")

        let doesNot =
            (a.DoesNotApply)
            @ (a.Alternatives
               |> List.map (fun x -> "prefer " + x.Method + " when " + x.PreferWhen))

        let choice =
            match a.Choice with
            | Choice.Mechanical -> "Choice: mechanical; the data decide whether it applies."
            | Choice.Judgement(_, _, c) -> "Choice: a judgement; propose, and let the user decide. " + c.Statement

        [ "answers", Some("Answers: " + card.Meaning.Answers)
          "assumes", nonEmpty "Assumes: " card.Meaning.Assumes
          "appliesWhen", nonEmpty "Applies when: " (a.Preconditions |> List.map (fun c -> c.Statement))
          "doesNotApply", nonEmpty "Does not apply when: " doesNot
          "choice", Some choice
          "rules", nonEmpty "Rules: " i.Rules
          "say", nonEmpty "Say: " i.Say
          "neverSay", nonEmpty "Never say: " i.NeverSay ]

    /// The order sections are kept in when the budget is short: the first is dropped last.
    let priority =
        [ "answers"
          "appliesWhen"
          "choice"
          "neverSay"
          "rules"
          "say"
          "doesNotApply"
          "assumes" ]

    let private header (card: Card) =
        card.Signature.ToolName
        + " ("
        + card.Identity.Id
        + " "
        + card.Identity.Version
        + "): "
        + card.Meaning.Summary

    let private footer (card: Card) =
        "Worked examples: describe " + card.Identity.Id + "."

    /// The entry's text and the sections the budget left out, or `None` when the header and the
    /// footer alone exceed it.
    let compose (budget: int) (card: Card) : (string * string list) option =
        let lines =
            sections card |> List.choose (fun (k, v) -> v |> Option.map (fun v -> k, v))

        let fixedLength = (header card).Length + 1 + (footer card).Length

        if fixedLength > budget then
            None
        else
            let kept =
                priority
                |> List.fold
                    (fun (kept: string list, used: int) name ->
                        match List.tryFind (fun (k, _) -> k = name) lines with
                        | Some(_, line) when used + line.Length + 1 <= budget -> name :: kept, used + line.Length + 1
                        | _ -> kept, used)
                    ([], fixedLength)
                |> fst

            let body = lines |> List.filter (fun (k, _) -> List.contains k kept) |> List.map snd

            let omitted =
                lines |> List.map fst |> List.filter (fun k -> not (List.contains k kept))

            Some(String.concat "\n" ([ header card ] @ body @ [ footer card ]), omitted)

    /// The prompt-fragment entry of a well-formed card at `budget`.
    let generateAt (budget: int) (card: Card) : Result<JVal, Refusal list> =
        CardHash.ofCard card
        |> Result.bind (fun hash ->
            match compose budget card with
            | None ->
                Error
                    [ { Name = "FragmentOverBudget"
                        Remedy =
                          "the tool name, the summary and the examples line alone exceed "
                          + string budget
                          + " characters; shorten the summary or declare a larger budget"
                        At = "card.meaning.summary" } ]
            | Some(text, omitted) ->
                Ok(
                    Wire.obj
                        [ "family", Some(JStr Specification.Family)
                          "kind", Some(JStr "promptFragment")
                          "card", Some(CardRef.encode card hash)
                          "tool", Some(JStr card.Signature.ToolName)
                          "budget", Some(JInt budget)
                          "omitted", Some(Wire.strs omitted)
                          "text", Some(JStr text) ]
                ))

    /// The prompt-fragment entry at the default budget.
    let generate (card: Card) = generateAt DefaultBudget card
