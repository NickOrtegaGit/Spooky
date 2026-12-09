# Capture and Rescue

**Spec settled 2026-11-28, not built.** What getting caught costs, and how
teammates undo it. Settles the "what happens when the monster catches a
player" question in [[Monster AI]] and [[Gameplay Loop]]. First planned
2026-11-17 as a drag to the backyard; replaced by Nick's **root trail**.

Inspired by Dead by Daylight's hooks, with one big difference: the monster
is AI, so camping is a rule we set, not a player habit to fight.

## The loop

1. The monster catches a player (only in **Chase** — see [[Monster AI]]).
2. A **root trail** grows tile by tile from the monster to the **tree** in
   the backyard ([[House Layout]]); the player travels along it, unseen,
   and is regurgitated onto the tree to hang.
3. The monster stays where it caught them and goes back to patrol.
4. The hanging player waits on a **60 s timer**.
5. A teammate frees them in time — or they free themselves (placeholder,
   below) — or they die.
6. Every player dead = the round is lost.

## Why the backyard

- **One entrance.** A rescue means walking into a dead end; if the monster
  comes back, there is no other way out. High stakes by layout.
- **Outdoors = exposed.** Few walls, long sight lines — the easiest place in
  the house to be seen.
- **It also holds a task and a hiding spot**, so it is not only visited for
  rescues. The hiding spot is where a rescuer waits for the monster to go.
- Deep in the house: off the middle hall, a full room from the foyer.

## The catch

- Contact catches only while the monster is in **Chase**; bumping into it
  in Patrol or Alert is a scare, not a catch (built 2026-11-27,
  `MonsterCatch`). A hiding-spot **pull-out** is a full capture too.
- **Grab animation** on both the monster and the player. The player's
  **held item drops** where they were caught — anyone can pick it up.
- The captured player's **sprite is hidden** from the grab until they appear
  on the tree. Not catchable, no input, no items while in transit.
- The monster **stays put** — it never carries anyone, never teleports, and
  goes back to patrol from where it is once its animation ends.

## The root trail

The trail is how the player gets to the tree, and a sign left for the team:
a capture happened, and exactly where. It follows a route players can walk,
so a teammate can follow it back to where it started (and where the monster
probably still is).

- **Start tile.** Of the grid tiles the monster is standing on plus the ring
  around them: the **closest walkable tile the monster is not on** (measured
  from its feet). If there is none (boxed in), the closest walkable tile it
  **is** on. So the trail never starts sloppily under its feet.
- **End tile.** An exact cell Nick marks by the tree. Same for every capture.
- **Path.** Shortest path on the NavGrid — **around walls and obstacles**,
  through doorways **whether the door is open or closed**. **4 directions
  only**, to match the art, with a **small turn penalty** so it makes long
  straight runs instead of zigzagging (same length, fewer corners).
- **Growth.** One tile at a time at **Seconds Per Tile** (Inspector) — a
  fixed time per tile, not a fixed total: a capture across the map is meant
  to be a long, dramatic ride. Tune it so it does not drag.
- **Art.** Nick's tiles: horizontal, vertical, and the 4 corners. A **faint
  glow** so it shows in the dark.
- **Lifetime.** Stays **20–30 s** (Inspector), then fades. A new capture
  starts the old trail fading **at once**, so there is only ever one trail
  on the map.
- **Camera.** The captured player's camera follows the trail's head, and
  each room is **revealed as it passes over it**. Everyone else keeps their
  own view. On arrival the camera is back on the player as normal.

## The tree

- **4 hanging spots.** Each has its own **rescue stand point**.
- **Timer: 60 s.** No struggle mechanic and no HUD for now (both later).
- **Rescue:** a teammate presses **E** on the hanging player, like any
  interaction (a freeing minigame later). The freed player
  stands at that spot's rescue point, unhurt, and **cannot be caught for a
  few seconds** (Inspector) — the monster can still see and chase them.
- **Self-free (placeholder, 2026-11-28):** on a **first** hang, the hanging
  player can press **E** to free themselves — same result as a rescue.
  Stands in for a real struggle / self-freeing mechanic Nick will design
  later. Without it a solo player would be done after one catch.
- **Second capture is death** (like DbD): the trail still runs, the player
  is hung, then dies at once — no countdown, no rescue.
- **Timer runs out:** dead.
- While hanging, the player's camera is on themselves as normal.

## Anti-camping — a rule, not a fight

The monster never goes to the backyard because of a capture — it stays
where it caught you. On top of that, the backyard is **off its patrol for
30 s** after every capture, so a wandering patrol cannot walk in right after
a drop. After that it is a normal patrol stop. Later, [[Noise]] can pull it
away (or back) — a teammate making noise elsewhere as a distraction.

## Death, round end, disconnects

- **Dead players spectate** any player who is not dead, hanging ones
  included; **Space** switches. Roaming ghosts later.
- **Round lost** only when **every player is dead** — hanging players can
  still be freed (or free themselves), so they keep the round alive. Changed
  2026-11-28 from "all hanging or dead": that made one catch the end of a
  solo game. A **"Round lost"** overlay, then everyone goes back to the van
  (a fresh lobby).
- **Disconnects:** a captured or hanging player who disconnects has left the
  round. If everyone still connected is dead, the round is lost.

## Networking — the portfolio part

- **No dragging needed.** Movement is already host-authoritative (input →
  RPC → host physics, see [[Player]]), and the trail replaces carrying. The
  host moves the player straight to the tree when the trail arrives.
- **Trail: one message.** The host sends start cell, end cell and start
  time once; every client computes the same path from the same NavGrid and
  grows it locally. Nothing streams per tile.
- **Capture state** replicates (Free / in transit / hanging / dead, plus the
  capture count), so every client agrees on who is where and on the timer.
- **Rescue** is a server-validated interaction, like tasks and doors.
- **Round lost** is decided on the server.

## Hiding spots

Outlast-style lockers / wardrobes / under-bed spots. Planned alongside
capture: hiding is how a chase ends without a capture.

- **One player per spot, server-decided** — the task occupancy pattern
  ([[Tasks]]).
- A hidden player is **skipped by `FindVisiblePlayer`** — the monster cannot
  see them.
- **Seen going in = pulled out.** If the monster is chasing you with line of
  sight when you hide, it checks the spot and pulls you out. Otherwise
  hiding is a free escape. The **alert** pause is the window to reach a spot
  unseen.
- **Sparse:** roughly one per two or three rooms, mostly in **dead ends**
  (bedroom closet, pantry, the side room) — the reward for risking a room
  with one way out. One in the backyard.
- Inside: a narrow view, the monster's footsteps (see [[Audio]]), dread.

### Built 2026-11-24 — `HidingSpot` (not yet confirmed in play)

Nick's rules: modular, only the art changes per spot.

- **E** in range → the player snaps to the spot's **Entry Point**, faces
  it, and plays a get-in clip while the spot plays its own (doors open and
  shut). Then the player's sprite is gone and the spot loops a **"someone's
  in here"** clip (eyes in the dark) — a cue for players only; the monster
  reads the host's state, never the art.
- **E again** → the spot's get-out clip, then the player reappears with a
  get-out clip, then is free.
- Phases, host-timed and replicated: Empty → Entering → Hidden → ExitSpot →
  ExitPlayer → Empty. Each Seconds field matches its clip.
- **Not catchable** from the first E until fully out (colliders off,
  `MonsterCatch` skips them). Coming out on top of the monster catches you
  as the colliders return — your risk.
- While hiding: no movement, no items, footsteps stop, normal view (your
  own light bubble stays on your screen only). **Getting in drops what you
  hold** at your feet, outside the spot (2026-12-08; was "you keep your
  item"): a flashlight lying by a wardrobe tells teammates someone is
  inside, and you come out in the dark.
- An occupied spot shows **no prompt** to anyone else
  (`Interactable.IsAvailableTo`).
- **Seen going in = pulled out:** a monster in **Chase** when its target
  hides walks to the entry point and pulls them out — a catch, until
  capture exists. Gives up after 15 s if it cannot get there. Hiding during
  the **Alert** pause is a clean escape.
- Animators, kept traditional so the graph reads at a glance: the spot's
  controller has a bool **Occupied** — idle → enter (Occupied true) → exit
  (Occupied false) → idle (exit time). get_in / get_out play once (tag
  Repeat 1); enter holds its last frame while someone is inside. A
  pull-out drops Occupied too, so the doors open as they are yanked. The
  player's controller uses the same chain on a bool **Hiding** (true until
  they reappear); without it the player just vanishes and reappears.
- A hider who disconnects frees the spot.

## Build order

Hiding spots are built (2026-11-24). Capture next, in this order — each
step testable on its own:

1. **Capture state** on `PlayerState` (Free / in transit / hanging / dead,
   capture count), replacing `isCaught`. The tree: 4 hanging spots with
   rescue points and the end cell; the timer; E to rescue, and E to free
   yourself on a first hang; invincibility;
   second capture = death. Capture moves the player straight to the tree
   at first — no trail yet.
2. **The trail**: start-tile rule, 4-direction A\* with a turn penalty and
   doors passable, the Trail tilemap with Nick's pieces, Seconds Per Tile,
   glow, lifetime and fade-on-next-capture. Player arrives when it does.
3. **Camera along the trail**, revealing rooms as it passes.
4. **Grab animations** (monster and player) and the item drop.
5. **Monster**: back to patrol after the grab; backyard off patrol for 30 s.
6. **Round lost** overlay and return to the van; **spectating**.
