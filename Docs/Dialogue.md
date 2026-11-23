# Dialogue

One dialogue box for every conversation: portrait, speaker name, text that
types itself out. **E** finishes a line still typing, then advances. Built
2026-10-17; first used for Mr. Magee's phone call on the character screen.

## Pieces

| Piece | What |
|---|---|
| `DialogueSpeaker` | asset per character — name, portrait, optional talking frame, optional voice blip |
| `DialogueSequence` | asset per conversation (or part) — a list of speaker + text lines, written in the Inspector |
| `DialogueBox` | the box itself; `Play(sequence)`, `Show`, `Hide` |
| `CharacterIntroDirector` | the character screen's phone call |

Typing pauses briefly after `, ; :` and longer after `. ! ?` for timing. The
text is revealed, not appended, so words never reflow as a line grows. With
a talking frame, the portrait's mouth flaps while typing.

## Mr. Magee's call (character screen)

```
scene loads — camera parked in the dark (CameraPan cued entry)
-> ringtone (Ring Count times) -> pick-up -> intro lines -> box closes
-> camera pans the screen in (from above: cued entry FromBelow)
... name and look ...
-> Continue -> screen fades out -> outro lines -> hang-up -> box closes
-> engine, pan, connect, van — unchanged
```

He is the players' boss and the founder of Oddjob Inc.; the call gives the
name and skin fields an in-world reason — he needs reminding.

- While he talks, Esc and the A/D skin keys are blocked, and the name field
  is not focused until the screen has appeared — otherwise E to advance types
  an "e" into it.
- A retried Continue after a failed connection skips the outro.
- The character screen fades out (**Screen** slot, 0.4 s) before the outro,
  so it is not sitting there while he talks, and comes back on a failed
  connection. The slot is a CanvasGroup on `Screen`, **not** the Canvas's:
  CameraPan resets that one to alpha 1 whenever it pans in Slide Ui mode.
- **The box lives on its own canvas.** The character screen's canvas is
  hidden until the camera pans in, and the box has to be visible before that.

## Later: scripted multiplayer messages

Sequences are assets so they can be referred to by **index** across the
network: the host sends "play sequence N" to everyone, never the text. Lines
spoken by players would carry a client id and resolve name and portrait
from the roster.
