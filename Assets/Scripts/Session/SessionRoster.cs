using System;
using Unity.Collections;
using Unity.Netcode;

/// <summary>
/// One entry per connected player: which van seat they sit in, their name,
/// their skin. Server-written, replicated to everyone, so every screen shows
/// the same seating.
/// </summary>
public struct SeatEntry : INetworkSerializable, IEquatable<SeatEntry>
{
    public ulong ClientId;
    public int Seat;
    public FixedString32Bytes Name;
    public int Skin;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ClientId);
        serializer.SerializeValue(ref Seat);
        serializer.SerializeValue(ref Name);
        serializer.SerializeValue(ref Skin);
    }

    public bool Equals(SeatEntry other) =>
        ClientId == other.ClientId && Seat == other.Seat && Name.Equals(other.Name) && Skin == other.Skin;
}

/// <summary>
/// Who is in the session and where they sit. Spawned by SessionManager once
/// the van loads, with DestroyWithScene off, so it rides along into the
/// house — where the same entries will decide each player's skin.
///
/// Seats are handed out lowest-free-first, so a player who leaves opens
/// their seat for the next to join rather than everyone shuffling up.
/// </summary>
public class SessionRoster : NetworkBehaviour
{
    public static SessionRoster Instance { get; private set; }

    /// <summary>
    /// Fired on every client when the roster appears or changes. Static,
    /// because a view in the van can start before the roster has spawned on
    /// a joining client.
    /// </summary>
    public static event Action Changed;

    /// <summary>
    /// Fired on every client when the host leaves the van for the house, so
    /// each screen can pan into the dark — and its driving sound fade with it
    /// — before the house loads.
    /// </summary>
    public static event Action LeavingVan;

    private readonly NetworkList<SeatEntry> entries = new NetworkList<SeatEntry>();

    public int Count => entries.Count;

    public override void OnNetworkSpawn()
    {
        Instance = this;
        entries.OnListChanged += OnListChanged;
        Changed?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        entries.OnListChanged -= OnListChanged;
        if (Instance == this) Instance = null;
        Changed?.Invoke();
    }

    private void OnListChanged(NetworkListEvent<SeatEntry> change) => Changed?.Invoke();

    public bool TryGetSeat(int seat, out SeatEntry entry)
    {
        foreach (SeatEntry e in entries)
        {
            if (e.Seat == seat)
            {
                entry = e;
                return true;
            }
        }

        entry = default;
        return false;
    }

    public bool TryGetClient(ulong clientId, out SeatEntry entry)
    {
        foreach (SeatEntry e in entries)
        {
            if (e.ClientId == clientId)
            {
                entry = e;
                return true;
            }
        }

        entry = default;
        return false;
    }

    /// <summary>Server only. Seats a client in the lowest free seat. No-op if already seated or full.</summary>
    public void ServerAdd(ulong clientId, ConnectionPayload payload)
    {
        if (!IsServer || TryGetClient(clientId, out _)) return;

        int seat = LowestFreeSeat();
        if (seat < 0) return;

        var name = new FixedString32Bytes();
        name.CopyFromTruncated(payload.name);

        entries.Add(new SeatEntry { ClientId = clientId, Seat = seat, Name = name, Skin = payload.skin });
    }

    /// <summary>Server only. Tells every client the van is leaving.</summary>
    public void ServerLeaveVan()
    {
        if (IsServer) LeaveVanRpc();
    }

    [Rpc(SendTo.Everyone)]
    private void LeaveVanRpc() => LeavingVan?.Invoke();

    /// <summary>Server only. Frees a leaving client's seat.</summary>
    public void ServerRemove(ulong clientId)
    {
        if (!IsServer) return;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].ClientId == clientId)
            {
                entries.RemoveAt(i);
                return;
            }
        }
    }

    private int LowestFreeSeat()
    {
        for (int seat = 0; seat < SessionManager.MaxPlayers; seat++)
        {
            if (!TryGetSeat(seat, out _)) return seat;
        }
        return -1;
    }
}
