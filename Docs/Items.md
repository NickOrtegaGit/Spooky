# Items

Things the player picks up, carries, and uses. **Built** — see the flashlight
below.

Items are deliberately **simple**. They are not an inventory system — they are
one object in one slot with one action.

## Rules

- **One item at a time.** No inventory, no slots plural. The constraint is the
  design — it forces choices about what to carry and what to leave.
- Items on the ground behave exactly like any other [[Tasks|interactable]]:
  walk into range, the prompt appears above the player's head, press E.
- **Swap on pickup.** Picking up a new item while holding one **drops the old
  one** and equips the new. No "inventory full" state to communicate.
- A **caught** player drops what they are carrying. See [[Player]].
- **Hiding drops it too** (2026-12-08): getting into a hiding spot leaves the
  item at your feet, outside the spot (`PlayerItemSlot.ServerDropAtFeet`).
  Nothing comes in with you — including the flashlight.
- Items can be dropped and **picked up by anyone**, including teammates.
- **Drops land on open floor** (2026-12-10). Q tries one step **below** the
  player, then **left**, then **right**, and **above** only as a last resort;
  the first that is open floor wins (the monster's NavGrid: floor with no
  wall). None open: the middle of the nearest open floor tile. Facing no
  longer matters. Hiding and being caught drop at the feet, snapped the same
  way. Fixes items lost inside walls.

## Controls (placeholder bindings)

| Key | Action |
|---|---|
| `E` | Pick up (drops current item first if holding one) |
| `Q` | Drop |
| `Space` | Use |

All three are placeholders until there is a real input map.

## Built

`Assets/Scripts/Items/`

- **`CarryableItem : Interactable`** — holder in a `NetworkVariable<ulong>`
  (`ulong.MaxValue` = on the ground). Swaps between a **ground sprite** and a
  **held sprite**, disables its collider while held so it cannot be picked up
  twice, and exposes an `OnHeldStateChanged` hook for per-item behavior.
- **`PlayerItemSlot`** — the single slot. Q drops, Space uses. Swap-on-pickup
  happens in one server-side call so no frame sees an empty hand.
- **`Flashlight : CarryableItem`** — the first real item.
- **`FlashlightAim`** — on the player; 360-degree mouse aim.
- **Draw order is set in code, every frame.** `Flashlight` orbits the
  player and sets its sprite to **Order Behind Player** (95) while aiming up
  (20°–160°) and **Order In Front Of Player** (105) otherwise; the player is
  100. The prefab's Order in Layer is overwritten — tune those two fields.
- **`PlayerLightControl`** — the player's light bubble, with counted
  suppressors so multiple sources can dim it without fighting.

### Drawback: the flashlight blinds you

Holding the flashlight **suppresses the player's own light bubble** — on or
off. Carrying it unlit is strictly worse than empty-handed, and that is
intended: picking it up is a commitment, and dropping it is a real decision.

This is the pattern for every item. Each gets a `CarryableItem` subclass and
implements its drawback in `OnHeldStateChanged`.

### Aim: mouse, not WASD

The beam aims freely at the mouse while the **body stays four-directional**.

Four-direction facing was tried first and felt janky — moving diagonally
flipped the beam depending on which axis was larger. First-axis-wins logic
fixed the worst of it (and still drives the body), but free aim removed the
problem instead of managing it. It also plays better: you can back away from
something while keeping it lit.

Networking: the owning client computes the angle from **its own camera**,
sends it throttled (20 Hz, 2-degree threshold — a mouse moves every frame and
does not need replicating that often), and the server writes it to a
`NetworkVariable<float>`. Remote clients interpolate with
`MoveTowardsAngle`, so it looks smooth between updates.

The item sprite still snaps to the nearest of four drawn angles, each with
its own hand offset, so it reads as staying in the same hand.

## Worked example: the flashlight

1. Flashlight sits on the floor
2. Player walks into interact range -> prompt appears above their head
3. Press `E` -> flashlight is now in the player's item slot
4. `Space` uses it (toggles the light)
5. `Q` drops it where the player stands

The flashlight is the obvious first item because [[Shaders]] lighting already
works — a held Light 2D is most of the implementation.

## Items and tasks — undecided

Whether tasks require items ("find the key for the cabinet") is **not
decided.** Fetch objectives would promote exploring the map, which fits
[[Gameplay Loop]]'s find-it-yourself design.

Not hard to add later, so it stays open. Build items as a standalone system
first; wire them to [[Tasks]] only if that turns out to be wanted.

## Networking notes

Carried items are the first system here that needs **ownership transfer** —
everything so far has been server-owned or purely local.

Things to get right:

- Who holds what must replicate; every client has to see the flashlight in
  the right player's hands
- Drop position is **server-authoritative**, like everything else. A client
  does not get to decide where an item lands.
- The held/dropped transition must be atomic. Two players pressing E on the
  same item in the same frame must not both get it. **Decided: first request
  the server processes wins**; later requests see the item already held and
  are rejected. RPCs arrive in order, so this needs only an explicit
  already-held check, not a queue.
- Swap-on-pickup is two operations (drop old, take new) that should resolve
  as one on the server, or a caught edge case could leave a player holding
  nothing while the old item vanishes.

## Planned items — ideas, low priority

Brainstormed 2026-11-17. **Not scheduled** — the house, A\*, hiding and
capture come first ([[Progress Log]]). Each still follows the rules above:
one slot, Space to use, a drawback.

| Item | Use | Uses | Needs |
|---|---|---|---|
| Sneakers | wear: your footsteps make no [[Noise]] | infinite | noise system |
| Teleporter | Space drops a pad; Space again returns you to it | once | — |
| Tracker | Space opens a map of the house with every player and the monster | infinite | — |
| Noise machine | Space sets it off; draws the monster for ~15 s; it destroys it | once | noise + Investigate |
| Potions | Space drinks: a timed boost with a drawback | once | status effects |

### Sneakers

Silent footsteps for the wearer. **The slot is the cost** — wearing them
means no flashlight or anything else. Depends on what footsteps cost: if
only sprinting is heard, sneakers mean a silent sprint. Sound is not noise
([[Audio]]): teammates might still hear soft padding, which also shows who
is wearing them.

### Teleporter

First Space drops a pad where you stand (a networked object everyone sees);
second Space returns you to it, and the item is gone. The move is
server-driven, like the door push-clear's `TeleportRpc`.

- **Backyard loophole:** a pad outside the backyard makes rescue-and-escape
  trivial, beating the one-exit design ([[Capture and Rescue]]). Decide:
  reward the planning, or no pads in the backyard / no teleport just after
  a rescue.
- Possible drawback: a loud noise where you arrive.
- What happens to a placed pad if its owner is captured?

### Tracker

A screen like the minigame panels: the house as a map, dots for every
player and the monster. **The strongest item — horror runs on not knowing
where the monster is** — so it needs real drawbacks:

- **Can't move while viewing**, like a minigame — exposed while looking.
- **Dots update on a ping** every couple of seconds, not live.
- Maybe **static near the monster**.

Co-op role: hide in a spot with the tracker and call positions to the team.
**Cheapest to build:** every client already has every position (replicated
transforms), so it is a local screen — a drawn map plus dots placed from
world coordinates. No new networking.

### Noise machine

Set off, it makes noise for ~15 s and draws the monster, which **destroys
it on arrival** — it is a fake, the in-world reason it is one use. Can't be
picked up once set. Could tie into the monster's lore, like the music box
in *Bloodborne*.

- **Arm delay** (~3 s) or throwing, or it summons the monster to you.
- **Sight beats sound:** a player seen on the way gets chased instead.
- The natural **first test of the noise system** and an Investigate state
  ([[Monster AI]]).

### Potions

Timed stat boosts with drawbacks, durations varying for balance (like
Mario powerups). Examples:

- **Speed** — faster walk and sprint; much more noise from both.
- **Night vision** — everything brighter; controls inverted (A↔D, W↔S).
  Fits the silly tone, but inverted controls mid-chase may feel unfair —
  playtest. Alternative drawback: you glow, seen from farther away.

Needs a small **status effect system**, shared by every potion: the server
holds each player's effects and end times, replicated; speed applied by the
owner (who simulates movement), and the server's burst-speed check must
account for it; noise multipliers on the server; vision and inverted input
local to the owner; a HUD icon with a countdown. Decide **stacking** — a new
potion replacing the old is simplest.

### Across them

- **Three of five depend on noise** (sneakers, noise machine, speed potion).
  If these stay in, noise is no longer optional ([[Gameplay Loop]]).
- **Placement:** fixed spots, or randomized per round by the host (easy —
  the host spawns items anyway).
- **Captured players drop their item** (existing rule) — sneakers included.
- **Order when the time comes:** tracker (local only) → teleporter → potions
  (status effects) → sneakers, noise machine, speed potion (after noise).

## Open questions

- Does using an item consume it, or is use repeatable? (Per item — see the
  table above: some infinite, some once.)
- Do items have durability / battery? (A flashlight that dies is very
  on-theme, and very annoying — needs playtesting, not deciding now.)
- Can items be thrown, or only dropped at the player's feet?
