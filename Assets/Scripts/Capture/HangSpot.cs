using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// One place on the CaptureTree a captured player hangs from. Its own
/// position is where they hang; the Rescue Point is where they stand once
/// freed. See Docs/Capture and Rescue.md.
///
/// A teammate presses E on it to free the player. For now the hanging
/// player can press E too, on a first capture — a placeholder for a real
/// struggle mechanic. When the timer runs out, they die.
///
/// Needs a NetworkObject and a trigger collider on an interactable layer,
/// like any other interactable. A child of the CaptureTree.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class HangSpot : Interactable
{
    [Tooltip("Where the freed player stands. Empty: just below this point.")]
    [SerializeField] private Transform rescuePoint;

    /// <summary>Every spawned spot, on every client.</summary>
    public static readonly List<HangSpot> All = new List<HangSpot>();

    private readonly NetworkVariable<ulong> occupant = new NetworkVariable<ulong>(ulong.MaxValue);

    private float diesAt;

    public ulong OccupantClientId => occupant.Value;
    public bool IsFree => occupant.Value == ulong.MaxValue;
    public Vector2 HangPosition => transform.position;
    public Vector2 RescuePosition => rescuePoint != null
        ? (Vector2)rescuePoint.position
        : (Vector2)transform.position + Vector2.down;

    /// <summary>The spot this client hangs from, or null.</summary>
    public static HangSpot OccupiedBy(ulong clientId)
    {
        foreach (HangSpot spot in All)
        {
            if (spot != null && spot.occupant.Value == clientId) return spot;
        }
        return null;
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (IsServer) NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        if (IsServer && NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    /// <summary>
    /// Someone is hanging here: anyone free can free them, and so can they
    /// themselves (placeholder). Nobody else sees a prompt.
    /// </summary>
    public override bool IsAvailableTo(ulong clientId)
    {
        PlayerState hanging = Occupant();
        if (hanging == null || hanging.CurrentLife != PlayerState.Life.Hanging) return false;
        if (clientId == occupant.Value) return true;

        PlayerState rescuer = PlayerState.ForClient(clientId);
        return rescuer != null && !rescuer.IsCaught && !rescuer.IsHiding;
    }

    public override void Interact(ulong clientId)
    {
        if (!IsServer || !IsAvailableTo(clientId)) return;

        PlayerState hanging = Occupant();
        Debug.Log(clientId == occupant.Value
            ? $"Player {clientId} freed themselves."
            : $"Player {clientId} freed player {occupant.Value}.");

        occupant.Value = ulong.MaxValue;
        float invincible = CaptureTree.Instance != null ? CaptureTree.Instance.InvincibleSeconds : 0f;
        hanging.ServerFree(RescuePosition, invincible);
    }

    /// <summary>
    /// Server only, from CaptureTree: held for a player on their way along
    /// the trail. No prompt until they hang.
    /// </summary>
    public void ServerReserve(PlayerState player)
    {
        if (IsServer) occupant.Value = player.OwnerClientId;
    }

    /// <summary>Server only, from CaptureTree.</summary>
    public void ServerHang(PlayerState player, float seconds)
    {
        if (!IsServer) return;
        occupant.Value = player.OwnerClientId;
        diesAt = Time.time + seconds;
        player.ServerHang(HangPosition);
    }

    /// <summary>Server only. The one hanging here dies; the spot is free.</summary>
    public void ServerDie()
    {
        if (!IsServer) return;

        PlayerState player = Occupant();
        occupant.Value = ulong.MaxValue;
        if (player == null) return;

        if (CaptureTree.Instance != null) CaptureTree.Instance.ServerKill(player);
        else player.ServerKill();
    }

    private void Update()
    {
        // Only once they hang: the timer has not started on the trail.
        if (!IsServer || IsFree) return;
        PlayerState player = Occupant();
        if (player != null && player.CurrentLife == PlayerState.Life.Hanging && Time.time >= diesAt) ServerDie();
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (occupant.Value == clientId) occupant.Value = ulong.MaxValue;
    }

    private PlayerState Occupant() =>
        IsFree ? null : PlayerState.ForClient(occupant.Value);

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.3f);
        Gizmos.DrawWireSphere(HangPosition, 0.25f);
        Gizmos.color = new Color(0.4f, 1f, 0.4f);
        Gizmos.DrawWireSphere(RescuePosition, 0.2f);
        Gizmos.DrawLine(HangPosition, RescuePosition);
    }
}
