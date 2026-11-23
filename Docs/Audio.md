# Audio

Sound effects, how they are made, and how they are wired. Started
2026-10-15. In game as of 2026-10-16: doors (open, close, burst), footsteps,
panting, flashlight click, UI clicks, menu ambience, van engine and drive.

## The mixer

`Assets/SFX/SpookyMixer.mixer`. Clips live beside it, e.g. `Assets/SFX/doors/`.

```
Master
├── SFX     Lowpass + SFX Reverb — the shared retro treatment
├── UI      dry: menus must stay crisp and readable
├── Music
└── Ambience  background loops (menu wind)
```

Every AudioSource's **Output** goes to one of these groups. Each group's
Volume is exposed as `MasterVolume`, `SFXVolume`, `UIVolume`, `MusicVolume`,
`AmbienceVolume`.

`AudioVolume` (on the persistent NetworkManager object) owns the 0–1
volumes: saved in PlayerPrefs, converted to decibels, applied at launch. A
settings menu calls `AudioVolume.Instance.Set(channel, value)`.

Gotcha: **`AudioMixer.SetFloat` in Awake is silently ignored.** Apply in
Start.

## The look: PS1-ish

Retro mostly comes from a low sample rate, a little grit, and a lot of
reverb. Done non-destructively so the source files stay clean:

- Per clip import: **Override Sample Rate 22050** (11025 for very PS1),
  **ADPCM** compression, Force To Mono, Decompress On Load.
- On the SFX group: **Lowpass** ~5–8 kHz and a gentle **SFX Reverb**.

One treatment in one place keeps sounds from mixed sources consistent.

**Never export 8-bit for anything quiet.** 8-bit WAV rounds everything below
about −46 dBFS into a constant quantization hiss. Measured on the pant
(2026-10-16): gaps at −46 dBFS in the 8-bit export against −63 dBFS in the
16-bit original, with breaths peaking at only −34 — the hiss was most of what
was audible between breaths. Export **16-bit PCM**; get the retro feel from
the Unity side (sample-rate override, SFX group Lowpass + Reverb). 8-bit grit
is only for loud, short UI blips, if at all.

Order in Audacity matters: **Noise Reduction before Normalize**, or the room
hiss is raised along with the sound.

## Rules

- **Sound is never networked.** Each client plays sounds in reaction to
  replicated state changing — a door's `isOpen` `OnValueChanged` plays the
  creak on every client. One-off events others must hear go client → server
  → RPC to others.
- **Audio is not [[Noise]].** A sound is what players hear; a noise event is
  a server-side signal the monster reacts to. One action often does both,
  tuned separately.
- Minigame sounds are **2D** (the stages sit far from the listener). World
  sounds are positional: Spatial Blend 1, **Linear Rolloff, Min Distance 10,
  Max Distance ~25**. The listener is on the camera at z −10, so even a sound
  right beside the player is 10 units away; with Unity's default rolloff that
  is nearly inaudible. Starting the fade at 10 makes "next to you" full volume.
- **Exactly one AudioListener per scene — on Main Camera.** Creating a camera
  adds one. The sink stage's camera kept its listener and every door went
  silent: Unity heard through a camera 500 units from the house, out of range
  of everything. No error is logged. Off-screen stage cameras get none.
- **Randomize pitch** ±5–10% on repeated sounds, or pick from 2–3 variants.
- Keep `CREDITS.md` from the first borrowed sound: source and license.
  CC0 is free; CC-BY needs credit; avoid NC.

## Making sounds

Sources: own recordings, jsfxr / ChipTone for blips, Kenney (CC0), Sonniss
GDC bundles, Freesound (check each license).

Recording: **iPhone Voice Memos**, Audio Quality **Lossless**, enhancement
off, Airplane Mode. 10–30 cm from the source, in a soft small room (a closet
of clothes). Several takes; a second of silence at each end.

Voice Memos `.m4a` needs converting for Audacity (or its FFmpeg library):

```
for f in *.m4a; do afconvert -f WAVE -d LEI16 "$f" "${f%.m4a}.wav"; done
```

In Audacity:

1. **Noise Reduction** — select a quiet stretch, *Get Noise Profile*, then
   select all and apply at 6–12 dB. Higher goes watery. It cannot fix echo.
2. High-pass ~80–100 Hz for rumble, if needed.
3. **Label each take** (select, Cmd+B), trimmed tight at the front — silence
   before a hit makes it feel late. Fade out the tail; Normalize to −1 dB.
4. **Export Multiple** by labels, WAV → `Assets/Audio/SFX/`.

## Persistent objects and their sources

The NetworkManager object carries three audio components, each needing its
own AudioSource because they route to different groups:

| Component | Group | Job |
|---|---|---|
| `UISounds` | UI | button clicks |
| `PersistentSfx` (child object) | SFX | one-shots that must survive a scene change |
| `AudioVolume` | — | the volume channels |

A sound triggered as its own scene unloads (a Continue or Host button) must
play from here, or the unload cuts it.

## Making a loop seamless

In Audacity: cut the first few seconds, paste them on a new track ending
exactly where the main track ends, select the overlap on both, **Crossfade
Tracks — Constant Power 1, direction Alternating Out / In** (not Automatic:
it guesses wrong on quiet material), Mix and Render, Normalize. Longer
crossfades (6–8 s) over a calm stretch hide the seam best. Keep separate
layers separate — two loops of different lengths repeat together far less
often than one mixed file.

## Ambience loops

`AmbienceLoop`: a looping AudioSource whose volume **follows
`CameraPan.Darkness`** — full at rest, silent once the camera has panned into
the dark. Scene changes happen on black, so the loop is already silent when
its scene unloads; no cut, no fade timing to keep in sync with the pan. It
rises with the camera on the way back. Long loops import as **Streaming,
Vorbis**.

Van: the **engine start** plays on the character screen's Continue through
`PersistentSfx` (persistent object, so the scene change does not cut it),
and the **driving loop** is an `AmbienceLoop` on the van camera's pan — it
rises in with the van and fades as every screen pans down to leave.

## Pattern for state-driven sounds

When two replicated values change in the same tick and the sound depends on
both (door: `isOpen` + `openedByBurst`; flashlight: `isOn` + holder), **wait
one frame in the `OnValueChanged` before choosing the sound.** A client gets
both changes in the same tick but in no guaranteed callback order.

## First sounds to add

- [ ] Sink ducky clang (slot exists)
- [x] Door open / close — `Door` plays a random clip from `openClips` /
      `closeClips` with ±8% pitch in `OnOpenChanged`, on every client
- [x] Door **burst** — `openedByBurst` replicates beside `isOpen`; clients
      wait a frame after the open so both have arrived, then pick
      `burstClips` (falls back to `openClips` if empty)
- [ ] Dish clink and smash
- [ ] UI clicks — `UISounds` on the persistent NetworkManager object hooks
      every Button in each scene as it loads (inactive ones too), plays
      through the UI group, 2D, local only. Keys that do a button's job
      (A/D cycling, Enter to submit) call `UISounds.Click()`. Built, not
      explicitly confirmed. Made in jsfxr, 16-bit.
- [x] Footsteps — `Footsteps` (was `PlayerFootsteps`; generalized
      2026-11-17 for anything implementing `IFootstepSource` — the monster
      too, its run being its chase) on the Player prefab. A step every
      **stride** of distance covered, on every client for every player it
      sees: movement is replicated, so the steps need no networking.
      Walk vs sprint is read from `PlayerAnimator.IsMoving` / `IsSprinting`
      so the sound matches the animation on screen. Random clip without
      immediate repeat, ±8% pitch, ±10% volume; your own steps at
      `ownVolume` (0.7). **Stride = speed ÷ footfalls per second** of the
      animation (defaults 1.25 walk, 1.6 sprint). Teleports make no steps.
      Moving is read from the replicated flag, not per-frame distance — a
      host's copy can move only on physics frames.
- [x] Panting — once on running dry, everyone nearby hears it, from a
      separate **Voice** source on the player (see [[Player]])
- [x] Menu ambience — wind + owl bed as two `AmbienceLoop`s
- [x] Van engine start (`PersistentSfx`) and driving loop (`AmbienceLoop`)
- [ ] Flashlight click — built, not yet explicitly confirmed. One click on pickup and on
      every Space toggle, from the replicated `isOn`; drop is silent.
