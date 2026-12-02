// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

/// Where the repository's schemas and corpus live, found by walking up from the test binary, and the
/// readers the stages share.
module Fuaran.MethodCards.Tests.Repo

open System
open System.IO
open System.Text
open Fuaran.MethodCards

let root =
    let rec up (d: DirectoryInfo) =
        if isNull d then
            failwith "Fuaran.MethodCards.slnx was not found above the test binary."

        if File.Exists(Path.Combine(d.FullName, "Fuaran.MethodCards.slnx")) then
            d.FullName
        else
            up d.Parent

    up (DirectoryInfo AppContext.BaseDirectory)

let schemas = Path.Combine(root, "schemas", "v1")
let corpus = Path.Combine(root, "card-fixtures")

/// A file's text exactly as its bytes hold it (UTF-8, no BOM, no newline translation).
let readText (path: string) =
    UTF8Encoding(false).GetString(File.ReadAllBytes path)

let writeText (path: string) (text: string) =
    File.WriteAllBytes(path, UTF8Encoding(false).GetBytes(text: string))

/// Every card directory of the corpus, by name.
let cardDirs () =
    Directory.GetDirectories corpus |> Array.sort |> Array.toList

let cardOf (dir: string) : Card =
    match CardCodec.read (readText (Path.Combine(dir, "card.json"))) with
    | Ok c -> c
    | Error faults -> failwithf "%s/card.json does not read: %A" (Path.GetFileName dir) faults

let ok (what: string) (r: Result<'a, Refusal list>) : 'a =
    match r with
    | Ok x -> x
    | Error faults ->
        failwithf
            "%s: %s"
            what
            (faults
             |> List.map (fun f -> f.Name + " at " + f.At + ": " + f.Remedy)
             |> String.concat "; ")

let names (faults: Refusal list) = faults |> List.map (fun f -> f.Name)

/// The kmeans card, the worked example most tests vary.
let kmeans () = cardOf (Path.Combine(corpus, "kmeans"))
