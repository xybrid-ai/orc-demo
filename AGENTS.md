# Orc Demo agent guide

This is the standalone orc encounter; keep NPC Tavern separate.
Paid Synty/imported art and customized Sidekick meshes are local dependencies.
Preserve .meta GUIDs. No LFS, model/native binaries or full-project ZIPs.
Run python3 tools/check_repository.py before commits.
Run python3 tools/local_assets.py after local dependency restoration.
Use Unity 6000.6.4f1 and Xybrid 0.16.0. Phonon is the selected startup voice:
public Phonon 31m (gradium/phonon-31m-en, 5f0a2aab@200) on pinned zzz
v0.1.0-rc.9 (5de2a037) with a separately supplied clone.
The ptts 0.6.0 CPU bridge remains selectable as XnPtts on the same checkpoint.
Preserve complete-clip playback (Phonon: one trimmed clip per line; Kitten:
complete clauses) and six Phonon threads. Keep the optional Kitten rc.4
provider, paired WarChief voice, sentenceChunks=true, Accelerate and six
Kitten threads. Do not upgrade the SDK as part of voice integration.
See docs/phonon-zzz.md and docs/phonon-integration.md for local staging and the native build boundary.
Vesper, the spirit, speaks through a second XnPtts engine on the same checkpoint
with a stock Apache-2.0 voice: stage it with python3 tools/setup_spirit_voice.py.
Her advice is authored and selected by checkpoint rules; player answers always
address Trola. See docs/spirit.md.
Speech input (hold Left Option) uses Whisper through the SDK: stage it with
python3 tools/setup_asr.py; see docs/voice-input.md. Spoken answers at Trola's
choice buttons go through d1 POST /choose (restart serve_decisions.py after updating).
Push-to-talk shares its soft press/release clicks, amber "Speaking to Gatekeeper"
indicator and music/camp recede with scripted video takes; use each take's exact
input window and skip a press click already baked into a recording.
Subtitles reveal phrase by phrase (display only, speech unchanged); see docs/subtitles.md.
The first start shows the NIGHT WATCH title over the distant camp, then each encounter opens with a road approach,
both run by ExperienceDirector; TrolaAtmosphere stays the single camera writer. -xybridNoTitle skips the title,
-xybridNoOpening skips both; see docs/approach.md. Outcome lettering (ACCESS GRANTED/DENIED, THROWN OUT) is the
director's too.
The optional interface skin (Synty Dark Fantasy HUD frames, Cinzel kept) is staged by python3 tools/setup_synty_hud.py
and only adds sprites behind the code-built UI; without the pack it looks as before. See docs/interface.md.
After admission the player enters the camp explicitly (Enter camp, or clear words; d1 /decide asks enter_camp,
restart serve_decisions.py after updating); endings carry a reason beside the outcome. See docs/entry.md.
Only an Expelled ending strikes: GatekeeperPerformer applies the strike last (after the idle and its offsets) and
ExperienceDirector knocks the viewpoint down; calm refusals stay calm. See docs/defeat.md.
The night-watch score (45 s bowed bed, sparse F–E–D phrases, warm gate resolve) lives in ProceduralAudio/CampSoundscape;
expulsion leaves wind and fire. Trola's weight shift has a faint creak, the gate a latch and the approach an occasional
wolf. See docs/spirit.md.
Default validation: one Editor confirmation; no builds or measurement suites
unless explicitly requested. See README.md for external dependency limits.
