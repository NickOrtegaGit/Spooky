# Monster AI

Built for v1. Patrol -> chase verified across host and client. Alert
(between them) and four-direction animation added 2026-11-10, confirmed on
the host.

## Requirements

**Host-authoritative.** The host runs the state machine and replicates the
result, so every client sees the same monster in the same place doing the
same thing. Clients never simulate the monster independently. See
[[Architecture]].

## v1 states — built

`Assets/Scripts/Monster/MonsterAI.cs`

- **Patrol** — walks `PatrolRoute` children in order, looping
- **Alert** (2026-11-10) — spotted a player: stands still, faces them, plays
  the alert animation for **Alert Duration** (2.4 s), then chases. If the
  player broke line of sight or left `loseInterestRadius` meanwhile, it goes
  back to patrol — so ducking out of view during the alert is a real escape.
- **Chase** — moves toward the detected player at chase speed

State lives in a `NetworkVariable<State>` so clients drive animation (and
later audio) off it without extra RPCs. **Append new states at the end of
the enum** — it replicates as a number.

### Detection

Values as set on the prefab:

- `detectionRadius` 2.5 — spot a player (→ Alert)
- `loseInterestRadius` 8 — leave chase
- `patrolSpeed` 2, `chaseSpeed` 4

The gap between them is deliberate **hysteresis**. Equal values make a player
at the boundary flicker between states every frame.

- Line of sight: `Physics2D.Raycast` against the `Walls` layer (layer 6).
  Walls genuinely hide players — the core hiding mechanic.

### Tuning

Select the Monster prefab to see gizmos: yellow = detection radius, orange =
lose-interest radius, cyan = patrol route.

## Animation

`MonsterAnimator` (2026-11-10). Uses the player's parameter names — MoveX,
MoveY, IsMoving, IsSprinting — plus **IsAlerted**.

- The host works out facing and moving from the Rigidbody's velocity and
  replicates them; every client runs its own Animator from those. No
  NetworkAnimator.
- **Run = Chase**, **IsAlerted = Alert**, both read from the replicated
  state, so nothing extra crosses the wire.
- Facing snaps to four ways. **Turn Bias** (1.2) keeps the current axis
  until the other clearly wins, so a diagonal path does not flicker between
  two sprites. During Alert it faces the target, not its last movement.

Controller setup:

- `Assets/Art/monster/MonsterBase.controller` — a copy of `P1.controller`
  with an `alerted` state: Any State → alerted on IsAlerted (Can Transition
  To Self **off**, or it restarts every frame); alerted → Run / Walk when
  IsAlerted clears.
- `Monster.overrideController` — base MonsterBase, swaps the clips from
  `monsterv1 1.aseprite` into Idle / Walk / Run. An override can only swap
  clips, never add states; that is why MonsterBase exists.
- Clips: walk 6 × 250 ms, run 4 × 150 ms, `look_around` 1000 / 200 / 1000 /
  200 ms — used both as idle and as the alert.
- **Alert Duration must cover the clip.** At 0.8 s only the first (1 s)
  frame ever showed.

## Catching

`MonsterCatch` catches on contact or trigger entry. The **catch range** is a
trigger `CircleCollider2D` on the Monster object (radius 1, offset (0, −1)),
separate from the solid `BoxCollider2D` that stops it at walls — resizing
that would get it stuck in doorways. Touching the box still catches, so the
circle only ever widens the range.

## Pathfinding — A\* (2026-11-23, built, not yet confirmed)

**The planned house ([[House Layout]], 2026-11-17) has a six-room loop**, so
A\* stopped being deferrable: `DirectPathfinder` sticks on the first wall
between rooms, and the loop's point is that the monster can come round
either way.

- **`NavGrid`** (scene object in the house) — one cell per tile. Walkable =
  has a tile on a **floor tilemap** and nothing on the **blockers** layers
  (Walls; later an Obstacles layer for props) overlaps an **agent-size**
  square (0.9). Built once on first use (`Physics2D.OverlapBox` per cell —
  the Walls composite is *Polygons*, so solid inside). A\* is 8-way with
  octile distance, **no corner cutting**, a binary heap, and stamped scratch
  arrays so a search costs only what it visits.
- **`AStarPathfinder : IPathfinder`** — keeps its path; searches again when
  the target moves a cell (at most every 0.2 s) or the path is 1 s old.
  Each step it aims at the **furthest path point in a clear straight line**
  (box cast, up to 8 ahead), so it cuts across rooms instead of
  staircasing. No route → straight at the target (the old behavior).
- **Planned for the feet**, not the pivot: the monster's solid box sits a
  unit below its pivot, and that is what has to fit a doorway. Waypoints
  still mark where the pivot stands; MonsterAI converts. A waypoint the feet
  cannot stand on logs a warning at spawn — it would stall the patrol.
- **Props** (dog, tree, doghouse — 2026-11-24): solid colliders on an
  **Obstacles** layer, added to NavGrid's **Blockers** next to Walls, then
  NavGrid → Rebuild. Nothing per prop beyond the layer. The grid is built
  once, so a prop that moves at runtime is not tracked.
- **Doors** (below) are not blockers: doorways are walkable.
- **Doorway points (2026-11-23):** the shortcut skimmed door-frame corners
  (about 5 cm of clearance) and the monster stuck on them. Where a path
  crosses a door (`Door.All`, the collider's bounds), the points in the
  doorway are replaced by two **fixed** ones, 0.7 beyond each edge along the
  way through; the shortcut may aim at them but never past. Skipped when
  already lined up in the doorway's lane (no turning back on a re-plan
  mid-doorway), when the point is off the grid, or when the target is
  standing in the doorway. Yellow squares in the Monster's gizmo.
- **On the marker line:** first version centered on the door's collider —
  a side door's runs 3 tiles up the wall, so the line went through solid
  wall above the gap and the monster pinned itself there. Now the line
  across the doorway comes from the door's **Markers tile** (DoorSpawner
  hands it to `Door.SetMarker`); a hand-placed door falls back to the
  middle of the open cells. If the straight line through would touch a
  wall, the door gets no fixed points and the plain grid route is used.
- **Gizmos:** select NavGrid for walkable (green) / blocked floor (red)
  cells, even outside play mode (right-click → Rebuild after editing walls).
  Select the Monster in play for its route (red) and current aim (white).

Not solved by A\*: **chase still ends the moment line of sight breaks**, so
the monster will not follow a player round a corner. A "go to last seen
position" (investigate) state is the natural next step.


### Doors — decided 2026-11-23

A\* treats doorways as walkable; the monster deals with a closed door when
it reaches it, **the same way players do**:

- **Patrol (walking):** opens it normally.
- **Chase (running):** bursts it open — the thud. Rare mid-chase (the player
  usually left it open), but it rewards **closing a door behind you**.
- **Built 2026-11-23:** `Door.ServerOpenFrom(position, burst)` — the swing
  side now comes from a position, so a player and the monster share one
  path. MonsterAI probes a body-sized box `doorProbeDistance` (0.6) ahead
  of its feet; patrol opens and waits `doorPauseSeconds` (0.5), chase
  bursts without stopping. It never closes doors — an open door is a clue.
- The swing side only matters for **UpDown** doors; the LeftRight door now
  opens both ways the same for visibility.
- **A door shut on the monster** pushes it clear like a player
  (`MonsterAI.ServerPushClearOf`), or it would be trapped in the collider.

Before 2026-11-23, `DirectPathfinder`: walk straight at the target. Correct
in one open room, wrong as soon as the house has concave geometry. Still the
fallback when the scene has no NavGrid.

**A\* is a swap-in, not a rewrite**, because movement goes through
`IPathfinder.GetNextStep()` — the single place direction is computed. Adding
A\* means one new class implementing that interface; the state machine,
networking, and detection are untouched.

Deferred because in a single open room, correct A\* and broken A\* look
identical — it would be untestable code. Build it when [[House Layout]] has
multiple rooms to path around.

Keep the seam honest: never compute `(target - pos).normalized` outside
`MoveToward()`.

## Prior art

BABEL used enemy/boss AI state machines. Same pattern applies; the new part
is that state lives on the host and replicates, rather than running locally.

## Gotcha: prefabs cannot reference scene objects

The waypoint array was originally `[SerializeField] Transform[]` assigned in
the scene. Converting the Monster to a prefab **silently nulled every entry**
— a prefab asset lives on disk and cannot hold references to objects that
exist only in a scene.

Fix: `PatrolRoute` is a scene singleton the monster looks up in
`OnNetworkSpawn`. Same pattern as `SpawnManager` for [[Player]] spawns.

Watch for this with any prefab that needs scene data.

## Possible: noise attraction

**Not decided.** One candidate for coupling the monster to the task loop, so
the two systems create tension instead of running in parallel. Would need an
`Investigate` state — moving toward a position without having seen a player.

Undecided: noise radius, whether task types differ in loudness, whether
failure is louder. Likely a third state (**Investigate**) that moves toward a
noise position without having seen a player.

## Open questions

- ~~What happens when the monster catches a player?~~ **Decided
  2026-11-17:** it drags them to the backyard; teammates rescue them. The
  monster then leaves on patrol rather than camping the only door. See
  [[Capture and Rescue]] — new AI work: carry, drop, leave.
- **Hiding spots** (planned): hidden players are skipped by
  `FindVisiblePlayer`; seen going in means pulled out. See
  [[Capture and Rescue]].
- Should chase have a memory/investigate state (move to last known position)
  rather than instantly giving up?
