# Interface skin

The night watch's interface can wear frames and bars from Synty's **INTERFACE Dark Fantasy HUD** pack. The lettering
stays Cinzel: no pack fonts and no TextMeshPro. The pack is paid art, so it is a local, gitignored dependency like the
other Synty packs, and it is optional. Without it the interface looks exactly as it did before.

## What is skinned

| Element | Look |
| --- | --- |
| Answer choices (night watch), Start, Try again | Dark fill inside the spiked frame (`Frame_Box_Medium_12`). |
| Standing moves (Praise the wall, Ask about the camp, Offer coin), Hints, Enter camp, Send, Skip opening | The same fill, no frame. |
| ACCESS GRANTED, ACCESS DENIED, THROWN OUT | One shared banner: a dark band fading at either end, the spiked bar above it in two halves meeting at the centre (`Bar_04_Left`, `Bar_04_Right`) and the bar below (`Bar_13`). Not on the plain "Inside the camp" card. |
| Trola's subtitle | His name, **Gatekeeper**, in plain lettering at the screen's bottom-left corner while he has a line. No background and no bar behind the line: the dialogue shade gives it its contrast. |
| ACCESS DENIED's reason | A parchment bar behind it. |

Nothing may look like a recommended answer. Every answer gets the same frame and fill; there is no pre-lit or arrowed
button. The red **Threaten him (defeat)** button is the Editor-only test action and is unchanged.

The conversation screen no longer names him: the corner says "Gatekeeper", the voice hint reads "Hold Option to
answer · Tab for hints", and a spoken answer that arrives too late flashes "He moved on". Ending reasons keep his
name ("Trola wasn't convinced.").

Layout, `Text` components, button names and the subtitle's text are unchanged, so phrase-by-phrase subtitles, spoken
choices and `GatekeeperSelfTest` behave exactly as before. The skin adds sprites behind and around them, his name, and
moves one line:

- The fill goes on each button's own image, so the existing colours, the hover tint and the amber spoken-choice
  flash still apply.
- A frame is a child of its button named `Frame`, behind the label. The choice row's direct children are still only
  the choices.
- His name is a `Text` named `Speaker` on the dialogue canvas, anchored to its bottom-left corner below the standing
  moves, so it holds at any screen size and never meets the choices. It shows while he has a line, hides when the
  line is empty and fades with the subtitle when Vesper dims it. It does not follow the night lift. Its rect keeps its
  size, so uGUI would not re-rasterise it when the canvas scale changes (a resized window or Game view) and it would
  blur; `GatekeeperView` rebuilds the dialogue canvas's text whenever that scale changes.
- The voice hint ("Hold Option to answer · Tab for hints") held that corner, so with the skin it is centred under the
  choices instead. Without the skin it stays at the bottom left.
- The parchment bar behind the line is still available (`subtitleBar`), but off. With it on, the bar is a sibling of
  the subtitle, behind it, fitted to the whole plain line with a private `TextGenerator`, so the subtitle itself is
  never touched (`ShownLine` stays the plain line).

## Dialogue shade

The dark gradient behind the dialogue fades out smoothly, in the style of Baldur's Gate 3. It is darkest under the
choices and thins to nothing well above the subtitle, with no visible top edge. The scene's own shade rose steeply
at its top (alpha 0.96 × √(1 − t)) and drew a line across the screen. `GatekeeperView` replaces it at runtime, with
or without the pack: alpha `shadeDarkness × (1 − smoothstep(t))^shadeFalloff` over the bottom `shadeHeight` of the
screen (defaults 0.72, 1.5, 0.46).

## Setup

1. Download the pack (v1.1.2, Unity 2022.3) from Synty.
2. Stage the six sprites it uses (about 300 KB) with their own `.meta` files:

   ```sh
   python3 tools/setup_synty_hud.py --from ~/Downloads/INTERFACE_Dark_Fantasy_HUD_Unity_2022_3_v1_1_2.unitypackage
   ```

   `--dry-run` verifies and prints the plan without writing. A second run reports "Already staged".
3. In the Editor: **Xybrid > Avatar Demo > Build Interface Skin** (batch mode:
   `-executeMethod XybridInterfaceSkin.Build`). It points
   `Assets/XybridAvatarDemo/Resources/GatekeeperSkin.asset` at the staged sprites and writes nothing else. The
   asset is in Git; it holds GUID references only, never the art.

The script reads the archive member by member and never extracts it. It accepts only regular
`<guid>/asset`, `asset.meta` and `pathname` members for the pinned GUIDs. It checks each member's size before
reading it, and checks every file's SHA-256 and the pack's own path against pack v1.1.2. Destinations come from the
script's own table. It writes through `.partial` files, and never overwrites an existing folder `.meta`. It is not in
`local-assets.json`, like Vesper's voice.

Importing the whole pack through Unity is untested. It brings the pack's scripts and a helper that edits the
package manifest. The script stages only what the skin needs.

## The fallback

`GatekeeperSkin.Current` loads the asset from `Resources`. It is null when the asset is missing, when any sprite
reference is missing (the pack is not staged), or with `-xybridNoSkin`. Every caller then runs the code it ran
before. The helpers never throw; a problem is logged as a warning and the element stays plain. An exception in
`ExperienceDirector` would switch off the title, approach and lettering for the session, so this matters. F4 and
the session dump show which applies: "Interface skin: Synty Dark Fantasy frames", "plain (pack not staged …)" or
"off (-xybridNoSkin)".

## Tuning

Everything is on `GatekeeperSkin.asset`, in canvas units (1920 × 1080 reference):

| Field | Default | Effect |
| --- | --- | --- |
| `frameTint` | 0.74 grey | The frame's colour (the sprite is pale steel). |
| `fillMultiplier` | 4.4 | The fill's smallest pixels-per-unit multiplier; higher keeps its shaded rim narrower. |
| `bandColor`, `bandSize`, `bandFade` | near-black 0.94, 1400 × 150, 0.13 | The banner's band and how much of each end fades. |
| `topBarHalfWidth`, `bottomBarWidth`, `barHeight`, `barTint` | 450, 850, 64, white | The banner's bars. |
| `subtitleBar` | off | Draw the parchment bar behind the subtitle. |
| `subtitleBarColor`, `subtitlePadding`, `subtitleMinHeight` | dark teal 0.6, 64 × 12, 60 | The subtitle bar, when on. |
| `parchmentMultiplier` | 4 | Scale of the parchment's torn edges. |
| `speakerName`, `speakerColor`, `speakerFontSize` | Gatekeeper, ice blue, 28 | His name in the corner. |
| `speakerMargin` | 40 × 16 | The name's distance from the screen's left and bottom edges. The standing moves start 56 above the bottom. |
| `reasonBarColor`, `reasonPadding` | near-black 0.9, 70 × 12 | ACCESS DENIED's reason bar. |

uGUI shrinks sliced borders that do not fit, per axis, which squashes the corners on short buttons. So the frame's
pixels-per-unit multiplier is 396 / button height, and it overhangs the button by 52 / multiplier vertically and
62 / multiplier horizontally. That keeps the corners undistorted and lands the frame's line on the fill's edge. The
bars have no vertical border, so their multiplier is exactly 128 / `barHeight`. On the 52-unit answer buttons the
frame's line is about 2 units thick; taller answer buttons would make it heavier.

## Not in this pass

Key-cap art for the Option prompt, a frame for Vesper's line, the pack's strike vignette, the typed reply field and
hover highlight art.
