# Scope Plan

Build in this order. Do not skip ahead.

## v1 — local multiplayer (current)

- 1-2 hand-built (non-procedural) house layouts — the first is planned:
  nine rooms, one long loop, a backyard capture spot ([[House Layout]])
- Monster: patrol → alert → chase (built); A\* through the house; carry a
  caught player to the backyard ([[Capture and Rescue]])
- Hiding spots, and capture → rescue as the lose condition
- Small fixed task list
- Tested with 2 local clients (same PC/LAN), no internet-facing networking

Status: see [[Progress Log]]

## v2 — internet play (Relay verified)

**Working and tested across two machines on different networks
(2026-09-13).** Host gets a join code, clients connect with it, no port
forwarding. See [[Networking]].

Menu and lobby **done** (2026-09-26 onward): MainMenu → Character → Van →
House, with replicated van seats. See [[Session Flow]]. The Unity **Lobby
service** is not needed — players join by code and NGO replicates the seats;
it only matters if public matchmaking is ever wanted.

Only affects *how players connect*, not how gameplay runs once connected —
which is why it is safe to defer. See [[Architecture]].

## v3 — procedural house

Procedural house generation, deterministic across clients.

Host generates from a seed and either shares the seed or the generated
layout data. Layouts **cannot** independently generate per-client or they
will diverge. See [[House Layout]].

## v4 — browser (stretch)

WebGL hosting via itch.io so players start/join from a website without
downloading a build.
