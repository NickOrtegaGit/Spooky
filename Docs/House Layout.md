# House Layout

## v1 — hand-built

1-2 hand-built layouts using Unity's Tilemap. Non-procedural. Enough for the
monster to patrol and tasks to be placed in.

### The planned house (2026-11-17)

Not built yet — the test room below is still what exists.

```
                            [closet]
   [ TBD ]      [BACKYARD]      [Bedroom]
      D              D              D
  [Library] ──D── [Middle hall] ──D── [Laundry]
      D                                 D
[side]─[ TBD ] ──D── [ Foyer ] ──D── [Kitchen]─[pantry]
                         │
                     entrance ← van
```

(D = door. The closet, side room and pantry hang off their rooms.)

- **One long loop, not small ones.** Foyer → TBD → Library → Middle hall →
  Laundry → Kitchen → Foyer: six rooms, six doors. There was a Foyer–Middle
  hall door; removing it turned two tight 4-room loops (a figure-8, easy to
  run circles in) into this one. A long loop lets a chase end without a
  capture, but costs six doors per lap, and once the monster has A\* it can
  come round the other way to cut you off.
- **The top row is all dead ends** — the TBD room, the backyard, the
  bedroom, each with one door. Dead ends are where the risk is: hiding
  spots and tasks go there ([[Capture and Rescue]]).
- **The backyard** is the capture spot: one entrance, outdoors, off the
  middle hall — a room deeper than the foyer. Also a task and a hiding spot.
  Outdoor treatment: a little moonlight (darker inside than out), wind,
  fence or hedge for walls. One Room for occlusion.
- **Foyer** is the entrance from the van, bottom centre: start safe, the
  danger is at the back.
- **TBD ideas:** dining room (bottom left), bathroom (its side room), study
  or nursery (top left).
- If one loop is still too forgiving in playtests, cut Library–TBD or
  Laundry–Kitchen too: no loops, only branches.

Before art: **block it out in plain tiles** and walk it with the dev skip
([[Session Flow]]). Chase speed is 4 units/s — a 12-tile room is 3 s across.
Each room is its own `Room` polygon; split any shape that would need a hole.

**Needs A\* first.** The monster's `DirectPathfinder` walks straight at its
target and sticks on the first wall between rooms ([[Monster AI]]).

### Built so far

One room, in `SampleScene`:

- `Grid` -> `Floor` (order 0) and `Walls` (order 1)
- Floor: 16x8, origin (-8,-4)
- Walls: 18x11, origin (-9,-6) — encloses the floor
- Walls carry `TilemapCollider2D` + `CompositeCollider2D` + static
  `Rigidbody2D`

Static walls need **no** `NetworkObject` — they are identical in the scene on
every client. Only things that move or change state need network identity.

### Unity 6 note

`TilemapCollider2D` no longer has a `Used By Composite` checkbox. It is now a
**Composite Operation** dropdown — set it to **Merge**. Without it, each tile
keeps its own collider and players catch on the seams.

### Doors

Doors are painted, not placed. A doorway is three things:

- **Frame** — 9 ordinary tiles painted into `Walls` as a 3x3. The two middle
  cells the leaf occupies must carry **no collider**, or the composite blocks
  the doorway permanently and the door can never open.
- **Marker** — one `DoorTile` painted on the frame's **center cell**, on a
  dedicated Markers tilemap with its renderer disabled. It draws nothing at
  runtime; it only marks a position, and names the prefab to spawn there.

  **Gotcha:** dragging a marker *sprite* into a Tile Palette makes Unity
  generate a plain `Tile` from it, which looks identical and is silently
  skipped by the spawner. Drag the **`DoorTile` asset** into the palette
  instead. This has now cost two debugging sessions; `DoorSpawner.logScan`
  prints each painted cell's actual type.
- **Leaf** — the moving panel, a networked prefab the host spawns.

`DoorSpawner` scans the Markers tilemap on `OnServerStarted` and spawns a
leaf per marker, the same host-spawns/clients-receive pattern as
[[Monster AI]]'s `MonsterSpawner`. The door prefab lives only in
`Assets/Prefabs/` and `DefaultNetworkPrefabs.asset` — never in the scene, or
you get duplicates.

**Why not `tileData.gameObject`?** `TileBase` can instantiate a prefab per
tile, which looks like the obvious answer. It instantiates **un-networked, per
client**, so a door one player opened would stay shut for everyone else. The
tile marks the position; the host spawns.

Because doors only exist while a session runs, empty doorways in the editor
are correct. It also means leaf alignment can only be checked by hosting —
hence `DoorTile.leafOffset` being a tunable field rather than computed.

`Door` subclasses `Interactable`, so it inherits the proximity highlight and
the server-validated E press from [[Tasks]]. Two bools replicate: `IsOpen`,
and `SwingPositive` for which way the leaf swung. The swing is decided once
from the opener's position and deliberately **not** touched on close, so a
door shuts the way it opened wherever the player stands.

Collision flips with the replicated bool, **not** when the animation ends.
Waiting for the animation would let a player walk into a door that looks open
locally but is still solid on the host.

#### Both orientations, one script

`Door.orientation` is `UpDown` or `LeftRight`, and everything axis-dependent
reads it: which coordinate decides the swing, and which way a player gets
pushed on close. `SwingPositive` means **up** for an UpDown door and **right**
for a LeftRight one — hence the axis-neutral name.

Each orientation needs its own **animator controller** (the clips differ) and
its own **prefab** (art, controller, `orientation`). They share the same
seven-state structure and the same two parameters.

Each `DoorTile` carries its own **door prefab** and `leafOffset`, so one
`DoorSpawner` on one Markers tilemap handles every orientation — the marker
decides which door goes in its frame. Both marker types paint onto the same
tilemap.

#### Bursting through

A player at full sprint opens a closed door by reaching it, with no keypress —
fleeing down a corridor is not interrupted by a doorway. It uses the same
interaction collider as the E press, so the door opens just before contact
rather than after a stall.

`burstSpeedFraction` (0.95) is of **sprint** speed, so it takes a real run-up;
a short corridor will not do it. The owner decides whether to ask and the
server re-checks the speed against the rigidbody it owns, since a client
claiming to sprint is exactly the thing to distrust.

It routes through the normal `Interact`, so the swing direction, cooldown and
animation behave as usual. It never closes a door, only opens one.

**Should be markedly louder than a normal open** — see [[Noise]], which is not
built yet. The TODO is in `Door.ServerTryBurstOpen`.

#### Pushing players clear

Closing a door on someone standing in it turns the collider solid under them.
Left to physics, depenetration exits by the **shortest overlap**, which for a
tall vertical door is up or down — straight into the wall.

So the close explicitly pushes players out, along the axis they walk
**through** the door on: up/down through an UpDown door, left/right through a
LeftRight one. Not along the doorway's span, which is where the wall is.

Server-side sweep, plus an RPC to the pushed player's own client: the owner
simulates its own movement, so a server-only transform change is overwritten
on the next input frame. The RPC also zeroes velocity, or they drift back in.

**Player Layers** can stay broad: the sweep only ever moves objects that are
player objects (`IsPlayerObject`), so it never shoves the monster.

### Room occlusion

The player sees only the room they are in. Everything outside it is black —
including other players and the monster, and including the flashlight beam,
which stops at the room boundary because the mask draws over it.

- **`Room`** — a `PolygonCollider2D` (trigger) marking one room's **visible**
  extent. Draw it to include everything that should be seen from inside: floor,
  walls, decorations, not just walkable floor. Concave shapes are fine;
  self-intersecting ones triangulate into garbage.
- **`RoomTracker`** — finds the local player's room each frame and caches each
  room's polygon as a world-space mesh (`PolygonCollider2D.CreateMesh`).
- **`RoomOcclusionFeature`** + `Spooky/RoomOcclusion` — stencils the current
  room's mesh, then fills everywhere the stencil did not mark.

**Rooms are visibility units, not architectural ones.** A hallway players
should see down end to end is one Room however many doorways it has, and a
large room reveals all of itself the moment you enter.

**Membership is sticky.** The current room holds until the player is fully
out of its polygon, so where two rooms **overlap**, the one you came from
wins until you leave it (2026-11-18 — before, whichever room was first in
the list won, and standing in an overlap flickered between them). Being
inside *no* room — a doorway, a seam between polygons — keeps the last one.
Without that, gaps flicker. "Inside" is the player's position point (the
pivot), not their whole collider.

**The monster is cut at doorways (2026-11-23, built, not yet confirmed).**
Occlusion alone left it visible over the wall as it went through a doorway
(polygons include walls and overlap). `MonsterRoomMask` (on the RoomTracker
object) gives the monster a tighter cut: a **SpriteMask** shaped like your
room's polygon with the **far side of each doorway erased**, and the
monster's sprites set to *Visible Inside Mask*. Walking out, the part past
the doorway line disappears while the rest stays — it walks out of view.
Per pixel, not a fade: a whole-body fade was tried and dropped the same day,
because the monster could pop in at full size right next to you.

- The doorway line is the wall-gap cell found near the door's **marker**
  (now replicated, `Door.Marker`); side doors' markers sit in the gap,
  up-down doors' a row above it.
- A doorway leading **up** out of your room cuts a monster's height (3)
  past the line, so a monster under a north door keeps its head; walking
  out, it goes head first as its feet cross. Side-door cuts reach a
  monster's height up for the same reason.
- Masks are built per room on first entry (4 px per unit) and rebuilt when
  doors or their markers arrive. During a room cross-fade the previous
  room's mask stays on too. No room → no mask, or the monster is invisible.
- Local per client. Footsteps are separate, so you still hear it go.

**Crossing cross-fades.** Both rooms are stencilled for `transitionSeconds`
while the old one blacks out, so the screen never blinks between them.

Ordering matters: the feature must sit **above** `Vhs Render Feature` in
`Renderer2D`, so the distortion applies to the masked image and not a clean
one.

Gotchas:

- Creating a material with right-click → Create → Material gives it the
  **default sprite shader**, not the one you right-clicked. Set Shader to
  `Spooky/RoomOcclusion` by hand or there is no Occlusion Color to set.
- Test the mask in **red**, not black. Against a house lit at 0.08 global,
  black-on-black cannot be told from the mask never rendering.

### Overhead art

Wall tops and anything else that should draw over the player live on their own
tilemap: no colliders, sorted above the player. `OverheadFader` fades them
tile by tile in an ellipse around the **local player** and — since
2026-11-23, **Reveal Monster** — the **monster** (a taller ellipse, from
`MonsterAI.All`, which every client keeps). Originally the monster was left
out so it stayed concealed behind overhead art; room occlusion now hides it
outside your room, and watching it vanish under a doorway's wall top read
wrong. Turn Reveal Monster off if it ever spoils a hiding spot. Where the
two ellipses overlap a tile takes the deeper fade. Remote players are still
left out. It takes a list, so several overhead layers can share one fader.

**UpDown door leaves fade too** (2026-11-23, **Fade Up Down Doors**). A
door in a horizontal wall stands up like the wall top, so it stayed solid
in the middle of a faded wall. The fader walks `Door.All` and fades each
UpDown leaf's `SpriteRenderer.color` with the same ellipses, curve and
timing as the tiles. The leaf is one sprite, so it fades as a whole, judged
by its nearest point to the ellipse center (it is tall; a center would be
too far away). LeftRight doors are left alone. **Only from behind:** a
door fades only for someone whose feet are above the doorway's line (the
closed collider's center), like the wall tops — standing in front of it,
it hides nothing, and fading it there looked wrong.

Purely local presentation. Nothing replicates.

### Room hide zones (2026-11-23)

Rooms overlap where one room's wall top hangs over another's floor — the
library's north wall over middle_room's bottom-left corner. middle_room's
polygon must keep that floor (it is walkable), so the occlusion shows the
library's wall art from inside middle_room, which looks wrong.

`RoomHideZone`, on a **child of the Room**, with its own PolygonCollider2D
traced over the offending tiles: while the local player's current room is
that Room, every tile on its **Layers** (e.g. OverheadLow) whose center is
in the polygon is set to alpha 0. Leave the room and they come back. The
collider is only an editable shape — switched off at runtime, so it never
affects physics or room tracking. OverheadFader checks
`RoomHideZone.IsHidden` so its fade never brings a hidden tile back.
Orange outline in the Scene view. Local only.

### Gotcha: animated sprites drift unless the frames are uniform

A door that slides around as it animates is an **import** problem, not an
animation one. Three settings have to agree:

- **Mesh Type: Full Rect**, not Tight. Tight crops every frame to its used
  pixels, so frames end up different sizes and each centers on its own pivot.
  The Sprite Editor shows this — the frame rectangles will not match.
- **Pivot Alignment** on the hinge, not a corner. For an up/down door that is
  Bottom Center.
- The Aseprite canvas the same size across all tags, with the hinge on the
  same pixel.

Changing the pivot moves the sprite relative to its transform, so
`DoorTile.leafOffset` **and** the prefab's collider offset both need retuning
afterward. Expect to redo them together.

### Interaction range is per-object

`Interactable.extraInteractRange` adds to the player's base range for that one
object — a tall vertical door needs more reach than a typewriter.

Three places have to agree, or the prompt and the interaction disagree:

- `PlayerInteractor`'s sweep radius includes `maxExtraInteractRange`, so
  objects granting themselves reach are found at all. **Keep it at least as
  large as the biggest `extraInteractRange` in the scene.**
- The per-object test uses that object's own allowance.
- The **server's** re-check includes it too. Leave it out and the client draws
  a prompt the server then silently refuses.

### Gotcha: interaction range measured from the pivot

`PlayerInteractor` measures to an interactable's **collider bounds**, via
`ClosestPoint`, not to `transform.position`. A door hinged at its bottom edge
has its transform below the whole doorway, so a pivot-based check rejected
interactions from above while the client still drew the prompt — a silent
failure with no log anywhere.

Client detection and the server's re-check share the same helper so they can
never disagree. Any future interactable with an off-center pivot depends on
this.

### Gotcha: tiles ship with their color locked

**Tiles generated from a sprite sheet get `TileFlags.LockColor`**, which makes
`Tilemap.SetColor` do **nothing** — silently. No error, no warning, and
`GetColor` still reads back the value you just wrote, because the tilemap
caches it. Every fade looks like it is working while the screen never changes.

All 373 tiles in this project shipped locked. To check and clear:

```
grep -rh "m_Flags: [^0]" Assets --include="*.asset" | sort | uniq -c
sed -i '' 's/^  m_Flags: 1$/  m_Flags: 0/' Assets/Art/Tiles/*.asset
```

**Quit Unity first** — with the project open it holds the assets in memory and
writes its own copy back over the edit. Reimport afterward.

Clearing the lock is safe on shared tiles: it only makes a tile *capable* of
per-cell tint. Nothing tints it unless something calls `SetColor`, and only
`OverheadFader` does, only on the layers it is given.

New art drawn from a sprite sheet comes in locked again, so re-run the grep
when a fade mysteriously does nothing.

### Still needed

The planned house above, blocked out in tiles. A second layout. (Vertical
left/right doors exist now — `Door.orientation` — with their open leaf being
redrawn to fold flat against the wall.)

## v3 — procedural, deterministic

The hard constraint: **every client must see an identical layout.**

The host generates from a seed and shares either the seed or the generated
layout data. Layouts **cannot** generate independently per client — floating
point and iteration-order differences cause divergence, and divergence means
players walk through walls that exist only on someone else's screen.

Safer default: host generates, then sends the resulting layout data. Sharing
only the seed requires the generation code to be perfectly deterministic
across machines, which is easy to get subtly wrong.

## Note: task objects need to be findable, not fixed

[[Gameplay Loop]] has players finding tasks by exploring rather than
following a waypoint. That does **not** mean every object has a fixed home —
a computer could be in any of several rooms, and searching for it is the
point.

Procedural generation is a v3 stretch goal and explicitly **not a priority**.
If it happens, good; if not, hand-built layouts are fine.

## Feeds into

- [[Monster AI]] — patrol routes and pathfinding grid come from the layout
- [[Tasks]] — task placement needs valid rooms
