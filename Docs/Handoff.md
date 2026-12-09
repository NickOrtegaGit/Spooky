# Handoff

**Read this first in a new session.** Written 2026-10-17 at the end of a long
run of work (2026-09-26 → 2026-10-17); updated 2026-11-14 after the next
(monster animation and alert, dev skip, polish). It says where everything stands and
what to watch for; the detail lives in the pages it links.

Then read [[Progress Log]] (newest entries are at the bottom, above `## Next`)
and verify against the code — the docs have lagged the code before.

## Where things stand

**The full session flow works over the internet.** MainMenu → Character →
Van → House, host and join by Relay code, replicated van seats with names
and skins, refused late joins. Every scene change happens on black via camera
pans, so it reads as one continuous shot. [[Session Flow]]

**Character screen** opens with Mr. Magee — players' boss, founder of
Oddjob Inc. — phoning to ask your name and look. Reusable dialogue system
built for it. [[Dialogue]]

**Monster** patrols, stops on spotting you to play an **alert** (2.4 s —
the player's moment to react, and a chance to duck out of sight), then
chases. Animated in four directions: idle, walk, run. [[Monster AI]]

**Dev skip for playtesting:** Q in the menu or character screen hosts and
loads the van; Q in the van loads the house. [[Session Flow]]

**Two real minigames**: dish stack and the sink ducky (hook on a string,
pendulum physics, A/D). Both on off-screen physics stages filmed into 64×64
Point RenderTextures, sized by `IntegerScaleRawImage`. [[Tasks]]

**Audio**: mixer (Master → SFX / UI / Music / Ambience), volume channels,
doors (open / close / burst), footsteps, panting, flashlight click, UI
clicks, menu wind + owl ambience, van engine and driving loop. [[Audio]]

**Look**: darkness by distance (global light ~0, owner-only dim
`DarkVision`, warm bubble), VHS tape effect plus an always-on CRT layer
(toggle: *CRT Enabled* on the VHS material). [[Shaders]]

**UI**: menu canvases on Screen Space - Camera so they get the effect,
software cursor, custom button art with Animation transitions, title intro,
pixel-true sizing rules. [[UI]]

**Game title: Oddjob Inc.** The fiction: a company that does literally any
odd job, sent to a haunted house.

## Uncommitted when this was written

Everything since `5416057` (the dialogue commit): monster animation and
alert, DevSkip, the VHS clock, the cursor fix, the character fade, the van
code text, name input art, the `Footsteps` refactor, door open-leaf
blockers, the transport-failure handling, the house plan, and these docs. Suggested (Nick types git
commands himself):

```
git status
git add -A
git commit -m "added monster animations with alert state, dev skip, vhs and cursor fixes"
```

## Watch out

- **Two network prefab lists.** The NetworkManager now uses
  `Assets/Prefabs/DefaultNetworkPrefabs.asset`; the old
  `Assets/DefaultNetworkPrefabs.asset` is unused (its guid changed). NGO may
  auto-add new network prefabs to the *root* one — after adding a networked
  prefab, check it landed in the list the NetworkManager actually uses, or it
  will fail to spawn with "not registered". Worth consolidating to one.
- **Not explicitly confirmed:** UI button clicks and the flashlight click
  sound; and from 2026-11-10, the VHS carrying across cuts, the cursor
  flash fix, the character fade before the outro, the dev skip, and the van
  code scrolling in (all built and set up in the saved files).
- **The monster's alert and idle are the same clip** (`look_around`). Alert
  Duration on MonsterAI must cover whatever alert clip it plays, or only the
  first frame shows.
- **The monster's controller is `MonsterBase`** under
  `Monster.overrideController`. New monster states go in MonsterBase — an
  override cannot add states. The player's `P1.controller` is separate.
- **The Character Canvas is saved as World Space** (Plane Distance 100),
  while [[UI]] says every menu canvas is Screen Space - Camera. It works;
  unclear whether it is deliberate. Check before changing either.
- An old, **disabled UI `CodeText`** is still under the Van's Canvas; the
  live one is the world-space CodeText. Safe to delete.
- **Sink ducky has no clang clip** assigned.
- **VhsController is one object per scene**, not one persistent one
  ([[Shaders]] records this). Never add a second in a scene.
- The **Noise system** is designed ([[Noise]]) but not built. Several things
  carry `TODO` noise hooks: door bursts, the sink clang, panting.

## Next, in rough priority

From `## Next` in [[Progress Log]]:

**The house is planned (2026-11-17)** — nine rooms, one long loop, the
backyard as a capture spot — with capture-and-rescue and hiding spots
decided. See [[House Layout]] and [[Capture and Rescue]].

The house is blocked out and **A\* works** (2026-11-24) — see the latest
[[Progress Log]] entry.

1. **Hiding spots** — Nick is writing the rules and layout first. Then
   **capture → drag → rescue** — dragging is networking-heavy (the server takes over a player's position).
2. **Investigate state** (go to last seen), then the **Noise system** —
   tasks summon the monster. The Alert state is a ready pattern for Investigate: a timed, replicated state the animator reads.
3. Free a task when its occupant disconnects (`ServerReleaseIfOccupiedBy`);
   a way back to the menu from the van / house.
4. More minigames, more sounds, van art.

**Turn on Run In Background** (Player settings) if it is still off —
without it, switching windows kills the Relay session. **On campus Wi-Fi,
sessions drop anyway** — playtest on a phone hotspot ([[Networking]]).

[[Scope Plan]] is staged v1–v4; v1 and v2 are done. Do not jump to v3
(procedural house) without deciding to.

## Working conventions

- **Git: show commands, never run them** — Nick types them himself to build
  the habit. Read-only checks (status, log, diff) are fine to inspect state.
- **Docs are living documentation.** When something is verified working,
  add a Progress Log entry with a "Problems hit, and fixes" section, and
  update the relevant system page. Nick asks to "log everything" at the end
  of a piece of work.
- **Editor setup is Nick's.** Give it as a hierarchy diagram plus a slot →
  object table; he works through it step by step and sends screenshots.
- **Debug from the saved files.** Parsing `.unity` / `.prefab` YAML with a
  short Python script found most setup bugs in this run (wrong camera Z,
  0.0001 colliders, a duplicate AudioListener, a portrait slot holding the
  wrong sprite). Unsaved scene changes do not show — ask for a save first.
- **Unity only recompiles when focused.** If a new Inspector field is
  missing, the code has not compiled yet. A stale "compile errors" message
  can be checked by compiling with Unity's Roslyn and the `.rsp` in
  `Library/Bee/artifacts/*/Assembly-CSharp.rsp`.
- Play-mode Inspector changes are lost on stop; material changes are not.

## Gotchas that recurred

| Symptom | Cause |
|---|---|
| UI over the cursor / not getting the VHS effect | Canvas on Overlay — use Screen Space - Camera |
| Lumpy, uneven pixels | Non-integer scale; use whole multiples (3× ≈ the world art) |
| RenderTexture black | Camera at the sprites' Z (inside the near clip plane) |
| Contacts never fire | Trigger vs trigger, or a 0.0001 collider |
| Positional sounds silent | Two AudioListeners; or default rolloff with the camera 10 units back |
| Hiss in quiet sounds | 8-bit export — always 16-bit |
| A sound cut off by a scene change | Play it from the persistent object (`PersistentSfx`, `UISounds`) |
| Animation delays | Has Exit Time on a transition |
| Light does nothing to sprites | `Light` instead of `Light 2D` |
| Animation stuck on its first frame | Any State transition with Can Transition To Self on; or code leaves the state before frame 2 (Alert Duration) |
| Something restarts at every scene cut | Unity's `_Time` / `timeSinceLevelLoad` resets on load — use your own clock |
| System cursor flashes between scenes | Anything setting `Cursor.visible = true` — `SoftwareCursor` owns it |
| A sprite's Order in Layer "ignored" | Code sets it at runtime (the flashlight does) |
