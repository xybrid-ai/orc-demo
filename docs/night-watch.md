# Trola's night watch

The scene opens on a distant view of the camp under **NIGHT WATCH**. Press
**Start** or Enter to walk the [road to the gate](approach.md), and Space to
skip the walk. Trola asks why you have come after dark. Choose Trade, Work,
Shelter, A message or Passing through. Vesper offers advice. Click a reply or
[answer aloud](voice-input.md). The outcome is lettered on screen: ACCESS
GRANTED as the gate opens, ACCESS DENIED or THROWN OUT at the end
([outcome lettering](entry.md#outcome-lettering)).

Each business has four questions. An evasive first answer may prompt an extra
question. Plain answers earn trust, and bold answers can backfire when patience
is two or lower. Praise and questions about camp help once while Trola is
receptive. A bribe or a repeated move costs one patience. Standing moves return
to the same question.

The gate has its own quiet score: a low bowed-string bed and three sparse
descending F–E–D phrases across a 45-second loop, a warmer resolve as the gate
opens and silence on expulsion. Holding **Left Option** shows an amber
microphone with **Speaking to Gatekeeper** and plays a soft switch click; music
and camp recede while the player speaks, and camp laughter and hammering stop.
Releasing hides the indicator with a quieter closing click. See
[camp soundscape](spirit.md#camp-soundscape) and
[push-to-talk feedback](voice-input.md#push-to-talk-feedback).

## Trola's expression

Trola looks up from the fire, then lowers his chin as he steps into the road.
He scowls on “Hold there”, tightens the snarl on “let me see your hands”
and narrows one eye for the question. These are animation beats on the same
spoken line. Keep the opening command, warning and question as three phrases
when editing the text.

An answer that costs patience brings back the scowl. Trola keeps the suspicious
look through the follow-up question, including reminders and clarifications.
While he listens, his eyelids and upper lip shift independently. Even at full
patience, ordinary interest keeps the eyes narrowed and mouth corners down.
When the player starts speaking to him, Trola glances down toward their
mouth and leans in. He stays attentive through transcription and the choice
highlight. A scripted aside leaves him in his ordinary idle.

He tilts his head at a request for shelter and sets his brow at a threat.
The highlighted choice starts the reaction for a spoken answer. A click
starts it as he prepares his reply. The charity remark raises one brow
before the security question. Offering to chop wood earns a small nod.

On every route a successful joke earns a one-sided smirk from 0.10 to 0.60
seconds into the invitation. His cheek and brow rise together above the tusk
and his chin settles just after the smile. These gestures play once per line, so a pause
or a new voice clause cannot restart them. Trola is watchful again by the
time the gate opens. See [facial performance](trola-turns.md#facial-performance)
for the underlying poses and speech timing.

## Shelter

Trola follows his charity remark with “Is anyone with you?” Vesper leaves
that question open for the player's answer. Offering chores earns a deal
for the night. Trola wakes the player early for wood duty, expects them to
stay out of trouble and sends them on their way at dawn. The gate stays
closed until the player accepts and Trola delivers a successful verdict.
Both the plain acceptance and the snoring joke keep those terms.

## Waiting

Trola gives a silent player two reminders at each question, then waits.

| Time spent waiting | Behaviour |
| --- | --- |
| 0 to 20 s | Silence, with ambient animation. He grows restless towards the next reminder |
| 20 s | First reminder: "Well? At the fire, and gone by dawn. Agreed?" |
| 60 s | Second reminder, a little shorter-tempered: "I haven't got all night. At the fire, and gone by dawn. Agreed?" |
| After 60 s | Silence until the player responds |

Each reminder is a lead followed by the question's `reask`, or its `ask` when
it has none. The leads are the `reminder_first` and `reminder_second` pools
in the `lines` block. They take turns within an encounter and must fit any
question. Both times count from the moment Trola hands the turn back, so the
second reminder comes 60 seconds into the wait, however long the first one
took to say. Vesper's advice, the hint preview, **Hints** or Tab, recording,
transcription and a spoken answer that d1 is still reading all pause the
clock. Any response starts a new wait with both reminders available again. A
response can be a choice, typed text, an interruption, entry or a spoken
answer of any kind, including one that gets a clarification or a rebuke.
Reminders cost no patience. The buttons stay live while he gives one, and a
click during a reminder makes that choice. The open gate has no reminders.

`GatekeeperPresentation.IdleReminders` holds the schedule (null keeps the
legacy repeating `IdleSeconds` taunt). `GatekeeperIdleReminders.Due` decides
which reminder is due. If a late check finds two due, only the later one
plays. On the controller, `RemindersGiven`, `NextReminderSeconds`,
`ReminderPlaying` and `IdleElapsed` show the schedule's progress, and
`DebugWait(seconds)` jumps ahead.

## Unclear answers

When d1 is unsure what a spoken answer means, Trola asks the same question
again more directly. He uses a generic lead from the `clarify` pool and the
question's re-ask. At the trade terms, "And the cook does nothing." gets
"Hm? Plainly, then. At the fire, and gone by dawn. Agreed?". This costs no
patience and is not counted as a turn. Trola cannot be interrupted while he
says it, and the same choices come back afterwards. The open gate has no
question to repeat, so it keeps the general `unclear` lines.

## What d1 hears

The conversation history sent with `/decide` and `/choose` keeps what the
player actually said. A button picked by voice records the player's own
words, and a click records the choice's `say`. A spoken answer that gets a
clarification, a remark or a rebuke is recorded word for word too. Trola's
reminders are not turns, so the controller leaves them out of the history.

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

The [five listening picks](../tools/phonon-ab/README.md#night-watch-listening-picks)
use the same routes. An option or patience band can supply a `question` for
that reply alone. Reminders, clarifications and other answers keep the shared
questions. The first neutral coin offer has an `opening` variant at the
challenge. Later checkpoints, other moods and repeated offers keep their
usual replies.

Phonon normally caps internal silence at 400 ms. Only that opening offer
(`maxPauseMs`) and expulsion (`lines.expelledMaxPauseMs`) shorten pauses
to 220 ms. As in the listening test, the second pass measures quiet intervals
in the trimmed clip and cuts their centres. Subtitles, lip sync and performance
beats follow the resulting single clip.

The [decision checks](decision-layer.md#verification) run the scene's C# line
source. They enumerate legal choices, caching the longest remaining route from
each state. They count business choices, replies, standing moves and actions
at the open gate. Idle dialogue, clarification requests and animation time
are excluded. The current maximum is 15 choices, including entry. The check
prints a replayable sequence of IDs. At every question it also plays both
reminders and a clarification. Each must end with that question and fit in
135 characters, and none may change patience, turns, choices or history. It
checks that a spoken choice records the player's words and a click records
the `say`. `NightWatchTree.Validate` rejects any lead that would push some
question past 135 characters. With the C# harness available, run

```sh
python3 tools/npc-quality/verify_decisions.py
```

Use `--adapter path/to/ScenarioChecks.dll` for another harness location, or
`--choice-only` to verify just the HTTP contract without Unity, .NET or a model.
