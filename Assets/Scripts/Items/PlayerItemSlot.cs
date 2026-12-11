using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The player's single item slot. One item at a time; picking up a new one
/// drops the old.
/// </summary>
public class PlayerItemSlot : NetworkBehaviour
{
    [SerializeField] private float dropDistance = 0.6f;

    private CarryableItem held;
    private PlayerState state;

    public CarryableItem Held => held;
    public bool HasItem => held != null;

    /// <summary>
    /// The held item on any client. Held is server only; elsewhere the item
    /// is found where it rides — a child of this player.
    /// </summary>
    public CarryableItem HeldOnAnyClient
    {
        get
        {
            if (IsServer) return held;
            CarryableItem item = GetComponentInChildren<CarryableItem>();
            return item != null && item.HolderClientId == OwnerClientId ? item : null;
        }
    }

    /// <summary>What this client holds, if it is a T. Works on any client.</summary>
    public static T HeldBy<T>(ulong clientId) where T : CarryableItem
    {
        PlayerState player = PlayerState.ForClient(clientId);
        PlayerItemSlot slot = player != null ? player.GetComponent<PlayerItemSlot>() : null;
        return slot != null ? slot.HeldOnAnyClient as T : null;
    }

    private void Awake()
    {
        state = GetComponent<PlayerState>();
    }

    private void Update()
    {
        if (!IsOwner) return;
        if (state != null && (state.IsCaught || state.IsHiding)) return;
        if (MinigameRunner.Instance != null && MinigameRunner.Instance.IsBusy) return;

        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.qKey.wasPressedThisFrame) DropServerRpc();
        if (keyboard.spaceKey.wasPressedThisFrame) UseServerRpc();
    }

    /// <summary>Server only. Swaps in a new item, dropping whatever is held.</summary>
    public void ServerPickUp(CarryableItem item)
    {
        if (!IsServer || item == null) return;

        // Swap is one server-side operation so no frame can observe an
        // in-between state where the player holds nothing.
        if (held != null) DropHeld();

        held = item;
        item.ServerSetHolder(OwnerClientId);
    }

    /// <summary>
    /// Server only. Takes the held item out of their hands without dropping
    /// it — for a task that consumes it. Null if they hold nothing.
    /// </summary>
    public CarryableItem ServerTakeHeld()
    {
        if (!IsServer) return null;

        CarryableItem taken = held;
        held = null;
        return taken;
    }

    /// <summary>Server only. Called when the player is caught.</summary>
    public void ServerDropAll()
    {
        if (!IsServer) return;
        DropHeld();
    }

    /// <summary>
    /// Server only. Drops what they hold right where they stand — on the way
    /// into a hiding spot, so it does not land inside the furniture they are
    /// facing. It stays outside, where a teammate can see it.
    /// </summary>
    public void ServerDropAtFeet()
    {
        if (!IsServer) return;
        DropHeld(FloorPoint(transform.position));
    }

    private void DropHeld() => DropHeld(DropPoint());

    private void DropHeld(Vector3 position)
    {
        if (held == null) return;

        held.ServerDrop(position);
        held = null;
    }

    // Where a drop tries to land, in order: below the player, then left,
    // then right, and above only as a last resort. A step away, so it does
    // not land underfoot and immediately re-prompt.
    private static readonly Vector2[] DropDirections =
        { Vector2.down, Vector2.left, Vector2.right, Vector2.up };

    /// <summary>
    /// The first open floor a step away in DropDirections order; failing all
    /// four, the open floor nearest the player. Open floor is the monster's
    /// NavGrid: floor with no wall on it, so a drop never lands in a wall or
    /// off the house, where no one could reach it.
    /// </summary>
    private Vector3 DropPoint()
    {
        NavGrid grid = NavGrid.Instance;
        if (grid == null) return transform.position + (Vector3)(DropDirections[0] * dropDistance);

        foreach (Vector2 direction in DropDirections)
        {
            Vector3 point = transform.position + (Vector3)(direction * dropDistance);
            if (grid.IsWalkable((Vector2)point)) return point;
        }

        return FloorPoint(transform.position);
    }

    /// <summary>The point if it is open floor, else the middle of the nearest open floor cell.</summary>
    private Vector3 FloorPoint(Vector3 wanted)
    {
        NavGrid grid = NavGrid.Instance;
        if (grid == null || grid.IsWalkable((Vector2)wanted)) return wanted;

        return grid.TryNearestWalkableCell(wanted, out Vector3Int cell)
            ? (Vector3)grid.CenterOfCell(cell)
            : wanted;
    }

    [Rpc(SendTo.Server)]
    private void DropServerRpc()
    {
        DropHeld();
    }

    [Rpc(SendTo.Server)]
    private void UseServerRpc()
    {
        if (held == null) return;
        held.Use(OwnerClientId);
    }
}
