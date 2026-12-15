# Phonon A/B harness

Compares the upstream xn-ptts reference with the zzz port on the same Phonon
checkpoint and voice, and optionally the previous `7e71a02d@200` drop, on the
game's own clauses. Results from 2026-10-31 are in
[docs/phonon-31m-ab.md](../../docs/phonon-31m-ab.md). This is a measurement
suite: run it only when a comparison is requested.

Requirements (Apple Silicon Mac): a zzz v0.1.0-rc.9 checkout built with
`zig build engine-build -Doptimize=ReleaseFast`, uv, ffmpeg, whisper.cpp
(`whisper-cli`) with a ggml model, the 31m checkpoint at commit `52433c46`, a
local copy of `gradium/phonon-voices` (for the `freya` and `grub_the_ogre`
controls converted into the bundle) and the Trola clone.

```sh
ZZZ_ENGINE=/path/to/zzz-research P31=/path/to/phonon-31m-en PV=/path/to/phonon-voices \
CLONE=/path/to/clone.safetensors WHISPER_MODEL=/path/to/ggml-large-v3-turbo-q5_0.bin \
P7E=/path/to/phonon-7e71a02d.200 SEEDS="1 2 3" tools/phonon-ab/run.sh
```

`P7E` is optional. Outputs stay under the ignored `.context/phonon-ab`:

- `renders/<arm>/trola_clone/s<seed>/` with clips, zzz `tts_summary` logs and Whisper JSON
- `metrics.csv`, `per_item.csv`, `worst_cases.csv` and `summary.md` from `score.py`
- `listening/index.html`, a blind A/B page with a Reveal tally and a JSON export

The engines use different random number generators, so clips are compared as
per-item means over seeds, never paired by seed. zzz seed 0 equals seed 1.
xn-ptts runs with `XN_KAI=0`, so both engines use plain Q8_0 kernels.

## Vesper blind listening test

Run this separately from the engine comparison. It preserves the five original Night Watch
lines and their rewrites so the results remain reproducible after script edits.
The four takes use the original Snow Queen dialogue, the rewrite in that voice,
the rewrite with `duration_delta=-0.06`, and the rewrite in a different voice at
normal pace. The pace condition is applied during synthesis.

Use an Apple Silicon Mac with uv, the .NET runtime (tested with .NET 10),
the staged 31m checkpoint and Snow Queen, and the project's compiled Unity
Editor scripts. The local blend also needs Bryony. See [Vesper setup](../../docs/spirit.md#setup).
Run **one** of the following from the repo root.

```sh
uv run --python 3.12 tools/phonon-ab/vesper.py --voice /path/to/vesper.safetensors
uv run --python 3.12 tools/phonon-ab/vesper.py --blend
```

For a custom voice, use Gradium Studio's **Download for Phonon** export.
The intended direction is a young adult British spirit sharing a secret with
a close friend, warm and quietly amused, with gentle teasing and a flowing,
slightly hesitant rhythm. The offline alternative interpolates the staged
speaker prompts (68% Bryony and 32% The Snow Queen) before synthesis. It
saves a temporary voice under `.context/tmp/vesper/` and never installs it.

Each run replaces `.context/vesper/index.html`, the numbered WAVs and
`key.json`. Open the self-contained HTML, pick one take or no preference per
scene, then reveal. Picks live only while the page stays open. The key records
the mapping and the seed for `--shuffle`, which reproduces the order. Use a
fresh order for a new blind session.

All clips use local ptts 0.6.0 on CPU with six threads, Q8, temperature 0.3,
seed 0 and the Editor assembly's `GatekeeperSpeechTrim`. The page plays
complete 24 kHz mono clips with loudness matched by constant gain. It omits
Unity's spirit effects and camp ambience. The test changes no game defaults.

## Trola blind listening test

Use the [staged zzz rc.9 plugin and bundle](../../docs/phonon-zzz.md), the
compiled Unity Editor scripts, .NET and uv on Apple Silicon. From the repo root run

```sh
uv run --python 3.12 tools/phonon-ab/trola.py
```

Open `.context/trola/index.html`. The page shuffles four takes per scene and
keeps picks until you close or refresh it. Reveal after all five scenes.
The numbered WAVs and `key.json` sit alongside the page. Each run replaces
these files. Pass `--shuffle` with the recorded seed to repeat the order.

The original turn, conversational rewrite and version with interjections use
the game's Phonon provider, Trola clone, six threads and whole-line trim.
The fourth take uses the conversational recording, shortening quiet stretches
inside it to at most 220 ms with short fades at the joins. The staged zzz
bridge has no per-line pace setting. The test leaves speech speed and pitch
alone, matches loudness with constant gain and omits the camp audio. It makes
no changes to the game or its dialogue.

### Night Watch listening picks

Three scenes favoured interjections. The bribe and expulsion favoured the
conversational take with shorter pauses. The IDs below refer to shuffle
`2376697389`. The five original scripts stay in [trola.py](trola.py) as
the blind comparison baselines.

| Scene | Take | Selected line |
| --- | --- | --- |
| Suspicion | 1-2 | Travelling light, eh? Less to steal, less to hide. So what's up north that's worth my trouble? |
| Amusement | 2-1 | Hah, sensible shadow. Well, nothing's free in this camp, so what'll you do for your bed? |
| Irritation | 3-2 | Put that away, you can't buy your way past me. What brings you here at this hour? |
| Reluctant admission | 4-1 | Hmph, all right then. Follow the watchman and keep to the path till you're out the north gate. |
| Anger | 5-2 | You come to my gate and threaten my camp? You're done here! |

[The scene](../../docs/night-watch.md#editing-and-checking-the-tree) uses these
lines with the existing performance cues. The listening page's loudness
matching applies only to the comparison.
