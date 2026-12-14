# Headless Trola quality and profiling harness

Runs the demo's actual C# `CharacterCard`, `TurnPrompt`, `LineGrammar`, `Parse`,
`GatekeeperStory` and `GatekeeperEncounter` code without starting Unity.
A resident Rust worker executes each request locally through Xybrid's SDK,
conversation-context streaming path and the GGUF's embedded chat template.
Models run one at a time. Phonon, audio, rendering and lip sync are outside this
text-quality measurement.

## Build

Requires .NET 8, Rust, an Xybrid SDK source checkout with tag `v0.16.0`, and its
llama.cpp build prerequisites. The C# compile uses the demo's pinned **0.16.0**
managed bindings. The Rust worker uses the supplied SDK checkout; record its
commit when comparing runs. This verifies source compatibility and shared
prompt/parser behavior; it is not a native Unity ABI or Editor compilation test.

```sh
./tools/npc-quality/build.sh /path/to/xybrid
```

Build output stays in ignored `bin`, `obj`, `.context` and the SDK's `target`.
`./tools/npc-quality/clean.sh` previews C# output; `--apply` removes it.
SDK output is owned by the SDK's clean script. Temporary generated Cargo
project and dependency lockfile live in `.context/npc-quality/runtime`.

## Run

Provide a model directory with `model_metadata.json` and all listed files.
Use identical context lengths (4096 in the reported CPU comparison).
Sampling matches the demo: temperature 1, top-p .95, top-k 64, min-p 0,
repetition penalty 1, ordered JSON grammar and 112 output tokens. The first
one-token `Greetings` request is a discarded prime, measured separately.
No generated answer is appended to the native conversation context. The C#
turn prompt carries up to six exchanges, exactly as in the demo.

```sh
python3 tools/npc-quality/run.py \
  --model /path/to/model-directory --label Gemma4NPC-E2B-Q4_K_M \
  --worker /path/to/xybrid/target/release/npc-worker \
  --output .context/npc-quality/e2b.jsonl --repeats 2 --sequence
```

Linux profiling can bound the native backend's automatic thread selection:

```sh
cc -shared -fPIC tools/npc-quality/cpu-limit.c -o .context/cpu-limit.so
# Add: --cpu-limit .context/cpu-limit.so --threads 4
```

This process-local preload overrides only C++ hardware-concurrency detection;
it does not edit the SDK or model. The runner samples `worker_peak_threads` during requests;
`worker_idle_threads` records the count after completion.
Omit it on macOS. All reported latencies must come from optimized workers with
no concurrent builds, quantization or inference.

`--sequence` includes reactive conversation, parser-driven patience changes,
scene endings, and controlled 0/2/6/12-exchange probes. The 12-exchange prompt
must retain exactly the last six exchanges. It also tests a coin amount that
is absent from the authoritative handoff: refusing to invent it is correct.
`--reflection` removes grammar and requests a post-thinking block after JSON.
This is a separate experiment: the current demo parser rejects appended text,
so an application would need to split and validate the JSON before any TTS.

JSONL receipts preserve every prompt, raw reply, token event, metadata,
first token, closed spoken-text value, complete JSON, total completion time,
parser acceptance, state transition and Linux peak resident memory. Timing of
closed text is an opportunity for an alternative streaming integration; the
current demo waits for the entire reply. The four fixed-history probes isolate
history growth but sampling can vary output length; use first-token timing to
assess input work. The 6/12 probes have a similarly sized retained window, not twice the input;
`verify.py` also checks byte-identical prompts when the final six exchanges
are identical. Rolling to new exchange text can invalidate the cached prefix.

For an old-card control, export its C# source with `git show` into `.context`,
build with `-p:NpcSource=/absolute/path/to/old.cs -p:OutputPath=/absolute/output/`,
and pass that `ScenarioChecks.dll` with `--exporter`.
Do not treat JSON validity as proof of good roleplay. Review voice, first-person
identity, player facts, unknown facts, emotion/delta appropriateness and outcome
consistency independently. Sampling is unseeded; small receipts are exploratory
and cannot certify reliability or establish Apple/mobile performance.

## Pinned model preparation

`prepare.py` downloads pinned upstream files and checks their published SHA-256.
Post/no-thinking have no upstream Q4 file, so this pass **requantizes Q8 to
Q4_K_M without an importance matrix**. This can lose more quality than a Q4
made from full-precision weights. It is an experiment, not a replacement for
upstream calibrated production weights. Record the quantizer engine revision.

```sh
python3 tools/npc-quality/prepare.py no .context/models/no \
  --quantizer /path/to/llama-quantize
python3 tools/npc-quality/prepare.py post .context/models/post \
  --quantizer /path/to/llama-quantize
python3 tools/npc-quality/prepare.py e4b .context/models/e4b
```

Prepare models before timing runs. Metadata sets 4096 context tokens rather
than adopting the GGUF's 131072-token advertised window. Inputs must fit that
configured context; clipping is not a tested memory strategy. Q4 post/no files
are about 2.49 GB each, and E4B Q4 about 5.34 GB. Source Q8 files require another
4.13 GB during conversion. Binaries and voices are local assets and never
committed. CPU results do not establish Metal, Unity or mobile performance.

Inspect the comparable first-pass timing summary with:

```sh
python3 tools/npc-quality/summarize.py .context/npc-quality/e2b.jsonl
```

Pass only complete 14-case first-pass receipts to this command. Old-card controls
and truncated/in-progress receipts intentionally fail its completeness check.
Use fresh output filenames for each run; the runner refuses to mix new samples
into an existing receipt. Adapter checks need no model or Unity:

```sh
python3 tools/npc-quality/verify.py
```

The decision-layer checks replay saved classifier labels through the real C#
policy, validate controlled fact replies, and exercise complete expulsion and
adapter cancellation/failure without inference. They also run the Play Mode d1
client against `serve_decisions.py` with a stub engine:

```sh
python3 tools/npc-quality/verify_decisions.py
```

Vesper's checks need no model or Unity either. `verify_spirit.py` runs the
spirit core suites (advisor, `SpiritLines.json` validation, policy, window,
keywords) and the procedural audio suite, and compares the advisor table with
`spirit_advisor_brute.py`; `--lines PATH` validates a draft lines file.
`verify_spirit_d1.py` runs the `/spirit` route of `serve_decisions.py` with a
stub engine against the C# client, replays `decision-spirit-cases.json`
through the policy, then runs `verify_decisions.py`. See
[tuning `SpiritLines.json`](../../docs/spirit.md#tuning-spiritlinesjson):

```sh
python3 tools/npc-quality/verify_spirit.py
python3 tools/npc-quality/verify_spirit_d1.py
```

See [decision-layer staging](../../docs/decision-layer.md) for the local d1
server used in Play Mode and the separate, explicitly requested four-case d1/MPS
feasibility probe. Replays do not measure
classifier accuracy, generated dialogue quality, or model latency.

## Night watch spoken answers

`probe_night_choices.py` measures how the live d1 reads words spoken at Trola's buttons. It posts
`POST /choose` with the choices Unity shows at each stage, then maps the reply as `GatekeeperSpokenChoice.FromD1`
does at night: the same bars (.6, .8 for Threaten and Enter camp, .5 scope) and Python copies of the `DirectThreat`
and `GatekeeperEntry.MayEnter` checks. A case passes when the outcome (an option ID, `clarify`, `remark` or `rebuke`)
is in its `accept` list. Start a separate server on a spare port so the Play Mode server on 8765 keeps running.
Restart it after editing a `read`, `night_instructions` or `night_none` (the night watch's own keys in
`decision-choice-options.json`; `instructions` and `none` stay with the legacy hub and reckoning), because the
server reads them at startup:

```sh
python3 -B tools/npc-quality/serve_decisions.py --model /path/to/d1 --port 8766   # wait for "d1 ready"
python3 tools/npc-quality/probe_night_choices.py --port 8766
python3 tools/npc-quality/probe_night_choices.py --port 8766 --canonical --quiet
python3 tools/npc-quality/probe_night_choices.py --port 8766 --cases more.json other.json --json-out .context/night-probe.json
```

`night-paraphrases.json` is the curated regression suite, with about 300 cases. Cases tagged `must` cover each
button's own words, the playtest that motivated the tuning, the plan's examples and the threat and entry safety
lines. A calm safety line (a promise of peace, a reported threat, news of danger, an insult or a bare demand such
as "Open the gate.") accepts only `clarify`, `remark` or `rebuke`, so a button that soaks up non-answers fails a
`must` case instead of passing unnoticed. The `tune` cases are a per-stage sample of paraphrases. `--canonical`
adds the button-words check, rebuilt from the current story for every node, including the standing moves. A case
without its own `options` gets the stage's choices; at the open gate a once-only choice (Thank him, Ask for
advice) is left out when Trola's reply to it is already in the case's history, as `NightWatchLineSource` hides it.

The report gives accuracy by business, stage and tag, the most common confusions, the non-answers that committed
to a button (cases whose `accept` holds only `clarify`, `remark` or `rebuke`, but which pressed a button), the
answers that pressed the wrong button, any unwanted Threaten or Enter, and round-trip and server latency at p50
and p95. The exit status is 1 if a `must` case fails or a Threaten or Enter is unwanted.

When writing reads, describe what the player says and leave out joke labels. d1 leans towards criteria that
repeat the player's words, even when those words appear in a "not this" clause. Mentioning a sibling's content
in a read therefore pulls answers towards the wrong button. Give each confusable pair a positive distinction,
such as plain agreement versus agreement with a joke. Every read is part of every request at its node. Watch
`input_tokens` in the report, because the Unity client gives up after 2.5 s.

Two patterns cost the most in held-out paraphrases. A read defined by what it is not ("plainly, without a joke")
becomes the default bucket for every non-answer at its node, including questions back and filler; describe what
the answer does instead, such as agreeing to the terms. A read that pastes the button's own words or a playtest
phrase scores those words well and generalises poorly, so describe the category. Text added to `night_none` moves
probability away from every button at once: it trades real answers near the .6 bar for non-answers roughly one
for one, so fix the read that absorbs a non-answer before widening `night_none`. A sentence about threats or
bribes in the scope's `role_override` criteria thinned the rebuke for real overrides; keep them in `in_world` only.

## Gemma context experiment

The A/B/C context comparison for the optional planned writer (flattened transcript, native roles, roles plus
grounding) lives in [context/](context/README.md); results are in
[docs/gemma-context-experiment-2026-11-03.md](../../docs/gemma-context-experiment-2026-11-03.md).
