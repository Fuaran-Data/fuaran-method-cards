// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

open Fuaran.Core

/// The reference to a card every generated artefact carries (METHOD_CARD.md §13): its id, its
/// version and its hash.
[<RequireQualifiedAccess>]
module CardRef =

    let encode (card: Card) (hash: string) : JVal =
        Wire.obj
            [ "id", Some(JStr card.Identity.Id)
              "version", Some(JStr card.Identity.Version)
              "hash", Some(JStr hash) ]

/// Generator 1 (METHOD_CARD.md §13.1): the tool definition — the name, the description and the JSON
/// Schema of the call — read from the identity, the meaning and the signature, nothing else.
[<RequireQualifiedAccess>]
module ToolDefinition =

    let private parameterSchema (p: Parameter) : JVal =
        let bounds =
            match p.Type with
            | ParameterType.Integer(lo, hi) -> [ "minimum", lo |> Option.map JInt; "maximum", hi |> Option.map JInt ]
            | ParameterType.Number(lo, hi) -> [ "minimum", lo |> Option.map JFloat; "maximum", hi |> Option.map JFloat ]
            | ParameterType.String(_ :: _ as xs) -> [ "enum", Some(Wire.strs xs) ]
            | ParameterType.String []
            | ParameterType.Boolean -> []

        Wire.obj (
            [ "type", Some(JStr(CardCodec.typeName p.Type))
              "description", Some(JStr p.Meaning) ]
            @ bounds
            @ [ "default", p.Default |> Option.map CardCodec.encodeDefault ]
        )

    let private roleSchema (r: RoleSpec) : JVal =
        let levels =
            if r.Levels.IsEmpty then
                ""
            else
                " Admitted levels: "
                + (r.Levels |> List.map CardCodec.levelName |> String.concat ", ")
                + "."

        if r.Many then
            Wire.obj
                [ "type", Some(JStr "array")
                  "description", Some(JStr(r.Meaning + levels))
                  "items", Some(Wire.obj [ "type", Some(JStr "string") ])
                  "minItems", Some(JInt 1) ]
        else
            Wire.obj [ "type", Some(JStr "string"); "description", Some(JStr(r.Meaning + levels)) ]

    /// The call's JSON Schema: one property per argument in the signature's order, then `roles`.
    let inputSchema (card: Card) : JVal =
        let s = card.Signature

        let required =
            (s.Parameters |> List.filter (fun p -> p.Required) |> List.map (fun p -> p.Name))
            @ (if s.Roles |> List.exists (fun r -> r.Required) then
                   [ "roles" ]
               else
                   [])

        let roles =
            if s.Roles.IsEmpty then
                []
            else
                [ "roles",
                  Wire.obj
                      [ "type", Some(JStr "object")
                        "description", Some(JStr "The data contract: the columns that play each role.")
                        "properties", Some(JObj(s.Roles |> List.map (fun r -> CardCodec.roleName r.Role, roleSchema r)))
                        "required",
                        Some(
                            Wire.strs (
                                s.Roles
                                |> List.filter (fun r -> r.Required)
                                |> List.map (fun r -> CardCodec.roleName r.Role)
                            )
                        )
                        "additionalProperties", Some(JBool false) ] ]

        Wire.obj
            [ "type", Some(JStr "object")
              "properties", Some(JObj((s.Parameters |> List.map (fun p -> p.Name, parameterSchema p)) @ roles))
              "required", Some(Wire.strs required)
              "additionalProperties", Some(JBool false) ]

    /// The tool's description: the meaning's summary and the question it answers.
    let description (card: Card) =
        card.Meaning.Summary + " It answers: " + card.Meaning.Answers

    /// The tool definition of a well-formed card.
    let generate (card: Card) : Result<JVal, Refusal list> =
        CardHash.ofCard card
        |> Result.map (fun hash ->
            Wire.obj
                [ "family", Some(JStr Specification.Family)
                  "kind", Some(JStr "toolDefinition")
                  "card", Some(CardRef.encode card hash)
                  "name", Some(JStr card.Signature.ToolName)
                  "description", Some(JStr(description card))
                  "inputSchema", Some(inputSchema card) ])
