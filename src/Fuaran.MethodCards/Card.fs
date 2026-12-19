// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Diametrical Ltd

namespace Fuaran.MethodCards

// ─── The card (METHOD_CARD.md §3–§11) ───────────────────────────────────────────────────────────
//
// A method card is a versioned, hashed, machine-readable description of one analytical method in
// eight parts. These are the parts as types; `Codec` reads and writes them, `Card.hash` names a card
// by the content address of its canonical wire form, and the four generators read nothing else.

/// What the card's definition hash names (§3.2).
[<RequireQualifiedAccess>]
type Binding =
    /// A pinned kernel: the hash is the kernel's definition, as its registry states it.
    | Kernel
    /// A registered routine: the hash is the registration's definition hash, and `id` and `version`
    /// are the registration's own.
    | Routine

/// How reproducible a method's result is (§3.3).
[<RequireQualifiedAccess>]
type Determinism =
    /// The same call over the same data gives the same result on every host.
    | Pinned
    /// Stochastic, and replayed exactly from the seed the call names.
    | SeededReplayable
    /// Deterministic up to the host's floating-point rounding.
    | HostRounded

/// A bound kernel's exactness class, carried as its registry states it and never re-derived (§3.3).
[<RequireQualifiedAccess>]
type Exactness =
    | Pinned
    | HostRounded

/// Part 1: which method, and the definition it binds to (§3).
type Identity =
    {
        /// The method's stable id: lower-case letters, digits, `.`, `-` and `_`, no `:`.
        Id: string
        /// The card's version. A new definition hash is a new version.
        Version: string
        /// `sha256:<64 hex>`: the definition of the kernel or routine the card binds to.
        DefinitionHash: string
        /// What the definition hash names.
        Binding: Binding
        /// The id of the package that implements the method and ships the card.
        Package: string
        /// How reproducible the result is.
        Determinism: Determinism
        /// The bound kernel's exactness, when the card binds to one that declares it.
        Exactness: Exactness option
    }

/// Part 2: what the method does, for a reader who is not a statistician (§4).
type Meaning =
    {
        /// One paragraph: what the method does. The tool's description.
        Summary: string
        /// The question it answers.
        Answers: string
        /// What it assumes of the data.
        Assumes: string list
    }

/// A data-contract role (§6.3): the closed set of ways a call binds columns of the data.
[<RequireQualifiedAccess>]
type Role =
    | Features
    | Weight
    | Group
    | Id
    | Wave

/// A column's measurement level, as a data profile states it (§6.3).
[<RequireQualifiedAccess>]
type Level =
    | Numeric
    | Ordinal
    | Nominal
    | Binary

/// A machine-checkable precondition on a call and its data (§5.2). A precondition with no check is
/// stated, and only the method's evaluator can refuse by its name.
[<RequireQualifiedAccess>]
type Check =
    /// The data has at least this many rows.
    | MinRows of rows: int
    /// The data has at least `factor` rows for each unit of the named integer argument.
    | MinRowsPer of parameter: string * factor: int
    /// The role binds at least this many columns.
    | MinColumns of role: Role * columns: int
    /// No column the role binds is missing in more than this percentage of rows.
    | MaxMissingPercent of role: Role * percent: int

/// A named condition: a precondition of the call, or a refusal of the method's evaluator (§5.1).
type Condition =
    {
        /// An identifier: an upper-case letter, then letters and digits. A refusal carries it.
        Name: string
        /// The condition, as a reader reads it. One line.
        Statement: string
        /// What to repair when it is not met. One line.
        Remedy: string
        /// How the validator tests it, when it can.
        Check: Check option
    }

/// Another method, and when to prefer it.
type Alternative = { Method: string; PreferWhen: string }

/// Whether choosing the method is mechanical or a judgement (§5.4).
[<RequireQualifiedAccess>]
type Choice =
    /// The data decide whether the method applies.
    | Mechanical
    /// A judgement: the assistant proposes and a person decides. A call that fixes `Parameter` must
    /// carry `Evidence`, the reference of the exploration the card names; otherwise it is refused by
    /// `Condition.Name`.
    | Judgement of parameter: string * evidence: string * condition: Condition

/// Part 3: when the method applies (§5).
type Applicability =
    { Preconditions: Condition list
      DoesNotApply: string list
      Alternatives: Alternative list
      Choice: Choice }

/// An argument's type (§6.2): a closed set, each with its admissible range.
[<RequireQualifiedAccess>]
type ParameterType =
    /// A whole number, inclusive bounds when present.
    | Integer of minimum: int option * maximum: int option
    /// A number, inclusive bounds when present.
    | Number of minimum: float option * maximum: float option
    | Boolean
    /// A string, from the closed set when one is given.
    | String of admissible: string list

/// A default an omitted argument takes.
[<RequireQualifiedAccess>]
type DefaultValue =
    | Integer of int
    | Number of float
    | Boolean of bool
    | String of string

/// One argument of the call (§6.2).
type Parameter =
    {
        /// The argument's name in the call: a lower-case letter, then letters and digits.
        Name: string
        Meaning: string
        Type: ParameterType
        /// Whether the call must carry it. A required argument has no default.
        Required: bool
        Default: DefaultValue option
    }

/// One role of the data contract (§6.3).
type RoleSpec =
    {
        Role: Role
        Meaning: string
        Required: bool
        /// Whether the role binds a list of columns (`true`) or exactly one.
        Many: bool
        /// The measurement levels the role admits; empty admits every level.
        Levels: Level list
    }

/// Part 4: how the method is called (§6).
type Signature =
    {
        /// The tool the card becomes: a lower-case letter, then lower-case letters, digits and `_`.
        ToolName: string
        Parameters: Parameter list
        Roles: RoleSpec list
        /// The argument that carries the seed; present exactly when the card is `SeededReplayable`.
        Seed: string option
        /// The refusals the method's evaluator may answer beyond the preconditions.
        Refusals: Condition list
    }

/// One column of a result table.
type Column = { Name: string; Meaning: string }

/// One result table.
type Table =
    { Name: string
      Meaning: string
      Columns: Column list }

/// A band of a diagnostic's value: from `AtLeast` (inclusive) up to the next band's bound (§7.2).
type Band =
    { AtLeast: float
      Reads: string
      Healthy: bool }

/// A diagnostic and the range that is healthy (§7.2).
type Diagnostic =
    {
        Name: string
        Meaning: string
        /// The healthy range and what outside it means, in prose.
        Healthy: string
        /// The bands, highest bound first; empty when the diagnostic is read from the prose alone.
        Bands: Band list
    }

/// Part 5: what the method answers (§7).
type Outputs =
    { Tables: Table list
      Diagnostics: Diagnostic list
      Warnings: string list }

/// The epistemic ceiling of claims a method's outputs warrant (§8):
/// `Observation < Comparison < Association < QuasiExperimental < Causal`.
[<RequireQualifiedAccess>]
type EpistemicRung =
    /// Direct description, tally, or arithmetic roll-up of observed quantities (`"observation"`).
    | Observation
    /// Cross-sectional or longitudinal difference, ratio, or share contrast without association or causal warrant (`"comparison"`).
    | Comparison
    /// Statistical co-movement, correlation, or predictive fit without quasi-experimental or causal identification (`"association"`).
    | Association
    /// Quasi-experimental design with stated identification assumptions (`"quasiExperimental"`).
    | QuasiExperimental
    /// Experimental or structural causal identification (`"causal"`).
    | Causal

/// Part 6: how the result is read (§8).
type Interpretation =
    {
        Rules: string list
        /// What may be said: templates whose `{name}` slots name a diagnostic, a parameter or a table.
        Say: string list
        NeverSay: string list
        /// Optional epistemic ceiling of claims the method warrants; when absent (`None`), resolves fail-safe to `EpistemicRung.Observation` (never `Causal`).
        EpistemicRung: EpistemicRung option
    }

/// Part 7: how the result is shown by default (§9).
type Presentation =
    { Blocks: string list
      BaseCard: string option }

/// Part 8: a worked call and how its result is read (§10).
type Example =
    {
        Title: string
        /// The call, as the tool receives it.
        Call: Fuaran.Core.JVal
        /// The result, as the reader sees it.
        Result: string
        Explanation: string
    }

/// A method card: the eight parts, in the order the text states them.
type Card =
    { Identity: Identity
      Meaning: Meaning
      Applicability: Applicability
      Signature: Signature
      Outputs: Outputs
      Interpretation: Interpretation
      Presentation: Presentation
      Examples: Example list }

/// A refusal (§12): the name a reader repairs by, the remedy, and where in the call or the card.
type Refusal =
    { Name: string
      Remedy: string
      At: string }

/// Total lattice operations and wire spellings for `EpistemicRung` (§8).
[<RequireQualifiedAccess; CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module EpistemicRung =

    /// Fail-safe default for a card that omits `epistemicRung`: `Observation`, never `Causal`.
    let defaultRung = EpistemicRung.Observation

    /// Monotone rank `0..4` (`Observation < Comparison < Association < QuasiExperimental < Causal`).
    let rank (r: EpistemicRung) : int =
        match r with
        | EpistemicRung.Observation -> 0
        | EpistemicRung.Comparison -> 1
        | EpistemicRung.Association -> 2
        | EpistemicRung.QuasiExperimental -> 3
        | EpistemicRung.Causal -> 4

    /// Every rung in ascending lattice order.
    let all: EpistemicRung list =
        [ EpistemicRung.Observation
          EpistemicRung.Comparison
          EpistemicRung.Association
          EpistemicRung.QuasiExperimental
          EpistemicRung.Causal ]

    /// Canonical wire spelling shared with the Fact wire specification (`"observation"`, `"comparison"`, `"association"`, `"quasiExperimental"`, `"causal"`).
    let toWire (r: EpistemicRung) : string =
        match r with
        | EpistemicRung.Observation -> "observation"
        | EpistemicRung.Comparison -> "comparison"
        | EpistemicRung.Association -> "association"
        | EpistemicRung.QuasiExperimental -> "quasiExperimental"
        | EpistemicRung.Causal -> "causal"

    /// Parses a wire spelling to its `EpistemicRung`, or `None`.
    let tryParse (text: string) : EpistemicRung option =
        all |> List.tryFind (fun r -> toWire r = text)

    /// Fail-safe resolution of an optional annotation: `None` resolves to `Observation` (never `Causal`).
    let ofOption (opt: EpistemicRung option) : EpistemicRung =
        match opt with
        | Some r -> r
        | None -> defaultRung

    /// Lattice meet (`min` in rank order).
    let meet (a: EpistemicRung) (b: EpistemicRung) : EpistemicRung = if rank a <= rank b then a else b

    /// Lattice join (`max` in rank order).
    let join (a: EpistemicRung) (b: EpistemicRung) : EpistemicRung = if rank a >= rank b then a else b

    /// Greatest lower bound over a source set; empty resolves fail-safe to `Observation`.
    let minOf (rungs: EpistemicRung list) : EpistemicRung =
        match rungs with
        | [] -> defaultRung
        | head :: tail -> List.fold meet head tail

    /// True iff `sourceCeiling` warrants a claim at `claimRung` (`rank claimRung <= rank sourceCeiling`).
    let allows (claimRung: EpistemicRung) (sourceCeiling: EpistemicRung) : bool = rank claimRung <= rank sourceCeiling

    /// Effective epistemic ceiling of `interpretation` (`Observation` when `EpistemicRung` is `None`).
    let ofInterpretation (i: Interpretation) : EpistemicRung = ofOption i.EpistemicRung

    /// Effective epistemic ceiling of `card` (`Observation` when `card.Interpretation.EpistemicRung` is `None`).
    let ofCard (c: Card) : EpistemicRung = ofOption c.Interpretation.EpistemicRung
