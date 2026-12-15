# The road approach

A Play session opens on a title: a distant view of the camp at night under **NIGHT WATCH**. **Start** eases the
camera down the road to where the walk begins. The player starts about 12 m down the road from the gate. Trola
warms his hands by the fire as Vesper warns the traveller. He looks up, turns and steps across the planks to
challenge them. The camera settles into the close-up before the first answer. Restarts replay the walk, not the
title. **Space** or **Skip opening** jumps to his challenge.

This is milestone 2 of the encounter UX roadmap. Dialogue is unchanged: the same authored lines, d1 interpretation and
game rules run once Trola speaks.

## The title

The first encounter of a Play session opens on the title. The picture fades from black (1.6 s) into a live view
of the camp from about 24 m back along the road and 2.6 m up, looking just above the middle of the gate: the road,
both watchtowers, the palisade, the trees beyond and the glow of the fires. The camera drifts slowly, with layered
sways, rises, dollies and turns of well under a metre and a degree over periods of 15–40 s. The scene's fog is
thinned to 60% so the far camp reads. **NIGHT WATCH**, in the dialogue's Cinzel face with a soft shadow, and a
**Start** button fade in. The camp plays its title mix: the wind and crickets come up, the fires a little, and
distant camp life is heard louder and more often. The dialogue canvas is hidden; there is no Skip yet.

The encounter is prepared as the title appears, so the player's wait covers the voices. `PrepareOpening()` starts
voicing Trola's challenge, Vesper's warning is prefetched, and Trola waits at the fire. **Start**, Enter, Return or
keypad Enter fades the lettering out (0.8 s) while the camera eases in and out (3 s) from the drifting view to
exactly the walk's first pose. The drift, the fog and the title mix ease back with it. The approach then takes the
camera from that pose without a fade, and the dialogue canvas returns with **Skip opening**. With both voices ready
the walk starts at once: the title has already held the distant view, so the 1.2 s minimum does not apply.
Otherwise the walk waits on the road as usual, for at most 6 s. Start is taken once, and only once the lettering has
begun to show, so a Submit on the button and the Enter key in the same frame cannot start twice, and an early Enter
cannot skip a title nobody saw.

The title plays once per Play session; **Try again** goes straight to the road. A debug restart, jump or suspension
during the title stands it down at the close-up (camera home, lettering gone, fog and mix restored). An error falls
back as described below. `-xybridNoTitle` starts on the road as before. `-xybridNoOpening` keeps the immediate start,
with no title and no approach.

## What the player sees and hears

| When (defaults) | What happens |
| --- | --- |
| Start / Try again | After the title the camera lands on the road with no fade; Try again (and `-xybridNoTitle`) fades from black (1 s). The camera holds on the camp as Trola warms his hands and the voices prepare. |
| after 0–6 s | The walk starts once Trola's opening line and Vesper's warning are voiced: at once after the title, at least 1.2 s on the road otherwise, at most 6 s. |
| walk + 0.8 s | Vesper's warning, with a light halo that leaves the road in focus. |
| About 38% of the way in | Trola looks up from the fire and straightens. |
| 46–70% of the way in | He steps into the road and faces the traveller. |
| 3 m before the halt | Trola: "Stop there, this gate has teeth…" once Vesper has finished (and a short breath); never later than the halt. The walker slows to a halt as he speaks. |
| walk + 9.6 s | A 1.2-second ease into the existing close-up; answers go live once it completes. |

With speech already prepared (any replay) the opening lasts about 12 seconds, and about 14 after Start on the title.
The walk is a gently eased first-person
path at about 1.45 m/s on the close-up's 60 mm lens, with a 1.6 cm head bob, 0.8 cm sway and 0.2° roll per stride
(the long lens magnifies roll), all fading as the walker slows. Procedural footfalls play once per 0.8 m stride,
a little quieter under Vesper's voice. The camp loops are positional, so the hearth, torches and campfire swell as
the gate approaches; the tension drone, night-watch music and drum wait for Trola's challenge, and the whole camp
follows the fades. An occasional distant wolf calls from the tree line before his challenge.
The dialogue gradient fades in with Trola’s challenge, leaving the road visible as the player approaches.

No conversation input is accepted during the opening: there is no prompt, Left Option reports "Nothing to answer
yet", and the choice and Hints controls do not appear. Trola's challenge plays as any line does (phrase-by-phrase
subtitle), but while the camera is still settling (`GatekeeperController.IsSettling`) the Interrupt button, typing,
choices and idle taunts wait; the name prompt goes live in the close-up.

**Vesper's warning.** The first approach of a Play session uses `approach.first`; replays use the shorter
`approach.again` (`Resources/Spirit/SpiritLines.json`). Her name tag appears with her first line of the session.
Trola's challenge waits for her to finish; if her line is still going when the walk halts, she fades out before he
speaks. Without her (F7, `-xybridNoSpirit`, missing voice files) the approach runs unchanged without the warning, or
with her subtitle only.

## Skip, replay and restart

- **Space** or the **Skip opening (Space)** button, available until Trola's challenge starts: stops the footsteps and
  Vesper, dips to black for 0.35 s and lands in the close-up as Trola starts his challenge. After the challenge Space
  does nothing (the settle is never cut while he speaks), and the opening deselects UI buttons so a stray Enter or
  Submit cannot interrupt him.
- **Try again** after an ending (or after an error) replays the approach from the road, never the title. The previous
  encounter's speech, d1 and Whisper results are invalidated as before (the controller raises `Restarted` when the
  approach begins), the gate snaps to the new encounter's state, and the camera returns to the road.
- The F4 panel's restart button, F5 jumps and suspension still start Trola immediately; a title or an approach in
  progress then stands down at the close-up.

## Speech before movement, and failures

`GatekeeperController.PrepareOpening()` resets the encounter exactly as `Restart()` does and starts synthesizing the
opening line (read from a throwaway authored source, so the text always matches what will be said). The encounter
then waits with no prompt until `StartOpening()` speaks that line, consuming the prepared voice once and only for the
same text. Vesper's warning is prefetched as soon as Trola's worker is idle. On the title both start as it appears,
and Start does not prepare them again (no second `Restarted`).

The walk waits for both, for at most `maximumHold` (6 s). If they are not ready by then the walk starts anyway:
Trola's line waits for its voice as any line does (its first phrase on screen) and falls back to a subtitle; Vesper's
line falls back to a subtitle after her 2-second voice wait. Neither can hold the opening: every stage is on the
approach's own clock. Should the director itself fail, it logs once, takes down the title, returns the camera home and
starts Trola directly for the rest of the session.

## Ownership

- `ExperienceDirector` (runtime-installed, like Vesper) owns the title and the approach: when the encounter starts,
  the cues, the fade, the title's lettering, Start, its fog, the skip button and the footsteps. It turns off the
  controller's auto-start. It builds the encounter's `RoadApproach` when it prepares the encounter, so Trola's watch
  and the title's move share it, and walks it once the camera lands. It also owns the walk into the camp, the outcome
  lettering and the end cards ([docs/entry.md](entry.md)) and the provoked defeat ([docs/defeat.md](defeat.md)); with
  `-xybridNoOpening` it still installs for those, without the title or the approach.
- `TitleShot` is the pure title timeline and camera (Showing with its drift, Leaving with the eased move and the
  lettering's fade, Done on the walk's first pose).
- `RoadApproach` is the pure timeline and camera path (stages, eased progress, walking motion, cues, skip).
  `MinimumHold` is `minimumHold` except after the title, where it is 0.
- `CampSoundscape` reads `ExperienceDirector.TitleMix` (1 on the title, eased to 0 by the move) for its title mix,
  as it reads `FadeAlpha` for the fades.
- `TrolaAtmosphere` stays the camera's single writer. `SetCinematicPose(position, rotation, fieldOfView, weight)`
  blends the director's pose with the drifting close-up; shake still applies on top, and the field of view is written
  only while a pose blends (and once more to restore it). The title renews its pose every frame like the walk, with
  the depth of field focused on the gate and then, by the end of the move, on Trola.
- `GatekeeperController` owns the encounter: `IsOpening`, `PrepareOpening`, `StartOpening`, `OpeningVoiceSettled`,
  and `IsSettling` / `FinishOpening` for the settle. `Restart`, `UseLineSource`, `Suspend` and a halt all end an
  opening. A pose that is not renewed every frame lapses in `TrolaAtmosphere`, so a stopped director can never leave
  the camera on the road.
- `SpiritDirector` owns Vesper's warning (`PrepareApproach`, `ApproachReady`, `SayApproach`, `EndApproach`); her voice
  may be heard while Trola waits, has ended, or has not started yet.
- `GatekeeperPerformer` layers the hand, shoulder and gaze movements over the idle. `TrolaWatch` uses
  `RoadApproach.Progress` to time the reaction and samples the same in-place walk clip as the camp residents.
  It saves the portrait mark after the camera route is calculated. A skip, restart or interruption restores it.
  Trola starts a fresh interval of eye contact when he reaches the mark and again at “Stop there”.
  The next listening beat cancels any lingering glance as the player takes a turn.
  If the watch marker or clip is missing, Trola waits at the portrait mark as before.

### Road dressing

**Xybrid ▸ Avatar Demo ▸ Build Road Approach** rebuilds the road group, widens the first three existing
plank sections in front of the gate and reconnects the watch marker, walk clip and dialogue gradient.
**Build Road Grass** refreshes just the low grass beds. Both use the existing licensed camp dependencies.

The opening looks almost level from `(0, 1.5, 15)` on the portrait’s 60 mm lens. A torch lights the shelter and
deliveries on the left. On the right, smoke drifts away from Trola toward a short windbreak and banner.
The central planks and his turn beside the fire need room for the walk, camp entry and knockdown.

Move `Road approach/Fireside watch/Trola at the fire` to change where Trola waits. Face its forward axis
toward the coals. Keep the actor itself on the portrait mark. If moving the hearth, adjust the firelight
and `CampSoundscape.HearthAt` along with it.

### Moonlit marsh

**Xybrid ▸ Avatar Demo ▸ Build Marsh Environment** refreshes the surroundings in the open
`GoblinSpeakingDemo` scene. The saved scene already includes them. If rebuilding the whole set, run
this last, after the dusk portrait, road and camp activity. The action replaces only
`Village Gate Set/Marsh environment`, reapplies the dusk sky, adjusts the road moonlight and fits
the worn ground past the last plank. It uses the same local Goblin War Camp assets as the road.

The two ground meshes share a world-space mud material. The banks, outer watch torches and crooked
trees are scene objects. `MarshAir` sways the rushes and adds mist, fireflies and distant flames
in Play Mode. The dusk sky material controls the moon's world direction and angular radius.
When adjusting the trees, check both the drifting title and the first road view at 16:9.
Leave the moon clear of the lettering, the banks clear of Trola's turn and the horizon hidden
at both ends of the palisade.

## Tuning

All on the runtime `ExperienceDirector` (Inspector in Play Mode), its `timing` block and, under
**Title (docs/approach.md)**, its `titleTiming` block:

| Setting | Default | Meaning |
| --- | --- | --- |
| `titleTiming.fadeInSeconds`, `letteringDelay`, `letteringSeconds` | 1.6, 0.6, 1.4 s | Fade from black into the title; when the lettering and Start fade in, and over how long. |
| `titleTiming.fadeOutSeconds`, `transitionSeconds` | 0.8, 3 s | After Start: the lettering's fade out and the eased move to the road. |
| `titleTiming.driftMeters`, `driftDegrees`, `driftPeriod` | 0.35 m, 0.5°, 30 s | The drift's reach and its slowest period (its layers run from about 16 to 38 s). |
| `titleBack`, `titleRise`, `titleSide` | 24, 2.6, −0.3 m | The title camera, from the close-up home along the road (about twice `startBack`). |
| `titleLookBeyond`, `titleLookHeight` | 1, 2.2 m | Its aim: past the middle of the gate, and above the ground. |
| `titleFieldOfView` | 0 (close-up lens) | A different lens for the title (the move then zooms). |
| `titleFog` | 0.6 | Fog density on the title, as a share of the scene's; 1 leaves it alone. |
| `titleText`, `titleStartLabel`, `titleFontSize` | NIGHT WATCH, Start, 116 | The lettering and the button. |
| `titleHeight`, `titleStartHeight` | 0.77, 0.2 | Heights from the bottom of the screen: the lettering in the sky above the watchtowers, Start over the road. |
| `minimumHold` / `maximumHold` | 1.2 / 6 s | Distant view before walking, waiting for speech (no minimum after the title). |
| `walkSeconds`, `accelerateSeconds`, `decelerateSeconds` | 9.6, 1.4, 2.4 s | The walk and its eased start and stop. |
| `warningAt` | 0.8 s | Vesper's warning, into the walk. |
| `challengeMeters` | 3 m | Trola's challenge, before the halt (after Vesper finishes). |
| `settleSeconds` | 1.2 s | Move into the close-up. |
| `strideMeters`, `bobMeters`, `swayMeters`, `rollDegrees` | 0.8, 0.016, 0.008, 0.2 | Walking motion at full pace. |
| `startBack`, `startRise`, `startSide` | 12.25, 0.21, −0.3 m | Start, from the close-up home along the road. |
| `arrivalBack`, `arrivalRise` | 0.95, 0.13 m | Where the walk halts. |
| `startLookRise` | 0.04 m | Initial aim above the portrait target, keeping the hearth and road in view. |
| `walkFieldOfView` | 0 (close-up lens) | A wider lens shows the ends of the palisade. |
| `fadeInSeconds`, `skipFadeSeconds` | 1, 0.35 s | Fades. |
| `footstepVolume` | 0.32 | Footfall level. |

`-xybridNoOpening` keeps the original immediate start, with no title or approach (the walk into the camp still runs).
`-xybridNoTitle` skips only the title and starts on the road. The self-test and speech validation never install the
director. F4 shows the title's or the opening's stage and whether each voice is ready.

## Validation

- `TitleShot` and `RoadApproach` timelines, the opening text, Vesper's approach lines and the footfall are covered by
  the Editor confirmation; `DecisionChecks` checks the opening text and `SpiritAudioChecks` the footfall headlessly.
- Play Mode review: the title (framing, drift, sound, the voices preparing behind it), Start and Enter, the move
  landing on the road with the walk starting at once, first approach (warning heard, challenge as the walk slows,
  settle before the name prompt), Space and the button, Try again after each ending (the road, not the title), a
  debug restart during the title, `-xybridNoTitle`, F7 off, and a missing voice.
