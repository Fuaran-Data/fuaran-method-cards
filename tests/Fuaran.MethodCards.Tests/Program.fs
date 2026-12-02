// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

module Fuaran.MethodCards.Tests.Program

open Expecto

let all =
    testList
        "Fuaran.MethodCards"
        [ SpecificationTests.tests
          CardTests.tests
          GeneratorTests.tests
          SchemaTests.tests
          CorpusTests.tests ]

[<EntryPoint>]
let main argv =
    // Regenerating the corpus writes the files other stages read, so it runs one test at a time.
    let argv =
        if System.Environment.GetEnvironmentVariable "METHOD_CARDS_REGENERATE" = "1" then
            Array.append argv [| "--sequenced" |]
        else
            argv

    runTestsWithCLIArgs [] argv all
