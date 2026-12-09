# Progress Log

Oldest first — the newest entries are at the bottom, just above `## 2026-11-17 → 2026-11-24 — A\* pathfinding, the backyard, visibility polish

**Confirmed in play:** A\* (the monster walks the house and around the
tree), the monster's collider fix, moonlight in the backyard, room hide
zones, props as NavGrid obstacles, the hotspot connection.

### Monster

- **A\* pathfinding** — `NavGrid` (one cell per floor tile; blocked by the
  **Blockers** layers, now Walls + **Obstacles**) and `AStarPathfinder`
  (8-way, no corner cutting, re-plans on target move, straight-line
  shortcuts by box cast). Planned for the **feet**, not the pivot. See
  [[Monster AI]].
- **Doorway points** — fixed points either side of each doorway, on the
  door's **Markers tile** line, so it walks through square instead of
  clipping the frame. `Door.Marker` now replicates (set after Spawn).
- **Doors, like players** — patrol opens and pauses 0.5 s; chase bursts.
  Never closes doors. A door shut on it pushes it clear.
- **Props** (dog, tree, doghouse) on an **Obstacles** layer the NavGrid
  blocks on; the monster paths around them.
- **Overhead fade around the monster** too (OverheadFader, Reveal Monster),
  so it does not vanish under a doorway's wall top.
- **Doorway masking** (`MonsterRoomMask`, on RoomTracker) — a SpriteMask of
  your room with the far side of each doorway cut away; the monster is
  drawn only inside it, so it walks out of view at the doorway line
  instead of popping. A whole-body fade was built and dropped as unfair (a
  sudden meeting with an invisible monster). *Not yet confirmed.*

### House and visuals

- **Moonlight** — a Freeform Light2D matching the backyard polygon, its
  intensity drifting with Perlin noise on the server clock (`SharedClock`)
  so every client sees the same clouds. Then darkened, with **lamps**
  (`LampFlicker`). See [[Shaders]].
- **`YSort`** — one component for Y-sorted props (dog, tree): sort point
  Pivot, or a SortingGroup for multi-sprite objects. Needs the Renderer2D's
  Transparency Sort Mode on Custom Axis (0, 1, 0).
- **UpDown door leaves fade** with the overhead tiles — only for someone
  behind the door (feet above the doorway line), like the wall tops.
- **Room hide zones** (`RoomHideZone`) — hide chosen tile layers inside a
  polygon while you are in one room. Fixes the library's wall top showing
  in middle_room's corner, where the floor really does continue under it.
- **Sticky rooms** — the current room stays until you are out of its
  polygon, not just into another's.

### Problems hit, and fixes

- **Disconnects** — Run In Background was off; after that, **UCF campus
  Wi-Fi** still dropped Relay sessions (a hotspot is fine). Added a
  WebSocket (wss, TCP 443) toggle and better transport logging.
  Backburnered. See [[Networking]].
- **PSD importer "Unable to resolve reference 'x'"** — a corrupt cached
  DLL; close Unity and delete `Library/ScriptAssemblies/Unity.2D.Psdimporter.Editor.*`.
- **"Cannot save to invalid folder"** for a tile palette — the target
  folder did not exist under Assets.
- **Moonlight invisible** — the Light2D was a Spot of radius 1. Freeform,
  then Match Room Shape.
- **Y-sort did nothing** — the renderer's sort mode was still Default.
- **The monster stuck on door corners** — the path shortcut left ~5 cm of
  clearance. Then it pinned against the wall *above* a side door: the
  doorway line came from the door collider, which runs 3 tiles up the wall.
  Fixed by centering on the Markers tile (Nick's idea). Two side doors had a
  stray wall tile in the doorway's top cell, at (24, −3) and (44, 2).
- **The monster's collider looked too low in game** — the prefab's default
  sprite (`monsterv1`) has a center pivot, the animation frames
  (`monsterv1 1`) a bottom one. Put an animation frame on the prefab and
  re-fit the colliders.
- **A neighbour's wall in a room's corner** — not a room-priority problem
  (the current room already wins); the wall art overhangs this room's
  floor. Hide zones, not a smaller polygon.

## Next`.

## 2026-09-11 — v1 networking foundation working

Two local instances, host-authoritative movement, verified end to end.

- Unity 6000.3.7f1, URP 2D template
- NGO 2.13.2 + Transport 2.6.0 installed
- NetworkManager + UnityTransport wired (127.0.0.1:7777)
- Player prefab with NetworkObject + NetworkTransform + PlayerMovement
- Server-authoritative movement: client input -> RPC -> host physics ->
  replicated position
- `NetworkHUD` for Host/Client/Server buttons
- Git repo initialized, first commit `646c210`

Detail in [[Networking]] and [[Player]].

### Problems hit, and fixes

- **Project created with the plain 2D template**, not URP. Deleted and
  recreated with `Universal 2D`.
- **`NetworkTransport` field silently null** — it does not auto-populate.
  Assign it manually or `StartHost()` fails at runtime.
- **Scripts written outside the Editor aren't noticed** until Unity regains
  focus (or Assets -> Refresh).
- **`Input.GetAxisRaw` throws** — project is new Input System only. See
  [[Tech Stack]].
- **Stale build holding UDP 7777** caused `transport start failure` on the
  next host. Always fully quit the build first. See [[Networking]].

## 2026-09-11 (later) — spawn points + first room

- `SpawnManager` assigns positions round-robin; server-only, set in
  `OnNetworkSpawn` before `NetworkTransform`'s first update so clients never
  see a snap from origin. Four points at (+/-2, +/-2).
- First tilemap room painted, 16 PPU. Wall collision verified on **both**
  host and client.

Gotcha: Unity 6 replaced `Used By Composite` with a **Composite Operation**
dropdown — see [[House Layout]].

## 2026-09-11 (later still) — monster AI

Host-authoritative patrol -> chase, verified in sync across both instances.

- `MonsterAI` state machine, server-only `FixedUpdate`, state in a
  `NetworkVariable`
- Line-of-sight detection against the `Walls` layer
- `MonsterSpawner` spawns it on `OnServerStarted` (host only)
- `IPathfinder` seam so A\* drops in later — see [[Monster AI]]

Gotchas hit:

- Prefab conversion nulled the scene waypoint references. Fixed with a
  `PatrolRoute` scene singleton.
- Monster spawning at origin sat on top of the players and instantly chased,
  so patrol was never visible. Moved its spawn to a corner.
- Code-spawned prefabs must be registered in `DefaultNetworkPrefabs.asset`.
  The Player prefab is exempt — `NetworkConfig.PlayerPrefab` covers it.

## 2026-09-12 — caught state

Monster contact now marks players caught and immobilizes them. See
[[Player]].

Deliberately **not** deciding the real penalty yet — respawn, spectator, and
revive all build on this same replicated flag, so it is foundation, not a
placeholder.

Gotcha: the Monster prefab was missing `NetworkTransform`. It replicated its
*existence* (collider worked, catches fired) but never its *position* — so on
clients it sat at origin while the host's patrolled. `NetworkObject`'s
`SynchronizeTransform` permits transform sync; `NetworkTransform` is what
actually sends it. **Any networked object that moves needs both.**

## 2026-09-12 (later) — player animation

Four-directional idle/walk, replicated. See [[Player]].

Gotchas: Aseprite needed Animated Sprite import mode; blend tree Y parameter
silently defaults to the X parameter; Animator params must be driven from
NetworkVariables or only your own character animates.

## 2026-09-12 (evening) — tasks + camera

**v1 scope is functionally complete.**

- Task interaction system: proximity highlight, E to interact, replicated
  completion. See [[Tasks]].
- `Spooky/SpriteFlash` shader — first real shader in the project. See
  [[Shaders]].
- Per-client Cinemachine camera. See [[Player]].

Gotchas:

- NGO refuses NetworkBehaviours on the NetworkManager GameObject — the
  TaskTracker needed its own object with a NetworkObject.
- Components were accidentally added to the `Floor` tilemap instead of the
  typewriter; worth verifying the Inspector header before adding.
- `SpriteRenderer.color` multiplies, so white tint is a no-op.

## 2026-09-12 (late) — Relay working

**v2 milestone.** Host creates a join code, client connects through Unity
Relay. Verified: allocation created, code issued, zero exceptions, nothing
bound to local 7777 — traffic really is going through Relay.

Built WebSocket-ready so the v4 browser target needs no rework. See
[[Networking]] for the package gotchas, which were the hard part.

## 2026-09-13 — Relay verified across machines

Sent a zipped Mac build to a second machine on a different network. Host
created a code, client joined, **worked first try.**

v2's core claim is now real: *playable over the internet with a join code.*

Distribution notes: zip with `ditto -c -k --sequesterRsrc --keepParent` (the
Finder's Compress can break the .app bundle). The build is unsigned, so the
recipient must **right-click -> Open**, not double-click.

## 2026-09-14 — lighting, prompts, items

- **Player lighting.** Global Light 2D down to ~0.08, Point Light 2D on the
  player. The darkness mechanic that defines the look. See [[Shaders]].
- **Interact prompt** above the player's head, fading in and out, unlit so it
  stays readable in the dark.
- **Full item system** with the flashlight as the first item. See [[Items]].

Gotchas:

- Unity's `Light` and `Light 2D` are different components; a 3D Point Light
  does nothing to 2D sprites.
- A light's `Target Sorting Layers` is per-light, not per-object — excluding
  characters to stop the beam backlighting the holder would also stop it
  lighting *other* players and the monster. Wrong trade.
- Anything meant to be read rather than seen in the world (prompts, future
  HUD) should use an **unlit** material so lighting cannot dim it.

## 2026-09-17 — the task panel

**Verified working.** Interacting with a task slides a panel up over the
world; the placeholder completes after 5 uninterrupted seconds, X backs out,
and the monster catching you drops the panel and frees the task.

The panel is the FNAF camera-flip: it covers the screen, you are committed
while it is up, and every task will share that framing. See [[Tasks]].

- `PanelMinigame` — shared overlay fade + slide, `InputReady` gate, and an
  `EndSequence(bool)` hook for per-minigame flourishes
- `PanelTaskMinigame` — the placeholder: visible countdown, X to leave
- `MinigameRunner` — scene singleton holding the one active minigame

Notes:

- The caught-player interrupt needed **no new code**. `PlayerState.SetCaught`
  already RPC'd the caught client to call `MinigameRunner.ForceExit()`;
  `OnEnd()` just has to stop the timer.
- `PanelMinigame` hides the panel at `shown + (0, -Screen.height)` — pixels,
  while `anchoredPosition` is in Canvas Scaler reference units. Correct at
  1080p, off elsewhere. **Fixed 2026-10-08.**
- TextMeshPro ships inside `com.unity.ugui` in Unity 6; no separate package.

## 2026-09-19 — VHS effect, doors, overhead fade

Three visual systems, all verified working.

**VHS / cassette-tape distortion.** A fullscreen pass whose strength is driven
by gameplay — baseline, plus monster proximity, plus caught, plus in-task.
Distortion becomes a tell, not just a look. Local per client. See [[Shaders]].

**Doors.** Painted into the tilemap rather than placed: frame tiles in Walls,
a marker tile on a Markers layer, and a networked leaf the host spawns at each
marker. Server-authoritative open state with a replicated swing direction, so
a door shuts the way it opened. See [[House Layout]].

**Overhead fade.** Wall tops on their own tilemap fade tile-by-tile around the
local player, so walking behind something never hides you from yourself. The
monster deliberately does **not** trigger it — hiding places have to keep
working. Takes a list of layers. See [[House Layout]].

### Problems hit, and fixes

- **Tiles ship with `TileFlags.LockColor`.** `SetColor` does nothing, with no
  error, and `GetColor` reads back the value you wrote because the tilemap
  caches it. Cost most of a session. Full writeup in [[House Layout]] —
  worth reading before any future tint work.
- Unity **rewrites asset files from memory** while the project is open, so an
  external `sed` silently vanished. Quit Unity before editing assets on disk.
- `Blit.hlsl` is in **core**, not universal.
- A component that overwrites an Inspector value at runtime fights the
  Inspector. `Door` originally hardcoded sorting order, so setting it in the
  Inspector appeared to do nothing; it now offsets from the authored value.
- Aseprite frames of differing size each center on their own pivot, so a door
  appears to slide as it opens. Pivot every frame on the hinge instead.
- `AnimatedTile` cannot do triggered animation — it loops on the tilemap's own
  clock with no per-tile state. Animated tilemap objects need to be real
  GameObjects.
- **`Mesh Type: Tight` crops each animation frame to its used pixels**, so
  frames differ in size and the sprite drifts as it plays. Full Rect fixes it.
  Changing the pivot afterward invalidates both the tile's `leafOffset` and
  the prefab's collider offset.
- **Interaction range was measured from `transform.position`**, which for a
  bottom-hinged door sits below the doorway. The prompt appeared and the
  server silently rejected the RPC — no error, no log. Now measured to
  collider bounds in both places. See [[House Layout]].

## 2026-09-20 — vertical doors

Doors now work in both orientations. `Door.orientation` switches which axis
decides the swing, so one script covers both; each orientation brings its own
art, animator controller and prefab. `SwingUp` became `SwingPositive` — up for
UpDown doors, right for LeftRight ones.

Each `DoorTile` now names its own prefab, so one spawner on one Markers
tilemap handles every door type.

Also added: closing a door pushes anyone standing in it clear, along the axis
they walk through the door on. Physics depenetration was exiting by shortest
overlap, which wedged players into the wall beside a vertical door. See
[[House Layout]].

### Problems hit, and fixes

- **A sprite dragged into a Tile Palette becomes a plain `Tile`**, not the
  custom tile type — identical to look at, silently skipped by the spawner.
  Second time this has cost a session. `DoorSpawner.logScan` now prints each
  painted cell's real type.
- Renaming the animator parameter broke the existing horizontal controller
  until it was renamed to match. Animator parameters are matched by string.

## 2026-09-25 — room occlusion

**The room you are in is all you can see.** Everything outside its polygon is
black — other players, the monster, and the flashlight beam, which now stops
at the boundary for free because the mask draws over it.

Rooms are hand-drawn `PolygonCollider2D` regions; a stencil pass fills
everywhere outside the current one. Crossing a threshold cross-fades so the
screen never blinks. See [[House Layout]].

Built in two phases deliberately — tracking and stickiness first with a crude
mask, then the render feature once the behavior was proven. Worth repeating:
the logic was right on the first try and all the trouble would have been in
the rendering.

Notes:

- The material's shader has to be set by hand. Create → Material gives the
  default sprite shader whatever you right-clicked.
- Debug the mask in **red**. At 0.08 global light, a black mask that works and
  one that never renders look identical.
- The room polygon is the **visible** extent, not the walkable one. A hallway
  meant to be seen end to end is one Room however many doorways it has.

## 2026-09-25 (later) — the dish stack minigame

**The first real minigame.** Stack plates without dropping one on the table;
space drops the sliding plate, X leaves. Real 2D physics on an off-screen
stage, filmed into a RenderTexture the panel displays.

The design shape the typewriter was after, without the typing: long enough to
be a commitment, failure unambiguously your own fault, and the cost is time
rather than the run. See [[Tasks]].

### Problems hit, and fixes

- **Render features ran on the off-screen stage camera**, blacking out the
  RenderTexture — the stage sits outside every room, so room occlusion painted
  over all of it. Checking `cameraType == Game` was not enough; an off-screen
  camera is still a Game camera. Both features now skip cameras with a
  `targetTexture`. This one took a long detour through camera settings and
  color formats before I looked at my own render features.
- A trigger collider does not block, and `OnTriggerEnter2D` never fires on a
  non-trigger. The table needs both, on separate objects.
- `Light` vs `Light 2D` again — already in this log from 2026-09-14.

## 2026-09-26 — sprint and stamina

Shift sprints: faster forward, but committed to a heading. Turning at speed is
deliberately slower than accelerating, so sprinting is a trade rather than a
straight upgrade. Stamina is server-authoritative and replicates to the owner
only — nobody else sees you winded. Bottoming out locks sprinting until the
bar refills, after a longer pause. See [[Player]].

The bar sits above the player's head like the interact prompt, owner-only.

Also: a player at full sprint now **bursts closed doors open** by running at
them, so fleeing is not interrupted by doorways. See [[House Layout]].

Wrote [[Noise]] — the monster only sees, and hearing is the missing half that
several systems already assume. Nothing built yet; the doc lays out what
should make noise and why it is what makes the monster foolable.

### Problems hit, and fixes

- **Has Exit Time** on the walk/sprint transition again. Third animator
  transition delay in this project — always check it first.
- A remote client's rigidbody is Kinematic and reports **zero velocity**, so
  the owner could not tell whether it was sprinting. Speed is now measured
  from actual transform movement on non-server copies.
- The sprint animation lagged the keypress by a network round trip. The owner
  now drives its own `IsSprinting`, gated on its own stamina so it never shows
  a sprint the server is refusing.

## 2026-09-26 (evening) — menu, character select, van (flow)

**Verified across two instances:** host and client both go MainMenu ->
Character -> Van -> House and spawn in the house together. Step 1 of the van
lobby; seats are next. See [[Session Flow]].

- MainMenu has Host and Join. Join checks its code with Relay before
  moving on, without connecting
- Character: name + skin, arrows or A/D, working with one skin via
  `SkinCatalog`. Name and skin remembered between launches
- **Nothing connects until the character screen's Continue** — NGO's scene
  sync would otherwise drag a joining client straight into the van
- `SessionManager` owns approval (no auto-spawned players, refuses late and
  full joins), scene flow, and spawning players once the house has loaded
  on every client
- Monster and door spawners wait for `HouseReady` instead of
  `OnServerStarted`, which now fires back in the menu
- Play always starts from MainMenu (Tools > Spooky toggle)

### Problems hit, and fixes

- **Two RelayConnectionManagers on the NetworkManager object.** The second
  one's duplicate check destroyed its own GameObject — taking the
  NetworkManager with it — so every screen reported no Relay manager. The
  check now removes only the extra component when both share an object.
- **No cursor in the van.** `CursorControl` was on the NetworkManager
  object, so it moved to MainMenu, persisted, and locked the cursor on
  session start — which now happens before the van. It locks only in the
  house now.
- Join panel children all sat at (0, 0), so BACK covered the code box and
  Join button. Last sibling draws on top.

## 2026-09-26 (night) — van seats

**Step 2 of [[Session Flow]].** Everyone in the van sees the same four seats
with names, and their own marked. Count reads the same on every screen.

- Name and skin ride in `ConnectionData`; the server re-sanitizes them in
  the approval callback and never trusts the client's copy
- `SessionRoster` — a replicated `NetworkList<SeatEntry>`, lowest free seat
  first, so a leaver's seat goes to the next joiner. Spawned when the van
  loads with `DestroyWithScene` off, so it carries into the house for skins
- `VanSeatsView` only reads the roster; seats pop in on arrival
- `VanUI` replaced the placeholder (same meta file, so the scene reference
  survived the rename)

### Problems hit, and fixes

- **Roster prefab never assigned**, so the count read 0/4 and every seat
  hid. `SessionManager` logs this — check the Console before the scene.
- **Seats built against the Canvas.** A Screen Space Overlay canvas draws
  huge in the Scene view (~1 unit per pixel), so world sprites laid out
  against it land hundreds of units from the camera. Layer "UI" does not
  make something UI; a Transform + SpriteRenderer is world, whatever its
  layer. Double-click the camera to see what it sees.
- Van seats are **world objects on purpose**, not UI: Aseprite clips animate
  SpriteRenderers, and the scroll, Mr. Magee and the arrival scene are all
  world-space. The Canvas holds only screen furniture.

## 2026-10-08 — minigame panel smaller in builds

The dish stack panel looked right in the Editor and shrank in the build.
**Verified fixed** — same size in both now.

- The panel's Canvas Scaler was **Constant Pixel Size**: a fixed pixel
  count, which is a big share of the small, zoomed Game view and a small
  share of a fullscreen Retina display. The world never shrinks because the
  camera's 20 units are resolution-independent; only the UI did.
- All panels now use **Scale With Screen Size, 1920x1080, Match 1
  (height)** — the same reference as the menu scenes. Any new minigame panel
  or canvas prefab must too.
- That exposed the slide-offset bug noted on 2026-09-17: `PanelMinigame` hid
  the panel at `-Screen.height` (pixels) on an `anchoredPosition` (canvas
  units). It now divides by the canvas scale factor and adds the panel's own
  height, so it clears the screen at any resolution.

Rule of thumb: **check UI in a build, not the Game view.** The Game view's
Scale slider zooms, which hides exactly this kind of problem.

## 2026-10-08 — camera pans between scenes, VHS everywhere

**Verified working.** Menu, character screen and van now read as one
continuous shot, and the VHS look runs in every scene. See [[Session Flow]].

- `CameraPan` on each scene's camera pans into and out of darkness. The cut
  between scenes happens while the screen is fully black, so it is
  invisible. `ScreenTransition.Next` is the note the leaving scene passes to
  the next one about which way to enter.
- The shot: the menu sinks below the forest, the character screen descends
  into its spotlight, Continue rises into the dark and up into the van. Esc
  on the character screen rises back into the menu's sky.
- **Relay connects during the pan up.** The van loads only once both the
  pan and the connection finish, so network latency happens off-screen. A
  failed connection pans back down to the character with the error.
- Overlay UI does not travel with the camera, so each screen's CanvasGroup
  fades out as a pan starts and in once it settles. The character preview
  moved to a world sprite so it scrolls into view with the spotlight.
- The camera snaps to whole art pixels while moving, so pixel art steps
  instead of shimmering.
- `VhsController` moved onto the persistent NetworkManager object. The
  render feature already ran on every camera; only the strength was
  missing outside the house. One controller only: two would fight over the
  same material.

Rules for this to hold:

- Every camera's Background and the art's darkest areas must be the same
  pure `#000000`, or a seam shows as the camera passes the art's edge.
- Menu art must cover the full 512x320 screen at camera Size 10, 16 PPU.
- Backgrounds use Sprite-Unlit-Default so 2D lighting cannot dim them.

## 2026-10-15 — the sink ducky minigame, and pixel-true panels

**Verified working.** The second real minigame. Fish a rubber ducky out of
the sink drain on a hook and string without touching the pipe. Full design
and as-built setup in [[Tasks]].

- A/D move the string's top with its own speed: holding accelerates,
  releasing brakes. The hook hangs on a `DistanceJoint2D` and swings as a
  real pendulum, so a tap barely sways it and stopping from a long hold
  throws it wide. Nothing about the swing is animated.
- The hook really descends through a still course with the stage camera
  following — identical on screen to the pipe scrolling, but static
  colliders give reliable contacts.
- Descent stops at the duck until the hook touches it; the hook swaps to a
  hook-with-ducky sprite and larger collider, damping drops, and it climbs
  back up the same course. On the way up the string pays out longer, so the
  hook sits low in the window and more of the pipe above is in view.
- Any wall or obstacle contact knocks the hook off: it turns solid, rebounds,
  spins and clatters down the pipe. The clang will be a [[Noise]] event.
- One hint, faded after a configurable hold.

Also: **`IntegerScaleRawImage`** — sizes a minigame's RawImage so every art
pixel is a whole number of screen pixels. Applied to the dish stack too,
whose RenderTexture went from 256 Bilinear to 64 Point. Both panels now
scale up together and render exactly as drawn.

### Problems hit, and fixes

A long list, nearly all setup rather than code. The rules they produced are
in [[Tasks]] under the sink ducky's "As built".

- **The task completed instantly** — its Minigame Prefab slot was empty.
  `TaskObject` logs this; check the Console first.
- **The RenderTexture was black.** The stage camera sat at z 0, the same
  depth as its sprites, inside the near clip plane. Not the render-feature
  problem from the dish stack, which was already fixed for every camera with
  a target texture.
- **Squashed pixels**, three times over. The texture, camera Size and
  RawImage disagreed on aspect (256x96, 256x256, then a 384x576 RawImage on a
  square texture). All three must describe the same rectangle.
- **"No panel frame."** The dish's frame was never UI — it is
  `dishbackdrop`, a sprite its camera films. The sink's camera moves, so its
  frame went on the camera as a child. Then the black area poked past the
  frame's rounded corners from an opaque camera background; fixed with a
  transparent background and a black-filled backing sprite behind the pipe.
- **Uneven pixel sizes** — a Scale With Screen Size canvas gave ~8.5 screen
  pixels per art pixel. Hence `IntegerScaleRawImage` plus Pixel Perfect.
- **The hook touched nothing.** Its BoxCollider2Ds were 0.0001 across (added
  before the sprite) and the duck's collider was a trigger — trigger against
  trigger reports nothing.
- **Retries started at the bottom of the pipe.** The camera-to-start offset
  was measured from wherever the last run left the camera. Now measured once
  on load.
- **The hook fell straight through the walls** on failure — triggers do not
  push. Knock-off turns its collider solid.
- **No rope**: the LineRenderer had no material, was 16px wide, and shared
  the pipe's sorting order.
- **The rope missed the eye after pickup** — the two hook sprites draw it in
  different places. Second attach point; the pickup shifts the hook to meet
  the string. Fixing it exposed a reset reading the attach point before the
  hook went back to bare.
- **The climb seemed to stall** after pickup: paying out the string
  subtracted from the hook's climb. The string's top now climbs the extra.
- **The run ended one obstacle early** — finish was judged by the string's
  top, which the longer string leaves above the hook. Judged by the hook now.
- **The duck hung out of frame** — ascent rope length is bounded by the duck,
  not the hook.
- The camera's pixel snap was left at 64 after trying a 256 texture; it must
  match the texture's texels per unit (16).

## 2026-10-16 — audio: mixer and door sounds

**Verified working.** The first sounds in the game. See [[Audio]].

- `SpookyMixer` with Master → SFX / UI / Music. SFX carries the shared retro
  treatment (Lowpass ~6 kHz, gentle SFX Reverb); UI stays dry. All four
  volumes exposed.
- `AudioVolume` on the persistent NetworkManager object: 0–1 volumes saved in
  PlayerPrefs, converted to decibels, applied at launch — ready for a
  settings menu.
- Doors open and close with sound, heard by every client near them. The
  sound is never networked: `Door.OnOpenChanged` runs on every client when
  the replicated `isOpen` flips, and plays locally. Random clip from a list,
  ±8% pitch, positional through the SFX group.
- Wrote [[Audio]]: recording on iPhone, Audacity cleanup, the PS1 look,
  licensing, and the rules below.

### Problems hit, and fixes

- **Silent doors with no error.** Two AudioListeners: the sink stage's camera
  kept the one every new camera gets, and Unity heard through it — 500 units
  from the house, beyond every door's range. One listener, on Main Camera.
- **A 2D camera is 10 units from everything.** Default 3D rolloff made even
  an adjacent door near-silent; Linear, Min Distance 10.
- `AudioMixer.SetFloat` in Awake is ignored — volumes are applied in Start.
- Voice Memos `.m4a` will not open in Audacity without FFmpeg; `afconvert`
  converts to WAV with nothing installed. The file being AAC, not ALAC, also
  showed the Lossless setting had not been on.

## 2026-10-16 (later) — door bursts, footsteps, flashlight click

**Burst and footsteps verified working.** See [[Audio]].

- **Door burst.** Sprinting through a door now plays its own sound. A burst
  and an ordinary open used to replicate identically, so `openedByBurst`
  replicates beside `isOpen`; clients wait a frame after the open, then pick
  `burstClips` (falling back to the open clips).
- **Footsteps.** `PlayerFootsteps` plays a step every stride covered, on
  every client for every visible player — no networking, since movement is
  already replicated. Separate walk and sprint sets, read from the animation
  state so the sound always matches what is on screen. Your own steps play
  quieter (`ownVolume`).
- **Flashlight click** on pickup and on every toggle, from the replicated
  `isOn`. Dropping is silent. *Built, not yet verified.*

### Problems hit, and fixes

- `return` inside an iterator does not compile — `yield break`. Caught
  before Unity did.
- Per-frame distance cannot decide "stopped": a host's copy of a player
  moves only on physics frames, and the frames between read as zero. The
  footsteps use the replicated moving flag instead.
- Default stride from the movement speeds was too quick for the walk cycle;
  the rule is speed ÷ footfalls per second of the animation.

## 2026-10-16 (evening) — panting, menu clicks, ambience, the van's engine

Sounds for the menus and the van, and the panting. See [[Audio]].

**Verified working:** panting, menu ambience, engine start, driving loop,
the synchronized van exit. **Built, not explicitly confirmed:** UI clicks,
flashlight click.

- **Panting.** Running stamina dry pants once, heard by everyone nearby.
  Decided 2026-10-16: how much stamina you have stays private, but being
  spent is audible — `exhausted` now replicates to everyone (the amount stays
  owner-only). The pant plays from its own **Voice** AudioSource, because a
  source's pitch applies to everything it is playing and every footstep
  would warp the breath. Recorded in [[Player]].
- **UI clicks.** `UISounds` on the persistent object hooks every Button in
  each scene as it loads, inactive ones included; keys that do a button's
  job click too. Made in jsfxr.
- **Menu ambience.** Wind and a creepy owl bed, kept as **two separate
  loops** rather than one mixed file — different lengths repeat together far
  less often, and they balance independently. `AmbienceLoop` follows
  `CameraPan.Darkness`, so the sound fades with the shot and is already
  silent when the scene changes on black. New **Ambience** mixer group and
  volume channel.
- **The van's engine and drive.** The engine turns over on the character
  screen's Continue, through `PersistentSfx` so the scene change cannot cut
  it. The driving loop rises in with the van.
- **Leaving the van is now a pan on every screen.** The host's Continue
  closes joins and RPCs every client to pan into the dark; the host loads the
  house once its own pan finishes. Previously the house cut in instantly,
  which would have chopped the driving loop mid-sound. See [[Session Flow]].

### Problems hit, and fixes

- **Hiss between breaths** — the pant was exported **8-bit**, which turns
  everything below ~−46 dBFS into quantization noise; measured against the
  16-bit original's −63. My own earlier advice. 16-bit always; retro comes
  from the Unity side.
- The 16-bit pant was un-normalized (peak −24 dBFS). Order: Noise Reduction,
  then Normalize, then a Noise Gate for the gaps.
- **Wind dipped at the loop point.** Crossfade Tracks' *Automatic* direction
  guessed wrong on a very quiet recording; set Alternating Out / In
  explicitly, with Constant Power, then normalize.
- The engine start ended abruptly — a Studio Fade Out on the file.
- `UISounds` and `PersistentSfx` cannot share one AudioSource: the click
  belongs to the UI group, the engine to SFX. `PersistentSfx` sits on its own
  child object.

## 2026-10-16 (night) — dark vision, and stacked plates

**Verified working.**

- **Darkness by distance.** Flat 2D darkness was either pitch black or
  showed everything. Now three layers: the Global Light near 0 (far away is
  black), a large, very dim, cold-blue **`DarkVision`** light around the
  player (eyes adjusted to the dark), and the existing warm bubble (real
  light). Details and the reasoning in [[Shaders]].
  - `DarkVision` is **owner only** — it is how well you see, not light, so
    a teammate's copy has it off; otherwise their eyesight would light the
    room on your screen. Switched on in `OnNetworkSpawn` from `IsOwner`,
    and off in Awake so a remote copy never flashes it at spawn.
  - **A separate light from the bubble**, not a tweak of it: different
    audience, different flashlight rule (the flashlight suppresses the bubble
    and **keeps** the dim zone, decided 2026-10-16), and a bright core plus a
    long faint tail needs two stacked lights.
  - Room occlusion stops its large radius leaking through walls. Its outer
    radius is effectively how much warning the monster gives.
- **Dish stack plates sort by stack order.** Plates sharing one sorting
  order drew in whatever order Unity picked, so a landing plate could appear
  behind the one beneath it. Each spawned plate now takes one order above
  the last, counted fresh each attempt from the prefab's own order.

### Notes

- With the global light at ~0, the minigame stages are lit only by their own
  lights — raise those, not the global light, if a stage goes too dark.
- A lower gizmo on the player was the Voice AudioSource's speaker icon, not
  a misplaced light; both lights sit at (0, 1).

## 2026-10-16 (late) — CRT television look

An old-TV layer under the VHS effect, after *Faith: The Unholy Trinity*:
scanlines, phosphor glow (bright colors bleed sideways into dark), and tube
curvature. Always on — the VHS tape still reacts to gameplay through
`_Strength`; the television it plays on does not. Scanline rows are whole
screen pixels tall so every line is the same thickness. See [[Shaders]].

**Reversible by design:** untick **CRT Enabled** on the VHS material and the
shader behaves exactly as it did before. Kept as a toggle while deciding
whether the look stays.

## 2026-10-17 — title card, custom buttons, a cursor on the TV

**Working.** Everything below is written up in the new [[UI]] page.

- **Title intro.** The menu opens on empty sky; the Oddjob Inc. title fades
  in, then Host and Join. The title is a world sprite in the sky, so it gets
  the CRT look and sinks with the sky on the pan down. `MainMenuIntro`.
- **Menu UI under the effect.** The MainMenu, Character and Van canvases
  moved from Overlay to Screen Space - Camera, so buttons get the VHS / CRT
  treatment.
- **Software cursor.** A custom sprite drawn in game so the effect covers it;
  hidden while play locks the cursor. `SoftwareCursor` on the persistent
  object.
- **Custom button art** — normal, highlight and click animation on Host,
  Join and the character arrows, via Animation transitions. Buttons sized at
  3× their art (288 × 144 for a 96 × 48 sprite).

### Problems hit, and fixes

- **Buttons drew over the cursor** on the Character and Van screens: those
  canvases were still Overlay, which draws over everything the camera
  renders — the cursor included — regardless of sorting order.
- Aseprite-imported clips do nothing on a UI button (they animate a
  SpriteRenderer; buttons are Images). Clips built by dragging sprites in.
- A clicked button stays "Selected" and keeps its highlight unless
  Navigation is None.
- Hardware cursors can never get the VHS effect — the OS draws them over the
  finished frame. Hence a software one.

### Open

- Character screen UI fades in after the pan while the character slides in.
  World Space would let it descend with the scene; not yet decided.

## 2026-10-17 (later) — dialogue, and Mr. Magee's phone call

**Working.** The first story beat. See [[Dialogue]].

- **A reusable dialogue system.** `DialogueSpeaker` (asset per character:
  name, portrait, optional talking frame, optional voice blip),
  `DialogueSequence` (asset per conversation, lines written in the
  Inspector), `DialogueBox` (types text out with pauses at punctuation; E
  finishes a line, then advances). Local only for now; sequences are assets
  so a future scripted multiplayer message can be sent as an index.
- **Mr. Magee calls on the character screen**, giving the name and skin
  fields an in-world reason. `CharacterIntroDirector`:
  dark → ring × Ring Count → pick-up → intro lines → the screen slides in →
  customize → Continue → outro lines → hang-up → engine → van as before.
  Esc and the A/D keys are blocked while he talks, and the name field is not
  focused until the screen appears (E would type into it).
- **`CameraPan` cued entry** — a camera can wait in the dark until something
  calls `PlayEntry`, instead of panning in on load.
- **`CameraPan` Slide Ui** — UI that scrolls with the world instead of
  fading. On the character screen the character sprite went inside the same
  `Screen` container as the UI, so the whole screen moves as one piece.
- Ring Seconds became **Ring Count** (and Ring Gap); a **Pickup** sound after
  the last ring.

### Problems hit, and fixes

- **Name box flickered with the portrait.** The speaker asset had
  `name_box` in Portrait and the face in Portrait Talking, so the mouth flap
  alternated between them. Face in Portrait; the name box is layout, not a
  speaker field.
- **The character slid out of step with the UI.** A World Space canvas
  already moves with the world; moving it again doubled its speed. Resolved
  by putting the character inside the sliding `Screen` container.
- **UI visible during the intro** — Camera Pan's Ui slot was empty.
- **"Compile errors" that were not.** Unity had not recompiled since the
  last edit; the scripts compiled cleanly with Unity's own compiler. A
  refresh cleared it. Check the Console's first red line before assuming.

## 2026-10-17 → 2026-11-10 — monster animation and alert, a dev skip, polish

**Working (confirmed by playing):** the monster's **alert** pause before a
chase, and the Van canvas back above the cursor. Everything else below is
built and set up in the saved files but not yet explicitly confirmed in play.

- **Monster animation.** `MonsterAnimator` drives Idle / Walk / Run in four
  directions from the host's simulation, with the player's parameter names.
  Run = the Chase state. Facing snaps to four ways with a bias so diagonal
  paths do not flicker. Controller: `MonsterBase` (a copy of `P1.controller`
  with an Alert state) under `Monster.overrideController`, which swaps in the
  clips from `monsterv1 1.aseprite`. See [[Monster AI]].
- **Alert state.** On spotting a player the monster stops, turns to face them
  and plays the alert (`look_around`, 2.4 s) for **Alert Duration**, then
  chases — or returns to patrol if the player got out of sight or range
  meanwhile. Gives the player a moment to register and react.
- **Catch range** is now a trigger circle (radius 1) on the monster, separate
  from the solid box that handles walls.
- **Dev skip.** `DevSkip` on the NetworkManager: **Q** in MainMenu or
  Character hosts at once and loads the van; Q in the van (host) loads the
  house. Editor and development builds only. See [[Session Flow]].
- **VHS continuous across scenes.** The shader runs on its own `_VhsTime`
  instead of Unity's `_Time`, and the strength carries from one scene's
  controller to the next. See [[Shaders]].
- **House VHS toned down** near the monster: base 0.2, proximity 0.3,
  falloff 3.
- **Character screen fades out** on Continue before Mr. Magee's outro, so it
  is not just sitting there while he talks. Brought back on a failed
  connection. See [[Dialogue]].
- **Join code painted on the van.** CodeText is now a world-space
  TextMeshPro, so it scrolls in with the van instead of fading in as UI.
- **Name input** has custom art (`name_input.aseprite`).
- **Player's warm bubble** larger: inner 2.5, outer 4.

### Problems hit, and fixes

- **The alert showed only its first frame.** Alert Duration (0.8 s default)
  was shorter than the clip's first frame (1 s), so the monster was already
  chasing before frame 2. The controller was fine. Match Alert Duration to
  the clip length.
- **An override controller cannot add states** — only swap clips. The alert
  needed a real controller (`MonsterBase`); pointing the existing override at
  it kept every clip swap, since both use the same player clips.
- **The VHS effect visibly restarted at each scene cut.** Unity's shader
  `_Time` is time since the scene loaded. Fixed with a global `_VhsTime` from
  `Time.unscaledTime`.
- **The system cursor flashed over the custom one between scenes.**
  `CursorControl.Unlock()` set `Cursor.visible = true` on every scene load,
  and `SoftwareCursor` hid it again only in LateUpdate — a scene load is a
  long frame, so it showed. With a software cursor present, unlocking now
  leaves the system cursor hidden.
- **The Van canvas drew over the cursor** — it was on Overlay again. Screen
  Space - Camera, Plane Distance 5, Order 100.
- **Fading the character screen needs its own CanvasGroup** on `Screen`.
  CameraPan forces the Canvas's group to alpha 1 whenever it pans in Slide
  Ui mode, so a fade there popped back in.
- **The flashlight drawing behind the player** is by design: `Flashlight`
  sets its own order every frame — 95 (behind) aiming up, 105 otherwise —
  so the prefab's Order in Layer is overwritten. Tune Order In Front Of /
  Behind Player instead.
- **Q already drops the held item** in the house, so the dev skip ignores
  the house.

## 2026-11-17 — the house planned; capture, rescue and hiding decided

**Design, not built.** See [[House Layout]] and the new
[[Capture and Rescue]].

- **The house:** nine rooms in a 3 × 3 (plus closet, pantry, a side room).
  The bottom two rows form **one long six-room loop**; the top row (a TBD
  room, the backyard, the bedroom) is all dead ends. Foyer at the front,
  from the van.
- **Removed the Foyer–Middle hall door.** With it the ground floor was two
  tight 4-room loops sharing that door — a figure-8, exactly the "run in
  circles" layout Nick wanted to avoid. Without it, one long loop, and the
  backyard sits a room deeper.
- **Capture and rescue** (after Dead by Daylight): the monster drags a
  caught player to the **backyard** — one entrance, outdoors, also holding a
  task and a hiding spot. Teammates rescue them before a timer runs out;
  everyone captured loses the round. The monster **leaves on patrol** after
  a drop instead of camping the only door — possible because it is AI.
  Answers the long-open "what does caught cost".
- **Hiding spots** (after Outlast's lockers): sparse, mostly in dead ends;
  one player each, server-decided; hidden players invisible to the monster;
  seen going in means pulled out.
- **Build order:** block out the house → A\* pathfinding → hiding → capture,
  drag, rescue → noise.

Also built this stretch, compiled, **not yet confirmed in play**:

- **`Footsteps`** (was `PlayerFootsteps`) works for anything implementing
  `IFootstepSource` — PlayerAnimator, MonsterAnimator. The monster's run is
  its chase, and its steps are never treated as "your own" (the host owns
  it). Waiting on the monster's stomp clips. See [[Audio]].
- **Door open-leaf blockers** — `Door.openBlockerPositive / Negative`, solid
  only while the door is open that way. The vertical door's face-on open
  panel stood over the walkway, so a full-panel blocker walled off the
  exit; the vertical door is being redrawn to fold flat against the wall
  instead, and needs no blockers. See [[House Layout]].
- **Transport failure → back to the menu.** Today's log had ten
  `Transport failure!` errors: **Run In Background was off**, so switching
  windows froze the game, the Relay connection timed out, and NGO shut the
  session down — cursor freed, controls dead, no way out. Fixes: tick Run
  In Background (Player settings), and `SessionManager` now returns to the
  menu on `OnTransportFailure`. See [[Networking]].

## Next

- [ ] **Hiding spots** — code built 2026-11-24 (`HidingSpot`), Nick
      drawing the art; confirm in play. Then
      **capture → drag → rescue** ([[Capture and Rescue]])
- [ ] **Investigate state** — chase still ends the moment sight breaks; go
      to the last seen position. Noise reuses it ([[Monster AI]])
- [ ] Confirm in play: MonsterRoomMask doorway cuts (each door, both ways),
      the UpDown door fade, lamps, YSort on the props
- [ ] **Noise system** — the monster cannot hear, so tasks are not yet
      dangerous. [[Noise]] has the design; [[Monster AI]] needs an investigate
      state.
- [ ] Vertical door: new fold-flat clips; delete OpenPanelLeft / Right and
      leave its blocker slots empty
- [ ] *Backburner:* campus Wi-Fi drops Relay sessions (hotspot is fine) —
      auto-reconnect if it ever matters ([[Networking]])
- [ ] *Low priority:* planned items — sneakers, teleporter, tracker, noise
      machine, potions ([[Items]])
- [ ] Monster footstep clips (code ready); confirm the player's footsteps
      after the `Footsteps` rename
- [ ] Confirm in play: VHS carrying across cuts, no system-cursor flash, the
      character screen fading before the outro, the dev skip, the code
      scrolling in with the van
- [ ] Monster: a dedicated alert animation if `look_around` should stay
      idle-only (both use it now); a sound on the alert
- [ ] Delete the old, disabled UI `CodeText` under the Van's Canvas
- [ ] More sounds — sink clang, dishes ([[Audio]]); confirm UI and flashlight clicks
- [ ] Dark vision that adjusts — grows the longer you stay in the dark, shrinks
      after bright light ([[Shaders]]). Optional.
- [ ] Owl hoots as random one-shots if the ambience loop's owls repeat noticeably
- [ ] Sink ducky: assign a **clang** clip, and make it a noise event once
      [[Noise]] exists. Course difficulty is being tuned by hand.
- [ ] More minigames — lightbulb, fireplace, sweeping ([[Tasks]])
- [ ] Decide the real catch penalty once mechanics are fleshed out
- [ ] Free a task when its occupant **disconnects** mid-minigame — hook
      `ServerReleaseIfOccupiedBy` to `OnClientDisconnectCallback` ([[Tasks]])
- [ ] Van art + animation, character screen polish ([[Session Flow]] step 3)
- [ ] A way back to the menu from the van/house (host leaving ends it for all)
