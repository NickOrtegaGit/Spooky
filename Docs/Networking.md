# Networking

Model: **listen-server**. One player's instance is host (server + client).
See [[Architecture]].

## Current setup (v1)

- `NetworkManager` GameObject carries `NetworkManager` + `UnityTransport`
- Transport: `127.0.0.1:7777` — localhost only, correct for local testing
- `NetworkHUD.cs` — throwaway OnGUI Host/Client/Server buttons, replaced by
  a real menu in v2

## Testing two clients locally

Unity can only Play one instance, so: **standalone build = host, Editor =
client**.

1. Quit any running build (see gotcha below)
2. Build to a path **outside** the project folder
3. Launch build -> Host
4. Unity -> Play -> Client

## Gotcha: port already in use

`[Netcode] Host is shutting down due to network transport start failure of
UnityTransport!` almost always means a previous build instance is still
running and holding the port.

```bash
lsof -nP -iUDP:7777
```

Always fully quit the build before rebuilding or restarting a host.

## v2 — Relay (built)

`Assets/Scripts/Networking/RelayConnectionManager.cs`

Host creates a Relay allocation and gets a 6-character join code; clients
join with that code. No port forwarding, works across the internet.

Flow: `UnityServices.InitializeAsync()` -> `SignInAnonymouslyAsync()` ->
`CreateAllocationAsync(maxPlayers - 1)` -> `GetJoinCodeAsync()` ->
`SetRelayServerData()` -> `StartHost()`.

### WebSocket-ready from the start

```csharp
#if UNITY_WEBGL && !UNITY_EDITOR
    const string ConnectionType = "wss";   // browsers cannot do raw UDP
#else
    const string ConnectionType = "dtls";  // encrypted UDP, lower latency
#endif
```

A WebGL page served over HTTPS is **not allowed** to open an insecure
connection, so `wss` is mandatory for v4, not optional. Building this in now
means the browser target needs no connection-layer rework.

### Package gotchas (Unity 6)

- The standalone `com.unity.services.relay` / `com.unity.services.lobby`
  packages are **deprecated**. Use `com.unity.services.multiplayer` — having
  both installed is a hard conflict.
- The unified package defines its own `Allocation` types, so
  `new RelayServerData(allocation, type)` does **not** compile. Use the
  extension method: `allocation.ToRelayServerData(connectionType)`.
- `CreateAllocationAsync(maxPlayers - 1)` — the host does not consume a
  Relay connection slot.
- Relay and Lobby must be **enabled in the Unity Cloud dashboard**, or calls
  fail at runtime with an authorization error.

### Still to do

- ~~A real menu~~ — replaced by MainMenu / Character / Van, see
  [[Session Flow]]. `RelayHUD` is deleted.
- The Lobby *service* is not needed for the van: players join by code, and
  the van's seats are replicated by NGO itself. Lobby only matters if public
  matchmaking is ever wanted.
- ~~Test across two machines~~ — **done 2026-09-13, worked first try.**
  Two Macs on different networks, connected by join code, no port forwarding.

## Gotcha: Run In Background, and transport failures

With **Run In Background** off (Player settings), Unity freezes whenever its
window is not focused — clicking over to Aseprite, the browser, a terminal.
Frozen, it stops the traffic that keeps the Relay connection alive; Relay
drops it, and on refocus the log shows `Failed to establish connection with
the Relay server` then `Transport failure!`. NGO shuts the session down.
Found 2026-11-17: ten of these in one day's log, each one "the game randomly
broke" — cursor freed, controls dead.

- **Run In Background must be on** for an online game: a host that pauses
  when tabbed out freezes everyone.
- `SessionManager` handles `NetworkManager.OnTransportFailure` by returning
  to the menu with a message, so a connection that drops for any other
  reason (Wi-Fi, sleep, a long hitch) lands somewhere sensible.

### Campus Wi-Fi drops Relay too (2026-11-18)

With Run In Background on, sessions on **UCF campus Wi-Fi** still dropped
with the same `Failed to establish connection with the Relay server` while
the game was running. On a **phone hotspot it never happened**, so it is the
network — campus networks block, throttle, or time out game traffic and
long-lived connections. Not a key issue: players at home are unaffected.
Backburnered.

- `RelayConnectionManager` has **Use Web Sockets** (default on): `wss` over
  TCP 443 instead of `dtls` over UDP. It did not demonstrably fix campus
  drops; untick it for slightly lower latency once campus testing is not a
  concern. WebGL always uses `wss`.
- The drop is logged with protocol and session length —
  `[Relay] Hosting — code X (wss)` and `…lost (wss, 412s after connecting)` —
  so a pattern (same length every time = a network time limit) shows up.
- The real fix, if it ever matters: **reconnect** — a new allocation and
  rejoin, which NGO does not do on its own. Substantial work.
- **Playtest on a hotspot** when on campus.
