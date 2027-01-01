# Decisions

Design decisions that shaped `Fuaran.MethodCards`, newest first, with the reasoning that would have
to change for them to be revisited.

## 2027-01-01 — D11: the floor moves to Core 0.49.2, and the Fact floor stays; no address moves

**The floor.** `FuaranCoreVersion` moves from 0.48.0 to 0.49.2 (`Fuaran.Core.Wire`,
`Fuaran.Core.ContentAddress`), served by nuget.org, through its one property, as D6 set out. No source
changes: the library and its suites compile unchanged against the raised pin.

**`FuaranFactsVersion` stays at 0.6.0, and the restore graph holds one package at 0.48.0.** D8 and D9
moved the two floors together, so that every restore graph held one `Fuaran.Core` version. No Fact release
is built on Core 0.49.2: 0.6.0 and 0.7.0 both depend on the Core text and unit packages at 0.48.0. The wire
package depends on the text package at its own version, so text resolves to 0.49.2; only
`Fuaran.Core.Unit`, which nothing but the Fact package brings, stays at 0.48.0. That is safe here: the unit
package's source is identical at the two tags, and the build, the suite and the Fable parity suite pass
over the mixed graph. Waiting for a Fact release would buy one version number and no behaviour. A
pin on the unit package here, which this library does not use, would be a dependency added to hide the
mixture, so there is none. The next Fact release built on a later Core closes it.

**No address moves.** Between Core `v0.48.0` and `v0.49.2` no public member of the wire or content-address
packages moves, and none of the text, tree or unit packages below them. Three things change beneath that
surface. SHA-256 is the platform's on .NET, where it was Core's own body; that body still answers under
Fable, and Core holds the two to one answer. The guard before a canonical write walks a value once, where
it walked it three times, and reports the same first fault. And malformed text with a bare word beginning
with `n` that is not `null` is refused as a missing token, where it was refused as a null. The suite
regenerates the corpus on the new pin and compares it byte for byte with the committed one, and every card
hash and parameter hash stands; a stored address stays valid.

**The version: `0.5.0`, breaking by the dependency floor alone, as D8's `0.2.0` and D9's `0.3.0` were.**
`0.4.0` is released, so the change opens the next slot. The public surface is unchanged, but it names
`Fuaran.Core.JVal`, and the floor crosses Core 0.49.0, a breaking minor on its own line. A consumer of
`0.4.0` that pins Core below the new floor is refused at restore (NU1605), so the release is breaking, and
through the `0.x` line a breaking change advances the minor. The migration is to raise the `Fuaran.Core.*`
pins to 0.49.2 or later; `STABILITY.md` has the detail.

## 2026-12-19 — D10: `EpistemicRung` lattice on `Interpretation`, fail-safe `Observation` default, and Fact floor 0.6.0; `0.4.0`

**Why the ceiling belongs in Part 6 (`Interpretation`).** A method card already separates how a method is
called (`Signature`) and what numbers it emits (`Outputs`) from what its results warrant saying
(`Interpretation`: `rules`, `say`, `neverSay`). Downstream claim verifiers need a machine-checkable upper
bound on the strength of prose claims a method's outputs can support so that associative or descriptive
outputs cannot be narrated with causal verbs. Adding the five-rung totally ordered lattice
`EpistemicRung = Observation | Comparison | Association | QuasiExperimental | Causal` (wire tokens
`"observation"`, `"comparison"`, `"association"`, `"quasiExperimental"`, `"causal"`, aligned byte-for-byte
with the Fact wire specification's `EpistemicRung` tokens) as an optional `epistemicRung` member on
`Interpretation` places that ceiling beside `say` and `neverSay` without introducing a ninth card part or a
circular package dependency.

**Fail-safe `Observation` default and preserved card hashes.** `Interpretation.EpistemicRung` is optional
(`EpistemicRung option`). When `None`, `CardCodec.encodeInterpretation` and `ResultEnvelope.generate` omit
`"epistemicRung"` on wire, keeping every existing `card.json`, `envelope.json` and `CardHash` in
`card-fixtures/` byte-identical. `EpistemicRung.ofOption`, `EpistemicRung.ofInterpretation` and
`EpistemicRung.ofCard` resolve `None` fail-safe to `EpistemicRung.Observation` — never `Causal` — so an
unannotated legacy card cannot silently authorize comparative, associative, quasi-experimental or causal
claims. When `Some rung` is declared, it enters canonical `card.json` (moving `CardHash`, as any change to
what a card warrants should) and propagates into the `interpretation` object of `ResultEnvelope.generate`,
validated by `schemas/v1/interpretation.schema.json`.

**Floor and version: `0.4.0`.** `FuaranFactsVersion` moves from `0.5.0` to `0.6.0` (built on the same
`FuaranCoreVersion` `0.48.0`), and `<Version>` advances from the released `0.3.0` to `0.4.0` because
`Interpretation` gains a record field in F# and `Fuaran.Facts` crosses a minor floor on the `0.x` line.

## 2026-12-15 — D9: the floors move to Core 0.48.0 and Fact 0.5.0; no address moves

**The floors.** `FuaranCoreVersion` moves from 0.47.1 to 0.48.0 (`Fuaran.Core.Wire`,
`Fuaran.Core.ContentAddress`) and `FuaranFactsVersion` from 0.4.2 to 0.5.0, the Fact release built on
that spine: its package depends on the Core text and unit packages at 0.48.0, so every restore graph
holds one `Fuaran.Core` version. Both are served by nuget.org, through their one property each, as D6
set out. No source changes: the library and its suites compile unchanged against the raised pins.

**No address moves.** Between Core `v0.47.1` and `v0.48.0` no public member of the wire or
content-address packages moves, and nothing below them in the text, tree or unit packages changes. The
wire package's readers change in how they work and not in what they answer: the lossless document
reading keeps its open containers on an explicit stack, so its depth cap refuses by name where the
recursive reading could end the process; a null input is read as the empty text and refused at
position 0, where it threw; and the re-scan after a shape mismatch looks admitted tokens up in a set.
No answer to a non-null input moves, and the canonical writer and the content address are untouched.
The Fact release changes no public member and no byte of its own corpus. The suite regenerates the
corpus on the new pins and compares it byte for byte with the committed one, and every card hash and
parameter hash stands; a stored address stays valid.

**The version: `0.3.0`, breaking by the dependency floors alone, as D8's `0.2.0` was.** `0.2.0` is
released, so the change opens the next slot rather than riding one. The public surface is unchanged,
but it names `Fuaran.Core.JVal`, `Fuaran.Facts.MethodRef` and `Fuaran.Facts.Evidence`, and the floors
cross Core 0.48.0 and Fact 0.5.0, each a breaking minor on its own line. A consumer of `0.2.0` that pins
either below the new floor is refused at restore (NU1605), so the release is breaking, and through the
`0.x` line a breaking change advances the minor. The migration is to raise the `Fuaran.Core.*` pins to
0.48.0 or later and `Fuaran.Facts` to 0.5.0 or later; `STABILITY.md` names what else Core's minor can
cost a consumer that matches over its column types. No card address moves.

## 2026-12-13 — D8: the floors move to Core 0.47.1 and Fact 0.4.2; no address moves

**The floors.** `FuaranCoreVersion` moves from 0.46.0 to 0.47.1 (`Fuaran.Core.Wire`,
`Fuaran.Core.ContentAddress`) and `FuaranFactsVersion` from 0.3.0 to 0.4.2, the Fact release built on
that spine: its package depends on the Core text and unit packages at 0.47.1, so every restore graph
holds one `Fuaran.Core` version. Both are served by nuget.org, through their one property each, as D6
set out. No source changes: the library and its suites compile unchanged against the raised pins.

**No address moves.** Between Core `v0.46.0` and `v0.47.1` the wire package is unchanged, and the
content-address package and the text kernel below it change in doc comments only (the hash's home,
not its bytes). The corpus regenerated by its own tool on both pins is byte-identical to the committed
one, so every card hash and every parameter hash stands; a stored address stays valid.

**The version: `0.2.0`, breaking by the dependency floors alone.** The public surface of this package
is unchanged: the surface guard finds the build on the new floors identical to the released `0.1.0`
package's. But that surface names `Fuaran.Core.JVal`, `Fuaran.Facts.MethodRef` and
`Fuaran.Facts.Evidence`, and the floors cross Core 0.47.0 and Fact 0.4.0, each breaking on its own line.
A consumer of `0.1.0` that pins either below the new floor is refused at restore (NU1605), and must cross
two breaking dependency minors to take this release. So the release is breaking, and through the `0.x`
line a breaking change advances the minor: `0.2.0`. The migration is one line: raise the `Fuaran.Core.*`
pins to 0.47.1 or later and `Fuaran.Facts` to 0.4.2 or later. No card address moves. The floors are
recorded in `STABILITY.md`.

## 2026-12-12 — D7: validator and rule hardening, and Fable/Node execution parity

**Validator, rule, codec and envelope hardening.** Six soundness gaps in validation and rule checking
are closed without changing the wire format, schemas or corpus artefacts:

- `Check.MinRowsPer` multiplies factor and argument value in `int64` so a large integer argument
  cannot overflow 32-bit multiplication and bypass a row floor.
- `Check.MinColumns` counts distinct column names so repeating one column name cannot satisfy a
  multi-column floor.
- `Validator` checks for duplicate object keys in both top-level call arguments (including `roles`)
  and role bindings, refusing them as `Malformed` rather than silently taking the first entry.
- `Choice.Judgement` evaluates against resolved arguments (including defaults) as well as explicitly
  passed arguments, so a defaulted judgement parameter cannot bypass its evidence requirement;
  `Rules.check` forbids `parameter = evidence`.
- `Rules.check` rejects unclosed or nested `{` in interpretation templates so figures cannot hide
  behind an unclosed brace.
- `CardCodec.decodeParameter` rejects empty-string defaults (`""`), matching `minLength: 1` in
  `schemas/v1/signature.schema.json`; `Rules.check` refuses mismatched `ParameterType`/`DefaultValue`
  kinds and empty string defaults for cards constructed directly in F#.
- `Validator.decodeProfile` and `Validator.validate` enforce non-negative row counts,
  `0 <= missingPercent <= 100`, non-empty column names, and unique column names;
  `ResultEnvelope.checkRun` refuses duplicate table and diagnostic names.

**Fable/Node execution parity in the gate.** Superseding D6's note that the Fable leg compiled
without executing, `run.ps1` now removes `fable-out/` before every Fable pass, compiles the
`Fuaran.MethodCards.FableParity` suite (which references the library), and executes the generated
ESM bundle under `node`. Every gate pass now verifies corpus byte-equality and all hardening
invariants on both .NET and JavaScript.

## 2026-12-02 — D6: the normative text, the hash through the public content address, the four generators, and binding by citation

**The specification.** `METHOD_CARD.md` states the card in eight parts with their encodings, under the
family `method-card/v1`; `schemas/v1/` holds one JSON Schema per part, per generated artefact, for the
validator's verdicts and for the refusal, named by `manifest.json`; `card-fixtures/` holds one card per
determinism class (`Pinned`, `SeededReplayable`, `HostRounded`), the worked example being a k-means card
over generic data. The package keeps the name `Fuaran.MethodCards` and stays on the draft slot `0.1.0`.

**The frame cited, not restated: the public wire and content-address packages.** A card is a wire value
(`JVal`), read by the public wire package's strict reader and written by its canonical writer under the
`v2` encoding profile: members in declaration order, no whitespace. A card's hash is
`ContentAddress.ofValue v2` over that value — the one implementation of a content address — and the text
says only what it is, never how SHA-256 or the escape rules work; the suite cross-checks it against an
independent SHA-256 of the canonical bytes. A call's parameter hash is the same address over the resolved
call, so two calls that differ only by an argument left to its default, or by member order, are one call.
Declaration order rather than sorted members, because the order the text states the parts in is the
order a reader meets them, and the writer that keeps it is already the public profile.

**Dependencies added, all from nuget.org, all Fable-clean and shipping their sources for a Fable
consumer** (D2 named them as the only admissible additions): `Fuaran.Core.Wire` and
`Fuaran.Core.ContentAddress` at 0.46.0, one version property for the producing repository
(`FuaranCoreVersion`); and `Fuaran.Facts` at 0.3.0 (`FuaranFactsVersion`), so that a result envelope's
Fact projection is the Fact package's own `MethodRef.Computed` and `Evidence`, and a vintage is checked
by its `InputHash.isContentHash`. Each pin is a version the registry serves; the Fact package depends on
the same spine version. (D8 raises both floors, to 0.47.1 and 0.4.2; D9 to 0.48.0 and 0.5.0;
D10 the Fact floor to 0.6.0, and D11 the spine floor to 0.49.2.)

**Identity is shared with a routine registry by construction.** A card with `binding: routine` carries
the registration's `(id, version, definitionHash)` as its identity part, read from the registration;
the registration's validation record, status and derivation stay in the registry. The card adds the
meaning and the reading rules the registry leaves opaque. Nothing here depends on a registry.

**A kernel's exactness is carried, not re-derived.** `exactness` holds a kernel registry's own class,
`Pinned` or `HostRounded`, and a card's determinism may not claim more than it. `SeededReplayable` is a
determinism class of the method above its kernels — stochastic, replayed from the seed the call names —
not a third exactness; a seeded card names a required integer seed argument.

**How a method tool registry consumes cards.** One tool per registered card: the tool definition is
generated from the card, the method profile is the registered cards' prompt fragments, so the profile is
also the tool list; every call passes the validator before the method runs; the result returns as the
result envelope. The examples are left to a describe surface and never enter the prompt.

**An output's kind is carried by name.** Every output is recorded as `fact` — bound to the Fact package
as above — or as a quantity of a kind the host declares, by name. The generator checks the name's
spelling, not that the kind exists: a quantity reference kind is the host's, and this package binds to
none it cannot cite.

**Not a cohort member, on the Fact package's reasoning.** The package versions on its own line: a
specification's version says when the specification changed. It takes the spine packages as any
consumer does, by a pin, and does not move when they do (D4 stands).

**The suite validates the schemas with its own validator, for exactly the keywords the schemas use.** A
JSON Schema library would be a test dependency for a check this small; the suite instead implements the
keywords used (`type`, `properties`, `required`, `additionalProperties`, `items`, `enum`, `const`,
`minimum`, `maximum`, `minLength`, `minItems`, `pattern`, `$ref`, `$defs`, `oneOf`) and refuses any schema
that uses another, so an unimplemented keyword cannot read as a pass. It also holds that the schemas and
the codec refuse the same broken cards.

**The Fable leg compiles; it does not yet compare values across hosts.** The library, its three package
dependencies included, compiles under Fable on every pass (D5). Running the generated JavaScript and
comparing its output with the .NET corpus needs a JavaScript runtime stage in the gate, which is a change
to `run.ps1` this landing does not make; until it is made, cross-host agreement rests on the canonical
writer's and the content address's own cross-host conformance.

**The prompt fragment's size.** 1600 UTF-16 code units by default, a unit both hosts count alike; the
header and the describe line are always kept, and the other sections are kept in a declared priority
while they fit, the omitted ones named in the entry.

## 2026-11-09 — D5: the Fable leg is a gate stage from the first commit

The prompt fragment and the validator run in a browser host, so the library must compile under Fable,
and a library that is Fable-clean by intention and not by check drifts the first time a .NET-only API
is convenient. `run.ps1` compiles the library with the pinned Fable tool into an ignored directory on
every pass. The leg compiles; it does not yet compare values between hosts, which is added with the
generators.

## 2026-11-09 — D4: publication is a tag, under Trusted Publishing; not a version cohort member

A `v*` tag push runs `.github/workflows/publish-packages.yml`: the gate, then `dotnet pack` of the one
project into a repository-local directory, then a push to nuget.org under Trusted Publishing (OIDC).
A branch push reaches nothing. The package id is guarded in the workflow: anything but
`Fuaran.MethodCards.*` refuses the whole push. The version is `<Version>` in `Directory.Build.props`
at the tagged commit. Registering the nuget.org policy and pushing the tag are deliberate acts taken
once the normative text, the schemas, the library and the corpus are in. The package versions on its
own line and is not a member of any cohort of packages that version together: a specification's
version says when the specification changed, nothing else.

## 2026-11-09 — D3: the publication-boundary sweep bans by digest, and sweeps commit messages

This repository is written inside a private body of work it must not describe, and it is public from
its first commit, so a gate that listed the banned vocabulary in clear would publish the one thing it
exists to withhold. `gates/banned-terms.sha256` holds SHA-256 digests of the lower-cased terms; the
sweep hashes every token of every tracked file (and each token's parts and prefixes) and refuses a
match. Two patterns that disclose nothing are matched in clear: a work-item reference and an absolute
developer path. Commit messages are swept with the same rules and are part of the verdict, because a
publication carries its history; a hit in an unpushed message is fixed by rewriting it before the push.

## 2026-11-09 — D2: no dependency at the cut; at most the public wire, content-address and Fact packages later

The library is `FSharp.Core` plus `Fable.Core`. Nothing that ships a card or consumes one is a
dependency of this repository at build time, in either direction of the arrow a reader might expect:
the packages that implement methods take this one. When the card type's hash and the result envelope
are written, the library may take the public wire and content-address packages it cites (so a card's
hash is the content address of its canonical wire form, computed by the one implementation rather than
restated) and the public Fact package (so a result envelope's `method` is a Fact's method field when
the output is a Fact), and nothing else.

## 2026-11-09 — D1: a public repository of its own, Apache-2.0 from the first commit

The specification is its own repository rather than a document inside the package that first needed
it, because more than one package ships cards and they cannot depend on each other. It is public and
Apache-2.0 from its first commit and uses generic vocabulary only: it names no consumer, client or
product, and its worked example is a k-means card over generic data. The baseline from the first commit
is the one every new repository here starts with: `global.json` at SDK 10.0.203 rolling forward by
feature, every project on `net10.0`, Fantomas and Fable pinned in the tool manifest, `.editorconfig`,
`run.ps1` and `verify.ps1`, and `gate-reads.json` naming the schemas and the corpus.
