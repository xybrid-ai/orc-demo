# Provoked defeat

In [Night Watch](night-watch.md), an explicit threat ends the encounter
`Expelled`, even after admission. The gate closes and Trola finishes his
line before striking. Exhausting patience or failing the verdict ends
`Refused`. The player stays at the gate with **ACCESS DENIED**, the reason
and **Try again**. Only `Expelled` starts a strike.

## From the last word to the card

| When | What happens |
| --- | --- |
| 0.25 s after Trola finishes | The admission banner clears. Trola draws his elbow back below his shoulder. Vesper prepares her reaction silently. |
| 0.36 s into the strike | Trola's torso has started turning and his arm begins to extend. The camera holds the close-up. |
| 0.58 s into the strike | Contact triggers the recoil, a brief dip in brightness, a body thud and a single drum hit. Dialogue fades and the score falls away to wind and fire. Trola follows through and recovers. |
| 0.93 s after contact | The player lands with a smaller thud and a slight bounce, looking up at Trola. |
| 0.55 s after landing | The view fades to black over 0.75 s. After 0.12 s of black, **THROWN OUT**, the reason and **Try again** fade in together over 1 s. |
| The card reaches 95% opacity | Vesper speaks above the heading. **Try again** is already available and can interrupt her. |

The first reaction and the shorter repeat come from `vesper.defeat_first`
and `vesper.defeat_again` in [TrolaNightWatch.json](../Assets/XybridAvatarDemo/Scenarios/TrolaNightWatch.json).
Legacy encounters keep the defeat lines in `Resources/Spirit/SpiritLines.json`.
The card stays until the player restarts, including when Vesper is muted,
uses subtitles alone or finishes early.

## Timing and ownership

- `GatekeeperPerformer` applies `TrolaStrike` after the idle, mood and roar
  offsets in `LateUpdate`. It aims the upper arm and forearm in character
  space and raises `StrikeImpact` after writing the pose. The torso leads
  the arm and keeps turning through contact.
- `ExperienceDirector` starts `Knockdown` and cues the thud and
  `CampSoundscape.Strike()` on that event. A fallback timer allows the fall
  to proceed if the performer is missing or the event never arrives.
  `TrolaAtmosphere` applies the pose after the performer and remains the
  sole camera writer.
- `Knockdown` times recoil, fall, landing, blackout and the card.
  `OutcomeLettering` controls the card fade. Voice playback has no part
  in either clock. F4 shows the current stage and elapsed seconds.
- `SpiritDirector` prefetches during the wind-up. The director cues the
  reaction once the heading is readable. `SpiritPresence` uses the existing
  phrase reveal on the card canvas at 83% of screen height, above the
  heading at 60%. Restart cancels playback, clears the line and returns
  the subtitle to its normal canvas.
- **Try again** replays the road approach. A restart or debug jump also
  clears the strike, cinematic pose, fade, lettering and card.

## Tuning

The runtime settings live on `GatekeeperPerformer.strike` and
`ExperienceDirector.defeatTiming`. The director also exposes `strikeDelay`,
`impactVolume`, `impactDip`, `dazed` and `impactRecover`. The heading shares
[the outcome lettering settings](entry.md#tuning).

| Settings | Defaults |
| --- | --- |
| Wind-up, swing, follow-through, recovery | 0.36, 0.22, 0.25, 0.85 s |
| Torso twist and lean at wind-up, then contact | 18° and −4°, then −21° and 14° |
| Recoil and fall | 0.17 and 0.76 s |
| Recoil distance, rise, pitch and roll | 0.18 m, 0.012 m, 2.5°, 2° |
| Ground height, backward and sideways travel, roll | 0.3 m, 0.55 m, 0.25 m, 34° |
| Impact shake, decay and landing bounce | 0.014 m and 1.1°, 0.32 s, 0.025 m |
| Landing hold, fade and pause before lettering | 0.55, 0.75, 0.12 s |

## Editor check

Threaten Trola after admission. Check that the gate closes, the contact
and thud coincide, and Vesper starts over the readable card. Retry during
her line and check the road for leftover subtitles or speech. On a fresh
encounter offer coin three times. The calm refusal should leave the gate
in view without a strike, fall or blackout.
