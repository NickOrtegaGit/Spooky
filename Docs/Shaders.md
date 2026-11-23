# Shaders

Notes for making Spooky look good.

## Built

Shaders live in `Assets/Shaders/`.

- **`Spooky/SpriteFlash`** — replaces a sprite's RGB while keeping its alpha,
  for the interact highlight. `SpriteRenderer.color` multiplies, so white
  tint is a no-op; this is why a shader was needed. See [[Tasks]].
- **`Spooky/VhsDistortion`** — fullscreen cassette-tape pass: wobble,
  tracking band, chromatic aberration, scanlines, grain, desaturation,
  vignette. Every artifact scales off one `_Strength`, and at 0 it early-outs
  and returns the frame untouched, so the pass is free to leave enabled.

`VhsRenderFeature` injects it as a Renderer Feature on `Renderer2D`;
`VhsController` drives `_Strength` from gameplay — a baseline, plus monster
proximity, plus being caught, plus being in a task panel, eased together.
Entirely local: each client computes its own dread from the monster's
replicated position, and nothing crosses the wire.

As built, **each scene has its own `VhsController` object** (MainMenu,
Character, Van, SampleScene) rather than one persistent one — equivalent,
since only one exists at a time. Never two in one scene: they would fight
over the same material each frame.

**Tuning the monster's distortion** is on the *house's* controller
(SampleScene), not the menu's. Set 2026-11-10 after it felt too strong: base
0.2, proximity strength 0.3 (peak 0.5 together, was 0.85), far 12, near 3,
falloff 3 (calm until close). Line of sight is off, so it builds through
walls — a warning, by choice. Material knobs change how it *looks*;
controller knobs change how *strong* it gets.

**CRT layer (2026-10-16).** Under the VHS effect, the same shader draws an
old television that does **not** follow `_Strength`: scanlines, phosphor glow
(bright colors bleed sideways into dark, as in *Faith*), and tube curvature.
The tape reacts to gameplay; the TV it plays on is always on. Scanline rows
are a **whole number of screen pixels** tall, about one per art row
(`_CrtArtRows` = 320, the art height at camera Size 10) — fractional rows beat
against the pixel grid and come out uneven, the same problem as non-integer
pixel-art scaling. Overlay UI draws after the pass and is untouched; a canvas
on Screen Space - Camera would be included.

**Getting UI under the effect.** A Screen Space - **Overlay** canvas draws
after the camera, past the VHS pass. A Screen Space - **Camera** canvas
(Render Camera = Main Camera, Plane Distance 5, Order 100) is rendered by the
camera and gets the effect — done for the main menu's buttons. The tube's
curvature bends the picture but not click positions; negligible near the
centre, visible near corners.

**The cursor** is a sprite drawn in game (`SoftwareCursor`, on the persistent
object, with its own Screen Space - Camera canvas re-attached to each scene's
main camera) so it gets the effect too. A hardware cursor is drawn by the OS
on top of the finished frame and never can. It hides while play locks the
cursor, and is sized in whole screen pixels per art pixel.

**To switch back to the pre-CRT look:** untick **CRT Enabled** on the VHS
material. With it off the shader is exactly what it was before 2026-10-16 —
the CRT code is skipped entirely. The code itself is also in git history,
from the commit before the CRT layer was added.

Tunables sit in two places on purpose: the **material** holds the authoring
knobs (how deep the wobble, how tall the band), and the **controller** holds
the gameplay response. `VhsController.overrideStrength` pins the effect at a
fixed value in play mode for dialing the material in.

Gotchas:

- `Blit.hlsl` is in **core**, not universal:
  `Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl`.
- The Renderer Feature uses the **Render Graph** API. With Compatibility Mode
  on in Graphics settings, `RecordRenderGraph` never runs and nothing draws.
- The material is a project **asset**, so `_Strength` persists between play
  sessions. `OnDisable` resets it to 0.
- **Never animate with `_Time`.** Unity's shader time restarts at every scene
  load, which made the tape visibly restart at each cut. The shader runs on
  `_VhsTime`, a global set by `VhsController` every frame from
  `Time.unscaledTime` (2026-11-10). It is declared outside the Properties
  block on purpose — a material property would override the global.
- **Strength carries across scenes.** Each scene has its own controller; the
  outgoing one stores its strength in a static and the incoming one starts
  from it rather than snapping to its baseline.

## What a shader is

A small program that runs **on the GPU**, in parallel, once per pixel. The
part that matters for 2D is the **fragment shader**, which answers one
question millions of times a frame:

> For this one pixel, what color should it be?

Conceptually:

```
color = texture(sprite, uv)       // the artist's pixel at this spot
color.rgb *= vec3(1.0, 0.3, 0.3)  // math on it — here, tint red
return color
```

`uv` is the position on the sprite (0-1 across). Every effect — tint, glow,
dissolve, fog, ripple — is some variation of "look up a pixel, do math."

The constraint that follows from parallelism: **a pixel cannot see what any
other pixel decided.** No loops over neighbors, no shared state. Effects that
seem to need it (blur, outlines) work by sampling the texture multiple times
at offsets instead.

## Two ways to write them in Unity

| | Shader Graph | HLSL |
|---|---|---|
| Form | Visual node editor | Text code |
| Preview | Live as you build | Recompile to see |
| Ships with URP | Yes | Yes |
| Good for | Learning, most 2D effects | Full control, unusual work |

**Start with Shader Graph.** Seeing the result change as you wire nodes is
how the operations actually become intuitive. Graduate to HLSL once the
concepts are familiar — that is also the version worth showing someone who
asks whether you really know shaders.

## Highest impact for this game, in order

Darkness *is* the horror mechanic here, so lighting pays off more than any
individual effect.

### 1. URP 2D Lights (not a shader — a feature)

Already available; this is why URP was chosen over built-in. See
[[Art Pipeline]].

- **Global Light 2D** — already in the scene. Drop its intensity and the
  room goes dark. Do this first; it costs nothing. (Was 0.08; going to ~0
  with the dark-vision layer below.)
- **Spot Light 2D** parented to the player — a flashlight cone.
- **Point Light 2D** on lamps, candles, task objects.

#### The darkness: three layers (2026-10-16, built and verified)

Flat 2D darkness is a dilemma: pitch black shows nothing, and any ambient
light shows everything. The answer is darkness by **distance**:

| Layer | Light | Who sees it | Flashlight |
|---|---|---|---|
| Far away | Global Light 2D near **0** | — | — |
| Eyes adjusted | `DarkVision`: large, very dim, cold blue Point Light (radius 1 → 9) | **owner only** | kept |
| Real light | warm bubble, `PlayerLightControl` — the Player's **Spot Light 2D** child (radius 2.5 → 4, enlarged 2026-11-10) | everyone | suppressed |

The dim layer is how well *you* see, not light, so only the owner's copy has
it on — otherwise a teammate's eyesight lights the room on your screen. It
must be a separate light from the bubble: different audience, different
flashlight rule, and a bright core plus a long faint tail needs two lights
stacked. Room occlusion stops its large radius leaking through walls.
Warm means lit; blue means barely seeing.

Possible later: eyes that adjust — the dim zone grows the longer you stay in
the dark and shrinks after bright light.

#### Moonlight in the backyard (2026-11-19, built, not yet confirmed)

`Assets/Scripts/Rendering/Moonlight.cs` on a **Freeform Light 2D** covering
the backyard: cold blue-grey, low intensity, so outdoors reads as night by
colour contrast with the warm bubble — not by brightness.

- **Clouds:** Perlin noise drifts the intensity between Min and Max
  (0.15–0.35) over roughly Cloud Seconds (15). Contrast stretches the noise
  so it reaches the dark and clear ends.
- **Same sky for everyone, nothing replicated:** the noise runs on NGO
  server time, so players in the yard see the same dark spell together.
- **Match Room Shape** (component context menu) copies the backyard Room's
  polygon into the light's shape. Room occlusion hides it from anyone
  indoors, so it needs no on/off logic.
- Keep it dim: the yard edges should stay dark, or rescues get too safe
  ([[Capture and Rescue]]).
- Later: shadow casters on fence and trees, ground fog, a colour shift while
  someone is held captive.
- **Direction change (2026-11-19):** a lit yard read as too even. Plan: the
  moon drops to a faint base (≈0.03–0.1) and **lamps** light the yard in
  pools with dark gaps — places to sneak and places to be exposed.

#### Lamp flicker (2026-11-19, built, not yet confirmed)

`Assets/Scripts/Rendering/LampFlicker.cs` on any Light 2D: a faint constant
waver (Perlin), plus occasional **stutters** — rapid on/off blinks — decided
per check window by chance. Optionally fades a glow sprite's alpha and a
buzz AudioSource's volume with the light.

- **Same flicker on every client, nothing replicated:** time comes from
  `SharedClock` (NGO server time; `Moonlight` uses it too) and every random
  choice is a **hash** of the lamp, the time slot and a channel — not
  `Random`, which would differ per machine.
- Each lamp's pattern is seeded from its **position**, so lamps flicker
  independently with no setup; **Seed** re-rolls one.

### 2. Vision / fog-of-war mask

Only show what is lit or in line of sight. Thematically exact for a
monster-hunting game, and it pairs with the raycast logic [[Monster AI]]
already uses for detection.

### 3. Post-processing via Volume

Vignette, chromatic aberration, desaturation when the monster is near. URP
does these through a **Volume** component — **no shader writing required**.
Cheap dread.

### 4. Sprite effects

Currently the caught state tints by setting `SpriteRenderer.color` (see
[[Player]]). A shader could do a proper white flash, an outline, or a
dissolve instead.

## Watch out: 2D lights vs. pixel art

Smooth gradient lighting over 16x16 pixel art can look muddy — the light has
more color resolution than the art does, so it washes out the deliberate
palette.

Known fixes:

- Palette-quantize the light output (snap lighting to N steps)
- Render lit at low resolution, then upscale
- Keep lights hard-edged rather than soft falloff

Worth deciding the look **before** building a lot of art around it.

## Scope warning

Shaders are a rabbit hole with no bottom. [[Architecture]] is explicit that
this project's differentiator is **networking**, not visuals — a beautiful
game with no working multiplayer misses the point of building it.

Budget accordingly: lighting and a Volume profile get most of the visual
payoff for very little time. Save deep shader work for after v2 Relay works.

## First session plan

1. Turn down the existing **Global Light 2D**, watch the room go dark
2. Add a **Spot Light 2D** to the Player prefab as a flashlight
3. Add a **Volume** with a vignette
4. *Then* open Shader Graph and make something simple pulse or flash

## Resources

- Unity's Shader Graph docs (bundled with the package — Window > Shader Graph)
- The Book of Shaders (thebookofshaders.com) — best intro to fragment shader
  thinking, not Unity-specific

## Y-sorting: in front or behind by height (2026-11-23, built, not yet confirmed)

Walk up to a prop from below and you are in front of it; from above, it
covers you. Done by the **renderer**, not per object:

- **Renderer2D** (`Assets/Settings/Renderer2D.asset`): Transparency Sort Mode
  **Custom Axis**, axis **(0, 1, 0)**. Found 2026-11-23 still on *Default* —
  the axis was set but ignored, so nothing had ever Y-sorted.
- Y-sorting only decides between sprites with the **same sorting layer and
  Order in Layer**. A higher order always wins, whatever the height.
- **Sprite Sort Point = Pivot**, and pivots at the feet (Aseprite import:
  Bottom Center). With *Center*, a tall tree sorts by its middle.

`Assets/Scripts/Rendering/YSort.cs` puts any object into that shared bucket:
order **100** (`YSort.WorldOrder`, the player's), sort point Pivot, and a
**Sorting Group** when the object has several sprites, so they sort as one
at the object's origin. Add it to a prefab, or multi-select and Add
Component. Colliders are separate — a base-only BoxCollider2D stops walking
through; the sorting handles the look.

Exceptions to watch: the held flashlight's fixed 95 / 105 orders (it can
show over a tree the player is behind); the Monster prefab at **101**, which
always draws over the player; `vertical_door` at 200.
