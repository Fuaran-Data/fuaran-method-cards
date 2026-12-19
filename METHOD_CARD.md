# The method card specification — `method-card/v1`

**Status:** normative, draft slot `0.1.0` (see [STABILITY.md](STABILITY.md)). The schemas under
[`schemas/v1/`](schemas/v1/) and the corpus under [`card-fixtures/`](card-fixtures/) are this text's
checkable form; where they disagree with it, that is a defect in one of the three, and the gate exists
to find it.

The key words MUST, MUST NOT, SHOULD and MAY are to be read as in RFC 2119.

## 1. What a method card is

A **method card** is a versioned, hashed, machine-readable description of one analytical method. It is
shipped by the package that implements the method, and it is the only way the method is offered to an
assistant: from the card a host generates the method's **tool definition**, its **prompt fragment**,
its **call validator** and its **result envelope** (§13). No card, no tool.

A card is written in eight parts, in this order:

| Part | Holds | Read by |
|---|---|---|
| 1. Identity (§3) | id, version, definition hash, binding, owning package, determinism, exactness | the registry, every output's method, the record |
| 2. Meaning (§4) | what the method does, the question it answers, what it assumes | the model, the user |
| 3. Applicability (§5) | preconditions, when it does not apply, the alternatives, whether the choice is a judgement | the model's choice, the validator |
| 4. Signature (§6) | the typed arguments, the data contract, the seed, the evaluator's refusals | the tool definition, the validator |
| 5. Outputs (§7) | result tables and columns, diagnostics with their bands, warnings | the model reading the result, the renderer |
| 6. Interpretation (§8) | reading rules, what may be said, what must not be claimed | the model's explanation |
| 7. Presentation (§9) | the default blocks and the base card | the renderer |
| 8. Examples (§10) | worked calls and how their results are read | the describe surface, evaluation |

A card **binds by citation** (§11): it names the kernel or registered routine it describes, a kernel's
exactness class, a result's method field and the content address its hash is computed through, and it
restates none of them.

## 2. The wire form

### 2.1 Family

A card is one JSON object whose first member is `"family": "method-card/v1"`, followed by the eight
parts as members named `identity`, `meaning`, `applicability`, `signature`, `outputs`,
`interpretation`, `presentation` and `examples`. No other member is admitted. Every artefact generated
from a card names the same family.

### 2.2 Reading and writing

A reader MUST refuse an object that carries a member the text does not define for it, a member that
appears twice, a required member that is absent, and a value of the wrong kind; each refusal is
`Malformed` and names the path (`card.identity.version`). A list member marked optional MAY be absent
and reads as empty. A string the text calls a name, statement, remedy or meaning MUST NOT be empty.

A card is **written** canonically: members in the order this text declares them, an absent optional
member and an empty optional list left out, no whitespace, every control character escaped as
`\u00xx`, under the public wire package's `v2` encoding profile. A canonical file holds that text and
one newline. Reading a card and writing it again is a fixed point; a card authored by hand MAY be laid
out in any way, and its canonical form is the form it is written back in.

### 2.3 The card's hash

A card's **hash** is the content address of its canonical wire form: `sha256:` followed by the 64
lower-case hex digits of SHA-256 over the UTF-8 bytes of the canonical text (without the trailing
newline). It is computed through the public content-address package (`ContentAddress.ofValue` under
the `v2` profile), not restated here; the suite holds that an independent SHA-256 over the canonical
bytes gives the same digest. Only a card that keeps every rule of §12.1 has a hash.

Two consequences follow. The hash does not move when a card's text is laid out differently, and it
moves when anything the card says changes, so a card is cited by `(id, version, hash)`: the version
names the edition, the hash proves it.

## 3. Identity

### 3.1 Members

| Member | Required | Value |
|---|---|---|
| `id` | yes | the method's stable id: a lower-case letter, then lower-case letters, digits, `.`, `-` and `_` (no `:`) |
| `version` | yes | three dot-separated numbers; a new definition hash is a new version |
| `definitionHash` | yes | `sha256:` and 64 lower-case hex digits: the definition the card describes |
| `binding` | yes | `kernel` or `routine`: what the definition hash names (§3.2) |
| `package` | yes | the id of the package that implements the method and ships the card |
| `determinism` | yes | `Pinned`, `SeededReplayable` or `HostRounded` (§3.3) |
| `exactness` | no | `Pinned` or `HostRounded`: the bound kernel's own class, when it declares one |

### 3.2 Binding

When `binding` is `routine`, the card describes a **registered routine** and its `id`, `version` and
`definitionHash` are the registration's own identity, read from the registration and never re-derived.
A registration's validation record, status and derivation stay in the registry: the card adds what the
registry leaves opaque — the meaning and the reading rules — and cites the rest. When `binding` is
`kernel`, the definition hash is the pinned kernel's definition, as the kernel's registry states it.

### 3.3 Determinism and exactness

- `Pinned`: the same call over the same data gives the same result on every host.
- `SeededReplayable`: the method is stochastic, and a call that names the same seed replays the same
  result. A `SeededReplayable` card MUST name its seed argument (§6.5).
- `HostRounded`: the result is deterministic up to the host's floating-point rounding; a reader
  compares results at the reported precision.

`exactness` is a kernel's class, carried as the kernel's registry states it (`Pinned` or
`HostRounded`). Determinism MUST NOT claim more than the kernel's exactness: a card bound to a
`HostRounded` kernel is `HostRounded`, and a card bound to a `Pinned` kernel is `Pinned` or
`SeededReplayable`. Seeding is a property of the method above its kernels, not a third exactness.

## 4. Meaning

| Member | Value |
|---|---|
| `summary` | one paragraph a reader who is not a statistician can follow: what the method does. It is the tool's description. |
| `answers` | the question the method answers, as a question |
| `assumes` | what the method assumes of the data, one item each |

## 5. Applicability

### 5.1 Conditions

A **condition** is `{ name, statement, remedy, check? }`. `name` is an identifier — an upper-case
letter, then letters and digits — and is what a refusal carries; `statement` is the condition in one
line; `remedy` says what to repair in one line. Names are unique across a card's preconditions, its
evaluator's refusals (§6.6) and its judgement (§5.4), and MUST NOT be one of the specification's own
refusal names (§12.2).

### 5.2 Preconditions and their checks

`preconditions` lists the conditions a call and its data must meet. A precondition MAY carry a `check`,
which the validator tests against the data profile (§6.4); one without a check is stated for the model
and refused only by the method's evaluator, by its name. The checks are a closed set:

| `kind` | Members | Met when |
|---|---|---|
| `minRows` | `rows` (≥ 1) | the data has at least `rows` rows |
| `minRowsPer` | `parameter`, `factor` (≥ 1) | the data has at least `factor` rows per unit of the named integer argument (not tested when the argument is unset and has no default) |
| `minColumns` | `role`, `columns` (≥ 1) | the role binds at least `columns` columns |
| `maxMissingPercent` | `role`, `percent` (0–100) | no column the role binds is missing in more than `percent` per cent of rows |

### 5.3 When it does not apply

`doesNotApply` lists the situations the method is wrong for. `alternatives` lists
`{ method, preferWhen }`: another method and when to prefer it.

### 5.4 Choice

`choice` is `{ "kind": "Mechanical" }` when the data decide whether the method applies, or a
**judgement**:

```json
{ "kind": "Judgement", "parameter": "k", "evidence": "exploration",
  "name": "KChosenWithoutExploration", "statement": "…", "remedy": "…" }
```

A judgement is proposed by the assistant and decided by a person. The card names the argument the
judgement fixes (`parameter`) and an optional string argument (`evidence`) that carries the reference
of the exploration the decision was read from. A call that sets `parameter` and not `evidence` is
refused by the judgement's `name`. The `statement` says what exploration the card asks for.

## 6. Signature

### 6.1 Tool name

`toolName` is the tool the card becomes: a lower-case letter, then lower-case letters, digits and `_`,
at most 64 characters.

### 6.2 Arguments

`parameters` lists the call's arguments, in the order a tool definition presents them. Each is
`{ name, meaning, type, …, required, default? }`, where `name` is a lower-case letter then letters and
digits (and not `roles`, which the data contract takes). The types are a closed set:

| `type` | Range members | Value |
|---|---|---|
| `integer` | `minimum`, `maximum` (inclusive, optional) | a JSON integer |
| `number` | `minimum`, `maximum` (inclusive, finite, optional) | a JSON number |
| `boolean` | — | `true` or `false` |
| `string` | `admissible` (optional) | a non-empty string, one of `admissible` when it is given |

A required argument has no default; an optional one MAY have a default of its type, inside its range.

### 6.3 The data contract

`roles` lists how a call binds columns of the data, each `{ role, meaning, required, many, levels? }`.
The roles are a closed set — `features`, `weight`, `group`, `id`, `wave` — each declared at most once.
A role with `many: true` binds a non-empty list of column names, otherwise exactly one. `levels`
restricts the measurement levels the role admits, from `numeric`, `ordinal`, `nominal` and `binary`;
absent, every level is admitted. A call binds roles in one member, `roles`, an object from role to
column name or names.

### 6.4 The data profile

The validator never reads the data. It reads the host's **profile** of it:
`{ "rows": n, "columns": [ { "name", "level", "missingPercent" } ] }`, where `missingPercent` is the
whole percentage of rows with no value. The checks of §5.2 and the levels of §6.3 are tested against it.

### 6.5 Seed

`seed` names the argument that carries the seed. It is present exactly when the card is
`SeededReplayable`, and names a required integer argument.

### 6.6 The evaluator's refusals

`refusals` lists the conditions the method's evaluator may refuse a call by, beyond the
preconditions: things only running the method can find (it did not converge, the design is singular).
They carry no check.

## 7. Outputs

### 7.1 Tables

`tables` lists `{ name, meaning, columns }`, each column `{ name, meaning }`, in the order the result
carries them.

### 7.2 Diagnostics

`diagnostics` lists `{ name, meaning, healthy, bands? }`. `healthy` states the healthy range and what
outside it means, in prose. `bands` makes the reading checkable: a list of
`{ atLeast, reads, healthy }`, highest bound first, each bound strictly below the one before. A value
reads as the first band whose `atLeast` it reaches; a value below every band has no reading.

### 7.3 Warnings

`warnings` lists the warnings the method may raise, verbatim. A result carries only these.

## 8. Interpretation

| Member | Value |
|---|---|
| `rules` | how to read the outputs, one rule each |
| `say` | templates of what may be said. A `{name}` slot names an argument, a diagnostic or a table of the card; a template carries no figure of its own, so every number reaches the reader from the result, through a slot |
| `neverSay` | what must not be claimed |
| `epistemicRung?` | optional epistemic ceiling of claims the method's outputs warrant, from the totally ordered lattice `observation` < `comparison` < `association` < `quasiExperimental` < `causal`. Omitted on wire when undeclared; an undeclared card resolves fail-safe to `observation` (never `causal`). When declared, Generator 4 carries `epistemicRung` inside the result envelope's `interpretation` block |

## 9. Presentation

`blocks` lists the default presentation blocks (chart kinds, tables) by name. `baseCard`, when present,
says what base the result is read over.

## 10. Examples

`examples` lists `{ title, call, result, explanation }`: a call as the tool receives it (an object), the
result as a reader sees it, and how it is read. Examples are never in the prompt fragment; a host's
describe surface answers them on demand.

## 11. Binding by citation

This specification depends on no package that ships cards or consumes them; they take it. A card
binds to its surroundings by reference only:

- **A registered routine.** A routine registry records a routine by `(id, version, definitionHash)`,
  with a validation record and an optional derivation. A card for a registered routine has
  `binding: routine` and carries those three values as its identity, read from the registration. The
  registration is read as the card's identity part, and the card's identity is the registration's by
  construction: the two cannot name different definitions without the definition hash showing it.
- **A kernel's exactness.** A kernel registry marks each kernel `Pinned` or `HostRounded`; the card
  carries the class as `exactness` and keeps its determinism within it (§3.3).
- **A result's method.** When an output is recorded as a Fact, its method field is the Fact wire's
  `computed` method — operation = the card's id, version = the card's version, and the parameter hash
  (§13.4) — and the data's vintage is the Fact's input. The public Fact package's `MethodRef.Computed`
  and `Evidence` are what the library builds; this text does not restate their rules.
- **The content address.** A card's hash and a call's parameter hash are the public content-address
  package's digests (§2.3).
- **A method tool registry.** A host that offers methods to an assistant registers cards, one tool per
  registered card. Its method profile is the prompt fragments of the registered cards, so the profile
  and the tool list are one list; a call goes through the validator before the method runs, and the
  result goes back as the result envelope.

## 12. Rules and refusals

### 12.1 What a well-formed card keeps

A card that reads (§2.2) MUST also keep these rules; one that breaks any is refused as `CardInvalid`
with the path, and has no hash:

1. The identity's id, version and definition hash are spelled as §3.1 says.
2. Determinism stays within the bound kernel's exactness (§3.3).
3. Condition names are identifiers, unique across the card, and none is a name of §12.2.
4. A check names an integer argument (`minRowsPer`) or a declared role (`minColumns`,
   `maxMissingPercent`) and keeps its bound (§5.2).
5. A judgement names an argument of the card, and its evidence is an optional string argument (§5.4).
6. The tool name and argument names are spelled as §6.1 and §6.2 say; arguments and roles are each
   declared once; a required argument has no default; a default is of its type and inside its range;
   bounds are finite and ordered.
7. A `SeededReplayable` card names a required integer seed argument, and no other card names one (§6.5).
8. An evaluator's refusal carries no check (§6.6).
9. Table and diagnostic names are unique, and bands are finite and highest first (§7.2).
10. Every slot of a `say` template names an argument, a diagnostic or a table, and no template carries
    a figure outside a slot (§8).

### 12.2 The specification's own refusal names

These names belong to the specification; every validator answers them, and no card declares them.

| Name | Refused when |
|---|---|
| `Malformed` | a text or a value does not read (§2.2) |
| `CardInvalid` | a card breaks a rule of §12.1 |
| `UnknownArgument` | the call carries an argument the signature does not declare |
| `MissingArgument` | a required argument is absent |
| `ArgumentMistyped` | an argument is not of its type, or the call is not an object |
| `ArgumentOutOfRange` | a number is outside its argument's range |
| `ArgumentNotAdmitted` | a string is not one of its argument's admissible values |
| `UnknownRole` | the call binds a role the card does not declare |
| `MissingRole` | a required role is unbound |
| `RoleArity` | a role binds one column where it takes a list, or the reverse |
| `UnknownColumn` | a bound column is not in the data profile |
| `RoleLevelNotAdmitted` | a bound column's level is not one the role admits |
| `FragmentOverBudget` | a prompt fragment's fixed lines alone exceed the declared budget |
| `EnvelopeInvalid` | a run hands the envelope generator something the card does not describe |

A refusal is `{ name, remedy, at }` (`schemas/v1/refusal.schema.json`): the name the caller repairs
by, what to do, and where in the call, the data or the card.

## 13. What is generated from a card

Every artefact is a JSON object of the family, written canonically (§2.2), carrying
`"card": { id, version, hash }`. Only a well-formed card is generated from.

### 13.1 The tool definition

`{ family, kind: "toolDefinition", card, name, description, inputSchema }`. `name` is the tool name;
`description` is the summary, then `It answers:` and the question. `inputSchema` is a JSON Schema
object: one property per argument in the signature's order (its `type`, its meaning as `description`,
its range as `minimum` / `maximum` or `enum`, its `default`), then `roles`, an object with one property
per declared role (a string, or an array of strings with `minItems: 1`; the admitted levels appended
to its description) and the required roles; `required` lists the required arguments, then `roles` when
any role is required; `additionalProperties` is `false` at both levels.

### 13.2 The prompt fragment

`{ family, kind: "promptFragment", card, tool, budget, omitted, text }` — the card's entry in a method
profile. `text` is lines joined by a newline, in this order: the header
(`<tool> (<id> <version>): <summary>`); `Answers:`; `Assumes:`; `Applies when:` (the preconditions'
statements); `Does not apply when:` (the cases, then `prefer <method> when <case>` for each
alternative); `Choice:`; `Rules:`; `Say:`; `Never say:`; and the footer
(`Worked examples: describe <id>.`). Items of one line are joined by `; ` and closed by one full stop.

`budget` is the declared size in UTF-16 code units (default 1600). The header and the footer are always
kept; if they alone exceed the budget the fragment is refused `FragmentOverBudget`. The other sections
are considered in this priority — answers, applies when, choice, never say, rules, say, does not
apply, assumes — and each is kept when it still fits; `omitted` names those that did not, in text
order. The examples are never in the fragment.

### 13.3 The validator

The validator takes a card, a data profile (§6.4) and a call, and either admits the call, resolving it,
or refuses it with every refusal it finds, in this order: unknown arguments; then each declared
argument in signature order (missing, mistyped, out of range, not admitted); then the roles (unknown
roles; then each declared role: missing, arity, unknown column, level); then — only when the arguments
and roles drew no refusal — the checked preconditions in card order, each refused by its name with
`at: "data"`; then the judgement (§5.4).

An admitted call **resolves** to `{ "arguments": { … }, "roles": { … } }`: every argument in signature
order, an omitted argument taking its default and an omitted one with no default left out, a `number`
written as a number; each bound role in data-contract order. Two calls that resolve alike are the same
call.

### 13.4 The result envelope

A host that has run a method hands the generator the **run**: the call as made, the data profile, the
data's vintage (a content hash, `<algorithm>:<hex>`), the result tables (rows of cells in the card's
column order), the diagnostic values and the warnings raised. Each table and diagnostic names the
**kind** it is recorded as: `fact`, or the name of a quantity kind the host declares. The run is refused
`EnvelopeInvalid` when it names a table, diagnostic or warning the card does not declare, a row of the
wrong length, a cell that is not a string, integer, finite number or boolean, or a vintage that is not a
content hash; its call is validated (§13.3) and refused by the validator's names.

The envelope is `{ family, kind: "resultEnvelope", card, method, determinism, call, tables,
diagnostics, warnings, interpretation }`:

- `method` is the one method every output in the envelope carries: `operation` (the card's id),
  `version`, `card` (the card's hash), `paramHash` — the content address of the resolved call —
  `vintage`, and `fact`, the same method in the Fact wire's spelling
  (`{ kind: "computed", operation, version, paramHash }`) with `inputHashes: [vintage]`.
- `call` is the resolved call.
- `tables` carry their columns' names and their rows; `diagnostics` carry the value, the card's
  `healthy` prose and, when the card has bands, the band's `reads` and `withinHealthy`.
- `interpretation` attaches the card's rules, templates and prohibitions unchanged.

The numbers are in the envelope and nowhere else: the prose it attaches carries slots, never figures
(§8, §12.1 rule 10).

## 14. The corpus and conformance

`card-fixtures/` holds one directory per card. Each holds three authored inputs — `card.json`,
`vectors.json` (validator vectors: a name, a data profile, a call, and the refusal names it must draw,
in order, none for an admitted call) and `run.json` (a run, §13.4) — and the four generated artefacts:
`tool.json`, `prompt.json`, `validation.json` (the validator's verdict on each vector: the resolved call
and its parameter hash, or the refusals) and `envelope.json`. The corpus holds at least one card per
determinism class, and negative vectors for an argument out of range, a missing role, a breached
precondition and a judgement made without its exploration.

An implementation conforms when, for every card directory, it reads the card, computes its hash, and
generates the four artefacts byte for byte equal to the committed files; when every vector draws
exactly its named refusals; and when every corpus file validates against its schema.

## 15. Versioning

The family `method-card/v1` names this text's wire form. A change that makes an existing card invalid,
changes an existing card's hash or changes a generated artefact's bytes is breaking; through `0.x` it
advances the package's minor version, and from `1.0` its major. The family advances only at a major.
