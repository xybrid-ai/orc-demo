# Trola's turns: one reply per player act

> NightWatchLineSource joins the reply and next question into one spoken line. The gate opening has its own greeting. Its two idle reminders and its clarification of an unsure answer each join a short lead to the current question's re-ask, and reminders stay out of the history ([Waiting](night-watch.md#waiting)). See [Night watch](night-watch.md) for the default encounter. The earlier dialogue examples below describe the legacy scenario, whose idle taunt repeats every `idle_seconds`.

Each thing the player does gets one answer from Trola: a single line, synthesized
as one Phonon clip and shown as one subtitle. The answer responds to what the
player said, then hands the turn back with the next question.

## How a turn is built

`AuthoredGatekeeperLineSource` speaks a node's line. When that node leads straight
into a checkpoint (the name or business prompt, the hub, or the reckoning), it
appends the checkpoint's line with `GatekeeperLineSources.Join`, so the reply and
the question are spoken together. The reply sets the voice. Each part keeps its
own emotion, intensity and delivery for animation. Ending variants (with an
`outcome`) stay separate so a roar can give way to a quiet threat.

### Facial performance

`Join` records the question's character offset after filling the name and business
slots. `GatekeeperController.ReachedText` follows the playing clip's phrase onsets,
or the current Kitten clause. A subtitle-only line uses its reading time. The face
can shift on “So, what's your business” even with subtitles hidden. The opening
laughs on the helmet, camp and stew replies release at the next phrase.

The fair toll and the shared joke can both end with five patience. On the toll
route Trola glances at the opening gate. On the friendship route he holds the
traveller's gaze. He keeps his chin high through “Gate's open”, then leans in
and smiles as he offers a seat. His right hand touches his chest and he nods
once on “my fire”. He reins the smile in on “Just this once”. The invitation
plays before the story records `Liked`, so `like-invite` cues the gesture and
`Liked` keeps the softer expression after the gate opens.

`Performance/TrollPerformance.asset` controls the poses. Interest opens both eyes
and keeps a tilted head. Menace lowers the chin and draws the lip back under
the tusks. Suspicion keeps the right eye narrower than the left. Mouth corners
use signed left and right weights in each family. Positive lifts and negative
lowers. `GatekeeperPerformer` blends these with the face and requests the result
from `XybridAvatarPlayer`, which protects closed lips and rounded vowels. Voice
profiles still set pitch and volume. Keep the defaults in
`GatekeeperPerformanceSettings` in sync when changing the asset.

`TrolaAuthoredConversation.json` adds two fields to the story graph:

- `Variant.revisit_line_ids` replaces `line_ids` when the story comes back to a
  node: the hub in round two, or an approach chosen twice. An empty list means
  the node uses `line_ids`.
- `Choice.say` holds the player's words for a choice. The view shows them as
  `You: "..."` above Trola's subtitle while he answers; they are never voiced.
  The button text, conversation history, Vesper's advice and the tests still use
  `label`.

Write each line so that it answers the `say` of the choice that leads to it. Keep
a joined reply and question within 135 characters with sample names, so the
subtitle fits on two lines. `verify.py` checks the length budget, one line per
turn, a hand-back after every turn, and that the JSON matches the asset.

## Writing for the voice

Phonon hears each full stop as the end of a sentence, so Trola's voice falls and restarts at every one. A blanket
comma rewrite lost to the written line in blind listening (see `docs/live-speech-debug.md`, Speech text), so it is
off by default; writing is the lever. Where a short tag would stand alone ("Walk.", "Stop there."), join it with a
word ("Walk away, while...", "...teeth, so before..."); a deliberate beat ("Right. Last chance. Surprise me.",
"Oi. I was speaking.") can keep its full stops. Keep `?` where a question really is one (it rises mid-line; at the end
of a line it falls in this voice), end each line with one mark, and avoid dashes and ellipses: the text frontend
deletes dashes and turns ellipses into full stops.

The two comma-preferred turns (the given-name reply and the friendly bribe reply) are authored with commas too.
Their reply fragments end with a comma so `Join` continues into the checkpoint's lowercased "so," or "right,";
the completed turn still ends in a full stop. Shared checkpoint prompts keep their normal punctuation elsewhere.

## Waiting, taunts and interruptions

- An idle taunt at a choice checkpoint keeps the buttons live. Clicking a choice
  during the taunt makes that choice, with no "Oi" and no patience cost. The taunt
  itself cannot be interrupted.
- While a story line plays, clicking elsewhere on the screen does nothing. Only
  the Interrupt button interrupts, and it ignores presses in the first 0.5 s of a
  line, so the second click of a double-click on a choice doesn't count.
  Interrupting costs one patience and returns to the same checkpoint.
- An answer spoken at the buttons ([voice-input.md](voice-input.md#answering-at-the-buttons))
  that picks one is a click after a 0.45 s acknowledgement. A neutral in-world
  remark reuses the authored reply bank with zero patience or progress and
  returns to the same checkpoint without replaying advice or the preview.
  An insult or unrelated request gets a protected reaction and then the same
  checkpoint, like an interruption: an `off_topic_lines` rebuke for
  one patience (round-robin), `off_topic_last_line` when that leaves none, and
  with none left the `expelled` ending. An unsure one gets an `unclear_lines`
  line at no cost. These lines hand the turn back themselves, since no
  checkpoint question is joined after them; `Validate` checks their costs. In
  LLM mode Gemma may word an in-world rebuke instead (same cost).
- The name field takes 48 characters, so the player can answer in a sentence.
  `GatekeeperNames.ReadName` reads the name out of it: "I am Malik", "Hello,
  I'm Malik" and "I go by the name of Anna Maria" give Malik and Anna Maria,
  in whole words within 16 characters, title-cased when typed all lowercase or
  all caps. A refusal ("None of your business", "My name is Nobody"), an
  answer with no name in it ("I'm a traveller", a non-Latin script) or a
  blocked word anywhere in the answer gets the assigned name, Worm first: "No
  proper name? Then you're Worm." Trola's lines, `{name_mangled}`, Vesper, d1
  and Gemma all read that one `GatekeeperEncounter.PlayerName`; the F4 dump
  shows the reading next to it.
- The business field takes 90 characters. `TryReadBusiness` keeps the player's
  own words, because Trola quotes them back: the first sentence, without
  leading fillers or the ending punctuation ("Buy weapons!"), digits allowed
  ("selling 10 turnips"), in whole words within 60 characters. A blocked word, or an answer it can't read, is
  "begging".
- The player line (`You: "..."`) shows what the player said, not what Trola
  read from it. `TryReadSaid` keeps letters, digits, spaces and `. , ! ? ' -`,
  up to 60 characters on a word boundary, and shows nothing for a blocked
  answer. `verify.py` runs `tools/npc-quality/name-cases.json` and
  `business-cases.json` through every consumer.

## Editing the script

Unity speaks the serialized `lines` in `Scenarios/TrolaGatekeeper.asset`, while
the headless checks read the JSON. After editing the JSON, open
`GoblinSpeakingDemo` and run **Xybrid › Avatar Demo › Configure Authored
Gatekeeper** to rewrite the asset, then run `python3 tools/npc-quality/verify.py`.
Configure also saves the scene, which Unity may reserialize; commit only the JSON
and the asset unless you meant to change the scene.
Give a line a new id when its text changes, so Configure doesn't reattach a baked
clip of the old words. Baked clips are never played (every line is synthesized
live), but `Validate` still checks them.
