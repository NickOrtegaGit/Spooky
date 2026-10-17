# UI

How on-screen UI is built so it matches the pixel art and sits under the
VHS / CRT effect. Started 2026-10-17.

## Canvases

**Every menu canvas is Screen Space - Camera** — MainMenu, Character, Van.
Render Camera = the scene's Main Camera, **Plane Distance 5, Order 100**.

- An **Overlay** canvas draws after the camera: past the VHS / CRT pass, and
  on top of the software cursor whatever its sorting order. Camera mode is
  rendered by the camera, so it gets the effect and the cursor stays above.
- A Camera-mode canvas is attached to the screen, so it **cannot scroll with
  the world** during a pan — CameraPan hides it and fades it in once the
  camera arrives. To have UI descend with the scene instead, it would need
  World Space (scale 0.0625 = 1 canvas unit per art pixel) — or, simpler,
  CameraPan's **Slide Ui**: a full-screen child of the canvas that it keeps
  at the same on-screen offset as the world, so the UI scrolls in and out
  with the scene instead of fading. **The character screen uses this**
  (2026-10-17): its UI arrives with the character after Mr. Magee's intro.
- Minigame panels stay Overlay: they need to read cleanly over the house.
- Tube curvature bends the picture, not click positions — fine near the
  centre, a few pixels off near corners. Keep buttons central or hit areas
  generous.

## Pixel sizing

Size UI art at a **whole-number multiple of its pixels**, or the Canvas
Scaler's arbitrary factor makes some pixels wider than others.

- **3× matches the world art** (~3.4 screen px per art px at 1080p). A
  96 × 48 button is **288 × 144**.
- Raw images of RenderTextures use `IntegerScaleRawImage` (see [[Tasks]]).
- Keep every state of a button (normal, highlight, each click frame) on the
  same canvas with the button in the same place, or it jumps between states.
- Transparent margins in a button sprite are clickable — a generous hit
  area, but keep neighbours far enough apart.

## Buttons with custom art

Button **Transition → Animation**, *Auto Generate Animation*, then fill the
clips in the Animation window:

- **Normal** and **Selected** — the normal sprite, one frame
- **Highlighted** — the highlight sprite, one frame
- **Pressed** — the click animation; untick Loop Time if it repeats

**Build clips by dragging sprites onto the timeline with the button
selected.** The Aseprite importer's clips animate a SpriteRenderer; a button
is an Image, so they do nothing on it.

**Navigation → None**, or a clicked button stays "Selected" and keeps its
highlight until something else is clicked.

The click sound needs nothing — `UISounds` hooks every Button (see [[Audio]]).
Keys that cycle the character arrows do not press the button, so they do not
play its animation.

## The cursor

`SoftwareCursor` on the persistent NetworkManager object draws the cursor as
a sprite in game, on its own Camera-mode canvas (Plane Distance 1, Order
1000) re-attached to each scene's main camera. A hardware cursor is drawn by
the OS over the finished frame and can never get the VHS effect.

- Hidden while CursorControl locks the cursor for play; Esc brings it back.
- Sized at whole screen pixels per art pixel (`artRows` 320). Raising
  `artRows` shrinks it in whole steps but makes its pixels finer than the
  world's — redraw smaller instead where possible. A 12–16 px canvas suits a
  ~29 px character.
- The **hotspot** is a single point, set in art pixels from the sprite's
  top-left. Bigger click areas come from the buttons (Raycast Padding), not
  the cursor.
- Can trail the hand by a frame; unnoticeable in menus.

## Main menu intro

`MainMenuIntro`: a beat of empty sky, the title fades in, then Host and Join
(in a `MenuButtons` CanvasGroup) a moment later — not clickable until shown.
On a return from the character screen it waits for the camera's rise. The
title is a **world sprite** in the sky, not UI: it shares the art's pixel
grid, gets the VHS / CRT look, and sinks with the sky on the pan down.
