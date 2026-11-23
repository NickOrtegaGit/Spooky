# Gameplay Loop

The shape of a full round, start to finish. Most of this is **not built** —
see [[Scope Plan]] for what lands when.

## The round

1. Players enter the house through a **grand entrance doorway**
2. The entrance **locks behind them**
3. Each player has a **to-do list** shown on a HUD
4. Players split up (or stay together) to find and complete tasks
5. A **time limit** pressures them (added later)
6. The **monster** patrols; noise from tasks draws it
7. When **all tasks are done**, the entrance unlocks
8. Players **escape through the entrance** — that is the win

Lose condition: **everyone captured.** A caught player is dragged to the
backyard and can be rescued by teammates before a timer runs out — see
[[Capture and Rescue]] (planned 2026-11-17).

## Finding tasks — deliberately not marked

Tasks are described, not waypointed. The list says *what* to do; the player
works out *where*.

> "Cook something" -> go find the kitchen, look for the stove

This is the exploration mechanic. Marking tasks on a map would delete it.

Implication for [[House Layout]]: **rooms must be legible as rooms.** A
kitchen has to read as a kitchen from its props alone. Procedural generation
in v3 has to preserve that — random rooms full of random furniture would
break the core loop.

## Interaction

- Walk near an interactable -> **popup above the player's head**
- The object **highlights** — white outline animation, or flash the whole
  sprite white. See [[Shaders]].
- Press the interact key to begin

## Tasks are minigames, not progress bars

The point: tasks are **time-consuming nonsense**. Comedy from tedium, tension
from being vulnerable while doing them.

Example — **the typewriter**: a letter is already written on screen and the
player types it out. **One spelling mistake and you start over**, because it
is a typewriter and you cannot backspace. Silly, infuriating, perfect.

Design rules this implies:

- A task takes long enough that the monster arriving is a real threat
- The player is **committed** while doing it — that is the vulnerability
- Failure costs time, not the run
- Each task is its own little game, not a reskinned timer

## Noise draws the monster

Doing a task makes noise. The monster is drawn toward it.

This is what makes the loop tense rather than parallel: you are not just
avoiding the monster while doing tasks, **the tasks are what summon it.**
Speed becomes a real tradeoff against safety.

**Leaning yes (2026-11-17):** three planned items depend on noise
(sneakers, the noise machine, the speed potion — [[Items]]). Formally still
**not decided whether noise is used at all.** It is one option for coupling
the monster to the task loop, not a commitment. See [[Monster AI]].

## Escaping a chase

Players need ways to break line of sight or slow the monster:

- **Closing / opening doors** — block the path, buy seconds (built)
- **The alert pause** — the monster stops on spotting you (built)
- **One long loop** through the ground floor ([[House Layout]]) — a chase
  can end without a capture, but not by running tight circles
- **Hiding spots** — Outlast-style, sparse, mostly in dead ends; seen going
  in means pulled out ([[Capture and Rescue]], planned)

## What this needs, roughly in order

- [ ] Interactable object base + proximity popup ([[Tasks]])
- [ ] One real minigame — the typewriter is the reference
- [ ] HUD to-do list, networked so everyone sees shared progress
- [ ] Multiple rooms that read as their function ([[House Layout]]) —
      layout planned 2026-11-17
- [ ] A\* pathfinding, so the monster can follow through the house
- [ ] Hiding spots ([[Capture and Rescue]])
- [ ] Capture → drag to the backyard → rescue ([[Capture and Rescue]])
- [ ] Noise emission from tasks, monster attraction ([[Monster AI]])
- [ ] Locked entrance that unlocks on completion
- [ ] Time limit
- [ ] Doors that open/close, for chase counterplay
