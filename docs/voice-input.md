# Speech input

Hold **Left Option** to answer Trola aloud. Your words are transcribed on
this Mac by Whisper through the Xybrid SDK's whisper.cpp runtime (Metal); no
audio leaves the machine.

## Answering at the buttons

Stage Whisper as described below and start the [local d1 server](decision-layer.md#play-mode-with-local-d1).
Restart the service after updating the tree or the Python code. With either dependency unavailable,
use the persistent buttons. When speech is ready, Vesper's advice precedes a short preview.
Hold **Tab** or click **Hints** to bring the choices back. Speaking cuts Vesper off.
Every answer addresses Trola. The bottom-left hint reads "Hold Option to answer · Tab for hints" without naming
him, and an answer that arrives after he has moved on flashes "He moved on". With the
[interface skin](interface.md) the hint is centred under the choices, because his name holds that corner.

## Push-to-talk feedback

While Left Option can answer, pressing it plays a short, soft mechanical click with a faint iron-and-wood colour and
shows a small amber microphone with **Speaking to Gatekeeper** at the top of the dialogue canvas. The indicator
stays up while the key is held. Music and camp ambience recede gently (the same `CampMix` speaking levels Trola
and Vesper use), and camp laughter and hammering stop for the answer. Releasing plays a quieter, lower closing
click, hides the indicator immediately and lets the ambience return smoothly while Whisper transcribes. A restart,
suspension or teardown hides the indicator and clears the recede without a closing click. F8 still mutes ambience
and music; the interface clicks are not ambience.

The same feedback is shared with scripted video takes. `PlayerVoiceInput.BeginScriptedInput(click)` and
`EndScriptedInput(click)` set the listening state, indicator, clicks and camp duck for a recording's exact input
window (`inputStart`..`inputEnd`). `RetakePlayerVoice` and `DemoPlayerVoice` call them around each line so audience
asides stay unmarked. If a recording already carries a simulated press click in the quiet just before its input
window, `RetakePlayerVoice.HasBakedClick` (or a `bakedClick` flag in `take.json`) detects it and suppresses the
game's press click, avoiding a duplicate; the closing click still plays at the input window's end.

The Editor confirmation covered a live Left Option hold (real microphone path), a scripted audience aside and
its exact input window, a recording with a baked press click (suppressed), cancellation, and both ACCESS GRANTED
and THROWN OUT. The amber indicator stayed legible in a 512-pixel-wide still.

The [night watch](night-watch.md) uses `POST /choose` from the first five business choices
to the open gate. The service gets the current question ID, available targets and recent
history. The history holds what the player actually said: their own words for a spoken
answer, the choice's wording for a click. It leaves out Trola's idle reminders
([what d1 hears](night-watch.md#what-d1-hears)).
Unity acknowledges a recognized answer in its original position for 0.45 seconds,
then performs the same action as a click. Restarting or leaving that question invalidates
pending recordings, transcriptions and decisions.

- Ordinary answers need a score of at least 0.6. Uncertain words get a free clarification:
  Trola repeats the question more plainly, as in "Hm? Plainly, then. At the fire, and gone by
  dawn. Agreed?" ([unclear answers](night-watch.md#unclear-answers)). At the open gate,
  which has no question, he gives a general line instead.
- A threat or entry needs at least 0.8, an in-world score of at least 0.5 and matching
  wording. An urgent plea, insult, quoted threat or report of danger cannot by itself
  trigger expulsion. Ambiguous entry requests leave the player outside.
- Neutral remarks get an authored reply at the same checkpoint. Insults and unrelated
  requests cost one patience. Exhaustion leads to calm refusal.
- During advice, previews, recall, recording, transcription and acknowledgement the idle
  timer pauses, so Trola's [reminders](night-watch.md#waiting) (20 and 60 seconds into a wait)
  wait too. Any spoken answer starts a fresh wait, even one Whisper
  or d1 could not read. F4 shows the last transcript and decision.
  Service failure returns control to buttons.

The earlier name, business and free-talk text fields remain available in the legacy
scenario and developer tools.

## Night-watch validation

In Unity 6000.6.4f1, all five businesses reached their entry cards with d1
disabled and the buttons visible. In the same Play session, recorded English
speech went through `PlayerVoiceInput.DebugHear`, Whisper and the live d1
service. All five routes reached their cards by voice, including spoken entry.
A spoken threat triggered expulsion. Restarting during acknowledgement of
“I need work” left the next challenge unanswered.

The Editor check covered the automatic preview, fade and **Hints** recall.
Recorded audio bypasses the physical microphone and key press. To check
capture on a particular device, hold **Left Option**, say “I need a bed” and
release. Open F4 to compare the transcript with the selected business.
The night watch starts with that panel hidden. F5 still opens debug free talk.

## Setup

```sh
python3 tools/setup_asr.py                  # Whisper base.en, 60 MB (default)
python3 tools/setup_asr.py --model small-en # 190 MB: better on names, about 3x the GPU time
```

The script downloads the pinned `ggerganov/whisper.cpp` file (MIT), checks its
size and SHA-256, and writes `Assets/StreamingAssets/XybridModels/whisper-<model>/`
with `model.bin`, `model_metadata.json` (Xybrid's `GgmlWhisper` template,
`audio_ctx` 0) and `provenance.json`. Like Vesper's voices it is optional and
not in `local-assets.json`. Without it the game uses buttons. `PlayerVoiceInput.ModelKey` selects the folder (`base-en`).

The first press opens the microphone (macOS asks Unity for permission once)
and keeps it open for the session, so each later press gets 0.3 s of audio from
before the key went down.

## How it works

`PlayerVoiceInput` installs itself next to `GatekeeperController`, loads the
model two seconds after the scene starts and warms it on a second of silence.
On release it waits 0.25 s, then `PlayerSpeechAudio`:

1. downmixes to mono and resamples to 16 kHz (windowed-sinc low-pass, so
   content above 8 kHz is filtered rather than folded into speech);
2. finds the speech: 20 ms frames 10 dB above the clip's quietest fifth and
   above -50 dBFS. Less than 0.3 s of speech, or a peak under -45 dBFS, is
   "Didn't catch that";
3. trims to the speech with a 160 ms margin and encodes a PCM16 WAV.

Whisper's transcript loses bracketed tags, notes and its silence fillers ("you",
"Thank you.") when the clip was quiet. `tools/npc-quality/verify.py` runs
`PlayerSpeechChecks` over the audio helpers. F4 shows the state, the last
transcript and its time.

Not yet: live partial transcripts while you talk (the SDK's `Model.Stream`),
typed answers at the buttons, and talking over Trola. Unity's microphone has no
echo cancellation, so that would need headphones; his idle reminder can still be picked up; Vesper fades when recording begins.
