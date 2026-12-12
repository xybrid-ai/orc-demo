# Trola's night watch

The scene opens on the road. Press Space to skip the walk. Trola asks why you
have come after dark. Choose Trade, Work, Shelter, A message or Passing through.
Vesper offers advice. Click a reply or [answer aloud](voice-input.md).

Each business has four questions. An evasive first answer may prompt an extra
question. Plain answers earn trust, and bold answers can backfire when patience
is two or lower. Praise and questions about camp help once while Trola is
receptive. A bribe or a repeated move costs one patience. Standing moves return
to the same question.

## Entry and refusal

The verdict uses the patience you have earned up to the last question. A plain
answer needs three points. A joke earns a warmer invitation at four or five.
An evasive last answer or exhausted patience leads to a calm refusal.

A messenger must identify the sender up front or when pressed. Handing over
the letter, reporting on the road and agreeing to wait under guard cannot
replace identification. Once the gate opens, **Thank him** and **Ask for advice**
are each available once. **Enter camp** plays Trola's farewell, the walk and an
ending card for the chosen business. On a friendly passing-through route, Trola
offers his fire before the escort takes the player north.

An explicit threat immediately ends the encounter at any patience, including
after admission. The gate closes, Trola strikes and **Try again** starts a fresh
encounter. To test this in the Editor, open F4 and switch **Decisions** to
built-in routes to reveal the red test button. Speech previews and recalled
hints always omit threats.

## Editing and checking the tree

[The JSON asset](../Assets/XybridAvatarDemo/Scenarios/TrolaNightWatch.json)
supplies the questions, responses, standing moves, Vesper cues and endings.
The order of each question's options is its display order. The combination of
node ID and option ID identifies the choice for both clicks and d1. Change
the option's `read` text when changing what the answer means. Restart
`serve_decisions.py` after editing.

The [decision checks](decision-layer.md#verification) run the scene's C# line
source. They enumerate legal choices, caching the longest remaining route from
each state. They count business choices, replies, standing moves and actions
at the open gate. Idle dialogue, clarification requests and animation time
are excluded. The current maximum is 15 choices, including entry. The check
prints a replayable sequence of IDs. With the C# harness available, run

```sh
python3 tools/npc-quality/verify_decisions.py
```

Use `--adapter path/to/ScenarioChecks.dll` for another harness location, or
`--choice-only` to verify just the HTTP contract without Unity, .NET or a model.
