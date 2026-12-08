# Script warnings — novelty and stakes, for StorybookFarm narrative

Adapted from Storyloom's `tools/qc_script.py` novelty/stakes warnings
(Instagram review techniques: Illusion of Novelty, @quinn.tests.ai, 2026-12-05;
Dopamine Addiction Loop, @many.talks.biz, 2026-12-04).
The unit here is a **quest beat** — one quest step, one dialogue exchange, one
story-arc chapter — instead of a documentary chapter. A quest is a beat:
stakes → big question → head fake → payoff.

## The rule, first

**Warnings only. This never fails a gate, never blocks a build, never loosens
a gate.** A warning says a quest beat reads flat, not that it is wrong.
Story truth comes first: a reveal has to be in the text, and a shocking
claim still needs its source in the game. Nothing here rewards hype.

Apply it by hand over the text (quest intros, dialogue, the six-arc story
chain, the trailer script, the store-page pitch) and answer the warnings in
the writing — do not add code that auto-rewrites anything.

## Novelty — four signals

A beat carries novelty when it has **at least one** of these. A number in
the text counts as proof.

| Signal | What it looks like in a quest | Signal words to look for |
| --- | --- | --- |
| **New reveal** | Something the player has not seen before: a new place, a first, a hidden thing | new, first, never before, revealed, discovered, hidden |
| **Contrast vs player belief** | The quest turns on what the player assumed | but, however, yet, instead, wrong, actually, "everyone thinks…" |
| **Urgency** | There is a reason to act now, not later | now, urgent, running out, too late, before the frost / before the season turns |
| **Proof** | A concrete fact: a number, a measured yield, the ledger, the map | measured, counted, the ledger shows, the map says, a number (coins, days, beds, yields) |

**Warn when:** a quest beat carries **no novelty signal at all**.
A beat with nothing new is a list of errands, and the fix belongs in the
writing (or in the picture: show the new thing), not in a louder font.

## Stakes — five elements

A beat holds through **character, risk, urgency, a big question and a head
fake**.

| Element | What it looks like in a quest |
| --- | --- |
| **Character** | A named NPC is at stake, or "we" / the valley itself. If nobody is named, the valley is the character. |
| **Risk** | Something can be lost: the harvest, the seeds, the cabin, a friendship, the vault. |
| **Urgency** | Same as above — a reason to act now. |
| **Big question** | A question the player carries in their head: "what is in the vault?", "who took the seed?", "why did the river stop?" |
| **Head fake** | The plausible guess, then the turn that breaks it: the player believes X, then learns it was Y. |

**Warn when:** a quest beat carries **no stakes element at all**.
A beat with nothing at stake is a chore list, and the fix is a named
character with something to lose — not a bigger reward number.

## How strict, per unit

- **A story arc / chapter** (one of the six arcs) warns on **any missing
  signal**: an arc is long enough to carry them all, so a gap is a gap.
- **A single quest beat** warns only when it carries **no novelty signal at
  all, or no stakes element at all**. Warning on every missing signal would
  warn on every beat, which is noise, not a gate.

## Worked example (fictional — do not treat as game fact)

> *Old Marta asks for 6 pumpkins. The cellar is dark. Everyone thinks the
> frost took the seeds. But the ledger shows Marta sold them to the trader —
> and the trader is leaving before dawn.*

- New reveal: "the ledger shows" (proof) + the hidden sale.
- Contrast: "everyone thinks… but…".
- Urgency: "leaving before dawn".
- Character: Marta, the trader. Risk: the seeds, the harvest.
- Big question: why did Marta sell them?
- Head fake: the frost was the plausible guess; the sale is the turn.

## Where to use it

1. **One quest chain first** — run the two checklists over it, one page of
   notes, no code.
2. **The trailer script** — every beat of the trailer is a quest beat; the
   same checks apply.
3. **The store-page pitch** — the farming life-sim genre is crowded; the
   pitch needs a "new" angle, not more features.

## What this is not

- Not a gate: it never blocks a commit, a build or a release.
- Not a rewrite tool: it does not change dialogue, quests or arcs by itself.
- Not a replacement for the repo's own discipline: `Docs/DEVELOPMENT_WORKFLOW.md`
  (failing test first for behaviour changes, additive wire changes, honest
  verification) stays the working contract. The "loosen hard rules" tip from
  the Fable 5.2 reel is **rejected** — it conflicts with this project's
  discipline.
- Not a fact about the game: the example above is invented to show the
  pattern. Real warnings must be run over the real quest text in
  `Server/` (quest chains live in `Npcs.cs`, chained by `PrerequisiteId`).
