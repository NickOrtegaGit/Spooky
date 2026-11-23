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

## Pathfinding — deliberately deferred, now next

**The planned house ([[House Layout]], 2026-11-17) has a six-room loop**, so
A\* is no longer deferrable: `DirectPathfinder` sticks on the first wall
between rooms, and the loop's point is that the monster can come round
either way. Build it on the blocked-out house.


Currently `DirectPathfinder`: walk straight at the target. Correct in one
open room, wrong as soon as the house has concave geometry.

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
