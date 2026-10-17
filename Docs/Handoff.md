# Handoff

**Read this first in a new session.** Written 2026-10-17 at the end of a long
run of work (2026-09-26 → 2026-10-17). It says where everything stands and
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

Dialogue system, phone call, CameraPan cued entry and Slide Ui, character
scene changes, button animator controllers, a new network prefab list.
Suggested (Nick types git commands himself):

```
git status
git add -A
git commit -m "added dialogue system and mr magee phone call on character screen"
```

## Watch out

- **Two network prefab lists.** The NetworkManager now uses
  `Assets/Prefabs/DefaultNetworkPrefabs.asset`; the old
  `Assets/DefaultNetworkPrefabs.asset` is unused (its guid changed). NGO may
  auto-add new network prefabs to the *root* one — after adding a networked
  prefab, check it landed in the list the NetworkManager actually uses, or it
  will fail to spawn with "not registered". Worth consolidating to one.
- **Not explicitly confirmed:** UI button clicks and the flashlight click
  sound (built, wired, no confirmation yet).
- **Sink ducky has no clang clip** assigned.
- **VhsController is one object per scene**, not one persistent one
  ([[Shaders]] records this). Never add a second in a scene.
- The **Noise system** is designed ([[Noise]]) but not built. Several things
  carry `TODO` noise hooks: door bursts, the sink clang, panting.

## Next, in rough priority

From `## Next` in [[Progress Log]]:

1. **Noise system** — the monster cannot hear; tasks are not yet dangerous.
   The highest-value gameplay work left, and networking-heavy (server-side
   events feeding host-authoritative AI) — the project's actual point.
2. Free a task when its occupant disconnects (`ServerReleaseIfOccupiedBy`).
3. A way back to the menu from the van / house; host leaving ends it for all.
4. Door prefabs' Player Layers default to Everything (close-push hits the
   monster).
5. More minigames, more sounds, van art.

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
