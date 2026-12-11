# Tasks

The interaction system and the minigame framework are built. What is missing
is real minigames — the panel currently runs a placeholder timer.

## Built

`Assets/Scripts/Tasks/`

- **`Interactable`** — base class. Proximity highlight via a
  `MaterialPropertyBlock` driving the `Spooky/SpriteFlash` shader.
  `Interact()` is virtual; minigames override it.
- **`TaskObject : Interactable`** — completion in a `NetworkVariable<bool>`,
  set server-side. Also holds `occupantClientId` (a `NetworkVariable<ulong>`,
  `ulong.MaxValue` meaning free), so a task can only be worked by one player
  at a time. `Interact` claims the task and RPCs the *starting client only*
  to run the minigame; `ReportFailServerRpc` / `ReportCompleteServerRpc` come
  back the other way. A completed task disables its collider, so it stops
  being detectable at all.
- **`PlayerInteractor`** — owner-side `OverlapCircleAll` on the
  `Interactable` layer, E to interact. **The server re-checks range** in the
  RPC, so a client cannot claim to use a task across the map.
- **`TaskTracker`** — counts completions, replicated. Needs its **own**
  GameObject with a NetworkObject: NGO forbids NetworkBehaviours on the
  NetworkManager object.

`Assets/Scripts/Minigames/`

- **`Minigame`** — abstract base. Local only. Subclasses call `Complete()` or
  `Fail()`; the runner handles the rest.
- **`MinigameRunner`** — plain MonoBehaviour singleton in the scene (no
  NetworkObject) holding the one minigame the local player is doing.
  `ForceExit()` bails out without success, for when the player is caught.
- **`PanelMinigame : Minigame`** — the shared presentation every task gets: a
  dark overlay fades in and a panel slides up from the bottom, then both
  reverse on the way out. `InputReady` gates input until the panel is up;
  `EndSequence(bool)` is the hook for a per-minigame flourish (the
  typewriter's shake) before the slide-down. **This is the seam real
  minigames plug into.**
- **`PanelTaskMinigame : PanelMinigame`** — the current placeholder. Sit on
  the panel 5 seconds uninterrupted to complete; **X** backs out. Visible
  countdown. Replaced per-task by real minigames.
- **`PanelTestMinigame`**, **`PlaceholderMinigame`** — earlier test harnesses,
  kept until the real minigames land.

### The panel

Visually the panel is the **FNAF camera-flip**: it slides up over the world,
you are committed while it is up, and dropping it returns you to play. Every
task shares that framing, so a new minigame only has to fill the panel.

**Every panel prefab's Canvas Scaler must be Scale With Screen Size, 1920x1080,
Match 1.** Constant Pixel Size looks right in the zoomed Game view and shrinks
in a fullscreen build. See [[Progress Log]] 2026-10-08.

**A RawImage showing pixel art gets `IntegerScaleRawImage`, and its canvas
gets Pixel Perfect.** The canvas scales by an arbitrary factor, so art pixels
land on 8 or 9 screen pixels unevenly; the component picks the largest whole
multiple that fits under `maxScreenHeight`. That value is the size knob — use
the same one on every panel so minigames match. Text that should stay on the
art is a child of the RawImage, anchored to it.

### Why the highlight needed a shader

`SpriteRenderer.color` **multiplies** the texture, so setting it white
changes nothing (`white x art = art`). Making a sprite fully white requires
replacing RGB, not tinting — hence `Assets/Art/Shaders/SpriteFlash.shader`.
See [[Shaders]].

## v1 requirements

Small **fixed** task list. Randomization is v3, after procedural generation.

Each task needs:

- A networked object players can interact with
- Completion state replicated to all clients (NetworkVariable)
- Server-authoritative validation — the host decides a task is complete, not
  the client claiming it

## Two kinds of task (concept, 2026-12-08)

**Not built — concept only.** Tasks split into two types:

| | **Minigame** | **Fetch quest** |
|---|---|---|
| The work | at the task object, in the panel | out in the house, finding things |
| E on the task object | opens the minigame panel | hands in a carried item |
| Risk | committed, stuck in one spot while the panel is up | wandering the house, often far from a hiding spot |
| Built so far | dish stack, sink ducky | — |

**Why:** fetch quests make **exploring** worth doing — every room might hold
something you need — and they pad out the round's length without another
panel. The two types also play differently against the monster: a minigame
holds you still while it comes to you; a fetch quest sends you out to meet
it.

### Fetch quests

Items for a task are **scattered around the map**. Players find them, carry
them to the task object, and hand them in. Enough handed in and the task is
complete — counted in `TaskTracker` like any other task, so the win
condition does not change.

Ideas so far:

- **Laundry.** Clothing items lie around the house; bring a set number of
  them to the washer.
- **Library books.** Books scattered across the map go back to **specific
  bookcases** in the library — the right book on the right shelf, which adds
  a small matching puzzle on top of the search.

How it fits what is built:

- The items are ordinary **carryables** ([[Items]]): picked up with E, held
  in the one slot, dropped on Q, **dropped where you are caught**.
- Handing in is a normal **interaction** on the task object — highlight,
  E prompt, server range check — so it reuses the task schema below. Only
  what E does differs.
- **The server counts the hand-ins** and decides when the task is done, the
  same authority rule as minigames. Nothing a client claims is trusted.
- **Discovery stays unwaypointed**: the task list says *"Do the laundry"*,
  not where the clothes are.
- Item spots are **fixed by hand in v1**; random placement belongs with the
  v3 randomization.

### Built 2026-12-09: the laundry (not yet confirmed in play)

`Assets/Scripts/Tasks/Laundry/`. Bring **Required Count** (Inspector) pieces
of clothing to the washer; ~30 are placed around the house, so most are
spares.

- **`ClothingItem : CarryableItem`** — a marker so the washer can tell
  laundry from a flashlight. Ground and held sprites per piece.
- **`LaundryWasher : TaskObject`** — E while holding clothing loads it: the
  piece despawns, the door opens and shuts, the host counts. The last piece
  closes the door and runs the wash for **Wash Seconds**; then the task is
  complete. Phases **Idle → Loading → Closing → Washing → Done**, host-timed
  and replicated. Another load while the door is open keeps it open.
- The prompt shows **only to a player holding clothing**, and not while the
  door is closing or washing.
- Progress is **console only** ("Laundry: 3/5 loaded.") until there is a task
  list UI.
- Animator bools, each optional: **Open**, **Washing**, **Done** (Done points
  at whichever end state Nick picks).
- `TaskObject.ServerComplete()` lets a task finish on the host, not only
  from a minigame; `PlayerItemSlot.ServerTakeHeld()` takes an item without
  dropping it.
- **Confirmed working in play 2026-12-10** (single pieces).

### Built 2026-12-10: the laundry basket (not yet confirmed in play)

**`LaundryBasket : CarryableItem`**, picked up and dropped like any item.

- Held, **E on clothing puts it in the basket** (the piece despawns; the
  basket keeps a replicated count). Prompt text reads "Put in basket"
  (`Interactable.PromptFor`, which nothing displays yet — the bubble has no
  text).
- **Full basket: clothing shows no prompt** and E does nothing. Drop the basket
  to grab a single piece.
- **E on the washer loads only what it still needs**: 2 left and 3 in the
  basket loads 2 and keeps 1. One door cycle per load.
- **Dropped (Q, hiding, caught), it keeps its clothes.**
- Holding a piece and pressing E on the basket is the normal swap.
- **Per-level table (Inspector `Loads`):** sprite, walk ×, sprint ×,
  can sprint. Element 0 is empty; its length sets capacity (4 entries =
  holds 3). Defaults 0.9 / 0.8 / 0.7 / 0.6, no sprint at 3. The same sprite
  serves floor and hand.
- Generic hooks: `CarryableItem.WalkMultiplier` / `SprintMultiplier` /
  `AllowsSprint`, read by `PlayerMovement` on the host (velocity) and the
  owner (sprint animation). The door burst checks the slowed sprint speed.
  `PlayerItemSlot.HeldOnAnyClient` / `HeldBy<T>()` find the held item on
  any client.

### Decided (2026-12-08)

- **One item at a time still applies.** Every quest item is its own trip,
  and carrying one means putting down whatever you held.
- **A basket item (built 2026-12-10, see above):** a carryable that scoops up several clothing
  items at once to speed the laundry up — but it has to be **found first**,
  so it is a reward for exploring, not a given.
- **Shared progress for now:** anyone can hand in toward any task. Later,
  once every task exists, tasks may be **assigned to specific players**
  (Among Us style).
- **No noise** from carrying, picking up or handing in — for now.
- **Hiding drops whatever you hold** — quest item or flashlight — where you
  stood as you got in (built 2026-12-08, see [[Items]]).

### Still open

- **Spares:** exactly enough items, or a few extra? (Leaning spares; not
  important yet.)
- **Books:** probably **color-coded** to their bookcase; details later. Is a
  wrong shelf rejected, or just not counted?
- **Laundry:** washer or dryer? Does it end with a short minigame (loading,
  starting the machine), or is the last hand-in the completion?

### Build notes (when it is time)

A sketch, not a decision: a `FetchItem : CarryableItem` tagged with which
quest it belongs to (and which shelf, for books), and a fetch-quest
`TaskObject` whose `Interact` checks the interacting player's held item on
the server, consumes it (despawn), and counts it in a replicated
`NetworkVariable`. Complete at the required count.

## Task schema

Every task starts the same way:

1. Player enters interact range
2. The object highlights (`Spooky/SpriteFlash`)
3. "Press E" prompt appears above the player's head
4. E starts the task

So a task is: **a GameObject with a sprite, a collider, a NetworkObject, and
a `TaskObject` subclass.** What differs between tasks is only what happens
after E — the minigame itself, or for a fetch quest, handing in an item.

### The minigame is local

A minigame runs **entirely on the client doing it**. Only three things cross
the network:

- **start** — so the server knows this task is occupied
- **fail** — returns to normal play, task stays incomplete
- **complete** — server marks the task done, replicated to everyone

Keystrokes, progress, and UI state never replicate. This keeps minigames
cheap to write and means a new one needs no networking work beyond calling
those three.

## Settled design

See [[Gameplay Loop]] for the full round.

- **Interaction:** proximity + keypress. Popup above the player's head,
  object highlights white.
- **Duration:** each task is a **minigame** or a **fetch quest** (see Two
  kinds of task), never a hold-to-complete bar. Long enough that the monster
  arriving matters.
- **Discovery:** tasks are described, never waypointed. "Cook something"
  means find the kitchen yourself.
- **Win condition:** all tasks complete -> the entrance unlocks -> escape
  through it.
- **Noise:** doing a task attracts the monster. Tasks summon the threat.

### Built: the dish stack

`Assets/Scripts/Minigames/DishStack*.cs`. Stack plates without dropping one on
the table.

A plate slides across the top of the stack; space stops it and it falls a
short distance onto the pile. Land it lopsided and the stack tips. Slide speed
rises per plate, so it tightens as you go. **X** leaves at any time — progress
is lost and the next attempt starts fresh.

A **static base plate** spawns first so the opening plate has something to
land on; without it the first drop is an instant loss.

**The stage is real 2D physics**, living far from the house at (500, 500) on
its own `DishStage` layer, filmed by its own orthographic camera into a
RenderTexture the panel displays through a RawImage. UI space has no physics,
and hand-rolled tipping would not feel the same.

`DishStackStage` is a scene singleton for the same reason `PatrolRoute` is:
the panel is a prefab and cannot hold scene references.

Gotchas, all of which cost time:

- **Render features run on off-screen cameras too.** `RoomOcclusionFeature`
  and `VhsRenderFeature` were painting over the stage's RenderTexture — the
  stage sits outside every room, so occlusion blacked it out entirely. Both
  now skip any camera with a `targetTexture`. A `cameraType == Game` check is
  **not** enough; an off-screen camera is still a Game camera.
- The table needs **two colliders**: a solid one plates land on, and a
  separate trigger as the fail zone. One collider cannot do both — a trigger
  does not block, and `OnTriggerEnter2D` never fires on a non-trigger.
- Collider **Density** only matters with **Use Auto Mass** on the Rigidbody2D.
  Two colliders at different densities give a plate a center-weighted mass.
- A RenderTexture wants `R8G8B8A8_SRGB` and **Point** filtering. UNORM renders
  dark; bilinear renders soft.
- (Now handled by `IntegerScaleRawImage`, 2026-10-15; the stage texture is
  64x64 Point, the backdrop's real resolution.) For crisp pixels the RawImage
  must be an **integer multiple** of the stage
  art: 64px art → 512 (8x). Anything else resamples unevenly.
- **Each plate sorts one order above the last** (2026-10-16). Plates on one
  shared order overlap in an arbitrary order, so a landing plate could draw
  behind the one under it. Anything meant to draw over the plates needs an
  order well above the top of a full stack (~prefab order + 7).
- Unity's `Light` and `Light 2D` are different components — the 3D one does
  nothing to sprites. Already in [[Progress Log]]; hit again anyway.

### Built: the sink ducky

*"The baby's rubber ducky went down the sink."* Fish it out with a hook on a
string without touching anything. Designed 2026-10-13, **built and verified
2026-10-15**. `Assets/Scripts/Minigames/SinkDucky*.cs`, `SinkHook.cs`.

**The view.** The panel shows the inside of the drain pipe: a narrow vertical
shaft, bathroom tiles either side. The hook stays at the **center** of the
panel, hanging from a string drawn as a **straight line from the top edge of
the panel** to the hook. Hook and string stay put on screen; only the pipe and
obstacles **scroll up** past them at a fixed pace, so it reads as descending.

**Controls.** **A and D** move the **top of the string** left and right; the
hook is never moved directly. It hangs below and **swings as a pendulum**.
Holding a key accelerates the string's top toward a top speed; releasing
brakes it. A **brief tap** moves it slightly and barely sways the hook. A
**long hold** covers more ground, and stopping from that speed throws a wide
swing. The descent speed is not the player's to control.

The swing is not scripted: a pendulum swings when its pivot speeds up or
slows down, so the tap-versus-hold trade-off falls out of the physics.
Tunables are acceleration, top speed and braking (harder braking, bigger
swing on stop). The pivot is clamped to the pipe's width.

**Hazards.** The pipe walls the whole way, plus metal obstacles placed by
hand — spikes off either wall, curved blades, knobs in the middle.

**Failure.** Touching a wall or an obstacle at any point knocks the hook off
the string with a **loud clang**: it rebounds off what it hit, spins, and
clatters down the pipe off the walls before the panel drops. The task fails;
restart from the top. The clang should be a [[Noise]] event once that system
exists (TODO in `OnHazardHit`). No clang clip is assigned yet.

**The run.**
1. Down — scroll through the course.
2. At the ducky's level, **scrolling stops** until the player steers the hook
   onto the ducky. Touching its collider swaps the hook to a **hook-with-
   ducky** sprite immediately.
3. Up — the scroll reverses through the same course.
4. The **hook** climbing past the finish completes the task — the stage's
   optional `FinishLine`, or the hook's starting height. Judged by the hook,
   not the string's top: the string is longer on the way up.

The skill is moving fast enough to clear obstacles in time, smoothly enough
that the swing does not throw you into a wall.

**The way up is harder without new obstacles:**
- The hook-with-ducky sprite is bigger, and **its collider is too** — the
  duck clipping a spike fails like the hook would.
- It swings longer: **less damping** while carrying the duck.
- **The framing flips.** After the pickup the string slowly pays out to a
  longer length, so the hook sinks toward the bottom of the window and more
  of the pipe *above* — where obstacles now come from — is visible. The
  string's top stays at the frame's top edge; it is the pivot. While paying
  out, the string's top climbs faster by the amount let out, so the hook
  itself rises at full speed from the pickup — only the framing shifts. A
  longer string also swings slower and wider, which adds to the heavier feel.

Decisions:
- It is visually a **hook**, not a magnet. No explanation needed.
- **No double pendulum.** The ducky does not hang on its own string.
- The real drain's U-bend is ignored.
- The hook stays **upright** (rotation frozen). Only the string's angle shows
  the swing — a rotating 8px hook reads as noise, and an upright one keeps its
  hitbox predictable.
- **Less damping** is the only "heavier" change on the way up. Pickup swaps
  both the sprite and the collider (larger, to cover the duck).
- Pipe, each obstacle, and the ducky are **separate sprites** (the combined
  image was a mockup).
- One **hint** text, as typed in the prefab. Shown when the panel is up,
  faded after `hintHoldSeconds`. No per-phase messages.

#### Build notes

- **Same stage setup as the dish stack** — an off-screen physics scene filmed
  into a low-res RenderTexture. The swinging hook rotates; rendering at art
  resolution keeps that pixel-correct.
- The pendulum is real 2D physics: a kinematic **anchor** at the top, the hook
  a dynamic body on a joint below it. The swing falls out of the physics
  rather than being animated.
- **Mass alone does not make a pendulum feel heavier** — period does not
  depend on mass, and a kinematic anchor gives the mass nothing to push
  against. Hence less damping instead.
- **The hook moves down through a still course**; the stage camera follows
  it. On screen this is identical to the pipe scrolling past a fixed hook,
  but static colliders give reliable contacts — moving every obstacle into a
  swinging body is where hits get missed.
- The string is a **white, 1-art-pixel `LineRenderer`** between anchor and
  hook, redrawn each frame (the white line in the 2026-10-13 mockup is the
  target look). On the low-res stage a diagonal comes out as a clean pixel
  staircase.
- A/D also move the player, but `PlayerMovement` already ignores input while
  a minigame is busy.
- Walls and obstacles are colliders; any contact from the hook fails.
- **Obstacles must be separate sprites from the pipe** — their own Aseprite
  layers or files — each with a polygon collider shaped to its pixels. Painted
  into the pipe image, Unity cannot tell them from the background. Separate
  also means the course can be rearranged without redrawing the pipe.
- The pipe is one tall image (or stacked segments).

#### As built

```
SinkStage (500, 0)       SinkDuckyStage + AudioSource (2D)   layer SinkStage
├── StageCamera          z -10, Size 2, target SinkDuckyRT (64x64, Point,
│   │                    SRGB), culling SinkStage, background alpha 0
│   ├── Backing          black-filled panel shape, z +10, order -10
│   └── Frame            panel outline, z +10, order 10, Sprite-Unlit
├── Anchor               kinematic Rigidbody2D — the string's top
├── Hook                 Rigidbody2D, DistanceJoint2D, SinkHook,
│   │                    two BoxCollider2D triggers (bare / with-ducky)
│   ├── RopeAttach            eye of the bare hook sprite
│   ├── RopeAttachWithDucky   eye of the hook-with-ducky sprite
│   └── HookLight        Point Light 2D, copied from the dish stage
├── Rope                 LineRenderer: Sprites-Default, width 0.0625, order 5
├── StartPoint / DuckyLevel / FinishLine / LeftLimit / RightLimit
├── Pipe                 sprite + LeftWall / RightWall (solid BoxCollider2D)
├── Obstacles            sprites + PolygonCollider2D (solid)
└── Ducky                sprite + solid BoxCollider2D
```

Rules the setup depends on — each one cost time:

- **The hook is the only trigger.** Walls, obstacles and the duck are solid.
  Trigger against trigger reports nothing.
- **Add a BoxCollider2D after the sprite is assigned**, or it sizes itself to
  0.0001 and the hook touches nothing.
- **A camera at the same Z as its sprites draws nothing** — they sit inside
  the near clip plane. Stage camera at z -10, camera children at local z +10.
- **The frame lives in the RenderTexture, not the UI.** The dish's "panel"
  was always `dishbackdrop`, a sprite its camera films; both panel prefabs
  have the UI panel Image off. The sink's camera moves, so its frame and
  backing are children of the camera.
- **Background alpha 0 plus a black-filled backing sprite**, not an opaque
  background: an opaque one fills the square texture's corners outside the
  frame's rounded edge.
- **RenderTexture size, camera Size and the frame must agree.** 64x64 texture
  at camera Size 2 is exactly the 4x4-unit frame. A mismatched aspect
  squashes every pixel.
- **The camera's pixel snap must match texels per unit** — 16 for a 64px
  texture over 4 units. A finer snap than the texture shimmers.
- **The camera-to-start offset is measured once, at load.** Measured at the
  start of a retry, it captured where the last run left the camera.
- The two hook sprites draw the eye in different places, hence two attach
  points; the pickup shifts the hook so the new eye lands under the string.
- At 64px, motion steps a whole art pixel at a time. That is the strict pixel
  look; a 256 texture with a 64 snap is the smooth alternative.

Tuning that worked: string top acceleration and braking set the swing (it
is the change in pivot speed, against gravity, that tilts the hook — not the
speed); the hook's **Gravity Scale** is the knob for snappier steering
without more swing. `ascentRopeLength` is bounded by the duck: ~2.3 in a
4-unit window before its feet go behind the frame.

### The colouring page (designed and built 2026-12-10, not yet confirmed in play)

**Built:** `Minigames/ColouringMinigame.cs`, first drawing a dog
(`Assets/Art/minigames/colouring/dog_*.png`, 96x80). Everything below is
as built; the Inspector fields are named after the knobs. Mouse minigames
override `Minigame.UsesPointer`: `CursorControl` unlocks the cursor while
one is up (and ignores its clicks as re-lock requests), `SoftwareCursor`
hides so the page's own **crayon cursor** shows, and `FlashlightAim`
ignores the mouse while any minigame is up. Quit key X, like the ducky.
**Lit in code** (2D lights do not reach UI): every page pixel × (dim blue
ambient + the dish stage's spot colour × falloff from a spotlight point),
recomputed only when the page or the light changes. Inspector **Lighting**:
ambient, colour, intensity, centre, radius, falloff, bands, follow-crayon.
The rip shakes the page then the panel slides away (fail, as the ducky);
the next attempt is a fresh page.

A child's colouring page: colour the
drawing **inside the lines**. Colour enough of it and the task is done; spill
too much outside and you **rip the page up and start over** (the ducky's
wall touch, in crayon). Room: the **nursery** (top-left TBD) is the natural
home.

**Why it works:** nobody needs the rules explained. It is a precision task
like the ducky, with a choice the player makes every second:

- **Left click: small crayon. Right click: big crayon.** Big is fast and
  sloppy near the lines; small is safe and slow. Rushing with the big one
  near a narrow part is how pages get ripped.
- **Narrow parts of the outline** are where the difficulty lives.
- **Starts blank or half coloured** (a kid got partway).
- **One drawing for v1**, more added later — like the ducky's obstacle
  patterns. A new drawing is only new art.

#### How it works: a pixel mask, not colliders

Colliders can say "the cursor is outside" but cannot measure how much is
coloured or spilled. A pixel mask gives both exactly, and is also what puts
colour on the page.

Each drawing is **one Aseprite canvas, four layers**, exported as separate
full-canvas PNGs (Read/Write on, Point, no compression):

| Layer | What it is | Used for |
|---|---|---|
| **Paper** | the blank page colour, whole canvas | drawn underneath; what uncoloured pixels show |
| **Lines** | the outline, eye and nose details | drawn on top, always crisp over the colour. **Any pixel with a Lines pixel on it is neutral** — neither inside nor spill — so Fill may run under the lines, and enclosed specks (an eye's highlight) go on Lines |
| **Fill** | every colourable area, painted in its final colour | painted pixel = inside, and the colour the crayon reveals there; transparent = outside |
| **Pre-coloured** (optional) | what the kid already did | the starting state |

- Holding a button stamps a circle (small or big radius) into a **paint
  texture** the size of the page. Per pixel: **inside** takes the Fill
  colour and counts toward coverage once; **outside** takes the crayon
  colour (the scribble over the lines shows) and counts as **spill**.
- **Multiple colours are free:** the crayon reveals whatever the Fill layer
  has there. Choosing crayons yourself could come later.
- **Done:** coloured inside ÷ total inside ≥ **~92%** (Inspector). Pixels
  under the outline do not count, so the edges stay doable.
- **Ripped:** spill ≥ a **percentage of the drawing's inside area**
  (Inspector), so it scales per drawing. Shake, rip, reset to the starting
  state.
- **Stamp along the line from last frame's position**, not just at the
  cursor — a fast drag otherwise leaves gaps, and a fast big-crayon swipe
  would escape its spill.
- **Crayon look:** a slightly ragged, dithered stamp so it reads as wax, not
  a paint bucket. Coverage counts the whole stamp, so the dither is not a
  penalty.
- **Spill warning:** the paper crumples more as spill rises, so a greedy
  player sees the rip coming.
- **No physics, so no off-screen stage.** Plain UI: a RawImage showing the
  paint texture (Point filter) under the line art, in the usual slide-up
  panel with `IntegerScaleRawImage`. Simpler than the dish or ducky.
  `Texture2D.SetPixels32` + `Apply` only on frames that painted; the
  texture is tiny.

#### Page size

**96x72** (4:3, landscape) planned; the dog came out **96x80**, which is ×10 at 1080p — any size works, the code reads it from the images. The other panels are 64px tall at
`maxScreenHeight` 0.75, which is ×12 at 1080p; 72 tall at the same setting
is **×11** (1056x792 on screen), so its pixels look nearly the same size as
the other minigames. 64px would be too coarse for narrow parts plus two
crayon sizes. Starting brushes: small radius 1 (3 px across), big radius 4
(9 px). The narrowest gaps ~3–4 px: the small crayon only.

#### Spooky touches (later)

- The pre-coloured half is in the **wrong colours** (red sun, black family).
- When you finish, the drawing has **one more figure** than when you started.
- A **nightlight flicker** dims the page while you colour.
- Other pages for an activity-book version: connect-the-dots (the picture is
  the monster), spot the difference, a crayon maze.

### Reference minigame: the typewriter

See [[Typewriter]] for the full spec. It sets the tone for what a "task"
means here: slow, silly, and punishing enough that the monster arriving
matters.

## Settled

- **How minigame state is networked.** Decided as planned: the minigame is
  local, and only **start / fail / complete** cross the wire. Implemented in
  `TaskObject` + `MinigameRunner`.
- **Can two players work the same task at once?** No. `occupantClientId`
  locks the task while it is being worked.
- **Being caught cancels the task.** `PlayerState.SetCaught` RPCs the caught
  player's own client, which calls `MinigameRunner.ForceExit()` — the panel
  drops and the task frees up. No new code was needed in the minigame.

## Open questions

- Does failing a minigame make extra noise?
- A player who **disconnects** mid-task leaves it occupied forever.
  `TaskObject.ServerReleaseIfOccupiedBy` exists for this but nothing calls it
  on disconnect — hook it to `NetworkManager.OnClientDisconnectCallback`.
- `TaskTracker.TotalCount` is counted locally per client via
  `FindObjectsByType`, not replicated. Fine while every task is placed in the
  scene; it will drift the moment tasks spawn dynamically (v3).

## Why server authority matters here

A client that can self-report "task complete" can trivially cheat. Same
reasoning as movement in [[Player]] — validate on the host.
