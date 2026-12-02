// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

/// The specification's identity: the one name every artefact of this package validates under
/// (`METHOD_CARD.md` §2.1), and the eight parts in the order the text states them.
[<RequireQualifiedAccess>]
module Specification =

    /// The schema family under `schemas/`. A card, and each artefact generated from one, names this
    /// family and validates against one of its members.
    [<Literal>]
    let Family = "method-card/v1"

    /// The eight parts of a card, in the order the normative text states them.
    let parts =
        [ "identity"
          "meaning"
          "applicability"
          "signature"
          "outputs"
          "interpretation"
          "presentation"
          "examples" ]
