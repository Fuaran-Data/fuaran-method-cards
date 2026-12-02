# Card fixtures

The corpus (METHOD_CARD.md §14): one directory per card. Each holds three authored inputs and the four
artefacts the library generates from them, committed so the gate can regenerate them and compare byte
for byte.

| File | Authored or generated | Holds |
|---|---|---|
| `card.json` | authored | the card, laid out for reading; its canonical form is what the hash is over |
| `vectors.json` | authored | validator vectors: a data profile, a call, and the refusal names it must draw |
| `run.json` | authored | a run of the method: the call, the data profile, the vintage, the numbers |
| `tool.json` | generated | the tool definition |
| `prompt.json` | generated | the prompt-fragment entry at the default budget |
| `validation.json` | generated | the validator's verdict on every vector |
| `envelope.json` | generated | the result envelope of the run |

| Card | Determinism | Binding |
|---|---|---|
| `kmeans` | `SeededReplayable` | a registered routine; the worked example, with a judgement (the choice of k) |
| `weighted-mean` | `Pinned` | a pinned kernel |
| `linear-trend` | `HostRounded` | a host-rounded kernel |

The data are generic and the definition hashes and vintages are digests of placeholder descriptions:
the corpus pins the format, not a method's numbers.

To regenerate after a deliberate change, run the suite with `METHOD_CARDS_REGENERATE=1`, read the diff,
and commit the artefacts with the change that moved them.
