# Capture and Rescue

**Planned, not built** (decided 2026-11-17). What getting caught costs, and
how teammates undo it. Settles the "what happens when the monster catches a
player" question in [[Monster AI]] and [[Gameplay Loop]].

Inspired by Dead by Daylight's hooks, with one big difference: the monster
is AI, so camping is a rule we set, not a player habit to fight.

## The loop

1. The monster catches a player.
2. It **drags them to the backyard** ([[House Layout]]) — through the house,
   in view of anyone nearby.
3. It drops them at the **capture spot** and **leaves on patrol**.
4. The captured player waits on a **timer** (bleed-out / struggle).
5. A teammate reaches them and frees them before the timer runs out — or
   they are out of the round.
6. Everyone captured = the round is lost.

## Why the backyard

- **One entrance.** A rescue means walking into a dead end; if the monster
  comes back, there is no other way out. High stakes by layout.
- **Outdoors = exposed.** Few walls, long sight lines — the easiest place in
  the house to be seen.
- **It also holds a task and a hiding spot**, so it is not only visited for
  rescues. The hiding spot is where a rescuer waits for the monster to go.
- Deep in the house: off the middle hall, a full room from the foyer.

## Anti-camping — a rule, not a fight

A monster waiting by the only door makes a rescue impossible, and a
guaranteed death is no fun for anyone. Because the monster is AI:

- After dropping a player it **always leaves** on patrol.
- It **returns now and then**, not constantly — the rescue becomes a timing
  game: watch it leave, go.
- Later, [[Noise]] can pull it away (or back) — a teammate making noise
  elsewhere as a distraction.

## Open decisions

- Timer length; whether struggling or teammates nearby change it.
- Does a rescued player come back hurt (slower, one more hit is final)?
- Can the same player be captured twice? (DbD: second hook kills.)
- What a rescue takes — a press, a hold, a small minigame.
- What the captured player does meanwhile — watch, struggle, spectate.

## Networking — the portfolio part

- **Dragging.** Players simulate their own movement (owner-authoritative;
  see [[Player]]). While carried, the server must take over the captured
  player's position — owner input off, position driven by the monster.
  The door's push-clear `TeleportRpc` is a small version of the same idea.
- **Capture state** replicates (like `PlayerState.IsCaught` now), so every
  client shows the captured player at the spot and their teammates' HUDs
  agree on the timer.
- **Rescue** is a server-validated interaction, like tasks and doors.
- **All captured → round lost** decided on the server.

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

## Build order

After A\* pathfinding ([[Monster AI]]): **hiding spots first** (simpler,
and needed before the monster gets smarter), then capture → drag → rescue.
