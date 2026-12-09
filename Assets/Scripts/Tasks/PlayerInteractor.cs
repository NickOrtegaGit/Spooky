using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Owner-side detection of the nearest interactable, plus the interact input.
/// The actual effect happens on the server.
/// </summary>
public class PlayerInteractor : NetworkBehaviour
{
    [SerializeField] private float interactRange = 1.5f;
    [SerializeField] private LayerMask interactableLayers;

    [Tooltip("How far past interactRange the sweep looks, so objects that grant " +
             "themselves extra reach are still found. Must be at least the " +
             "largest Extra Interact Range in the scene.")]
    [SerializeField] private float maxExtraInteractRange = 3f;

    private Interactable current;
    private PlayerState state;
    private PlayerMovement movement;
    private InteractPrompt prompt;

    public Interactable Current => current;

    private void Awake()
    {
        state = GetComponent<PlayerState>();
        movement = GetComponent<PlayerMovement>();
        prompt = GetComponentInChildren<InteractPrompt>(true);
    }

    private void Update()
    {
        if (!IsOwner) return;

        bool busy = MinigameRunner.Instance != null && MinigameRunner.Instance.IsBusy;

        // Hanging, the one thing to use is the way down (placeholder
        // self-free); otherwise a captured or dead player uses nothing.
        bool hanging = state != null && state.CurrentLife == PlayerState.Life.Hanging;
        if ((state != null && state.IsCaught && !hanging) || busy)
        {
            SetCurrent(null);
            if (prompt != null) prompt.SetInRange(false);
            return;
        }

        // Hiding, the only thing to use is the way out.
        bool hiding = state != null && state.IsHiding;
        SetCurrent(hiding ? OwnHidingSpot() : hanging ? OwnHangSpot() : FindNearest());

        if (prompt != null) prompt.SetInRange(current != null);

        if (!hiding && !hanging) TryBurstDoor();

        if (current != null && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            InteractServerRpc(current.NetworkObjectId);
            if (prompt != null) prompt.SuppressAfterInteract();
        }
    }

    /// <summary>
    /// Owner side. A player at full sprint opens a closed door by reaching it,
    /// so fleeing down a corridor is not interrupted by a doorway. The server
    /// re-checks the speed, so a client cannot claim to be sprinting.
    /// </summary>
    private void TryBurstDoor()
    {
        if (current is not Door door || door.IsOpen) return;
        if (movement == null || !movement.IsAtBurstSpeed(door.BurstSpeedFraction)) return;

        BurstDoorServerRpc(door.NetworkObjectId);
    }

    [Rpc(SendTo.Server)]
    private void BurstDoorServerRpc(ulong doorId, RpcParams rpcParams = default)
    {
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(doorId, out var netObj)) return;

        var door = netObj.GetComponent<Door>();
        if (door == null) return;

        float distance = DistanceTo(door);
        if (distance > (interactRange + door.ExtraInteractRange) * 1.5f) return;

        // Never trust the client's claim that it is running fast enough — the
        // server owns the rigidbody and can just look.
        if (movement == null || !movement.IsAtBurstSpeed(door.BurstSpeedFraction)) return;

        door.ServerTryBurstOpen(rpcParams.Receive.SenderClientId);
    }

    /// <summary>The spot this player is in, once it can be left; null mid-animation.</summary>
    private Interactable OwnHidingSpot()
    {
        HidingSpot spot = HidingSpot.OccupiedBy(OwnerClientId);
        return spot != null && spot.IsAvailableTo(OwnerClientId) ? spot : null;
    }

    /// <summary>The spot this player hangs from, if they may free themselves.</summary>
    private Interactable OwnHangSpot()
    {
        HangSpot spot = HangSpot.OccupiedBy(OwnerClientId);
        return spot != null && spot.IsAvailableTo(OwnerClientId) ? spot : null;
    }

    private Interactable FindNearest()
    {
        // Sweep wide enough to find objects that extend their own reach; each
        // one is then range-checked against its own allowance below.
        Collider2D[] hits = Physics2D.OverlapCircleAll(
            transform.position, interactRange + maxExtraInteractRange, interactableLayers);

        Interactable nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (var hit in hits)
        {
            var interactable = hit.GetComponent<Interactable>();
            if (interactable == null || !interactable.IsAvailableTo(OwnerClientId)) continue;

            float distance = DistanceTo(interactable);

            // An object may reach further than the player's base range.
            if (distance > interactRange + interactable.ExtraInteractRange) continue;
            if (distance >= nearestDistance) continue;

            nearest = interactable;
            nearestDistance = distance;
        }

        return nearest;
    }

    /// <summary>
    /// Measures to the interactable's collider bounds, not its transform. A
    /// sprite that pivots somewhere other than its middle — a door hinged at
    /// its bottom edge — puts transform.position outside the thing the player
    /// is standing at, so the server would reject an interaction the client
    /// showed a prompt for.
    /// </summary>
    private float DistanceTo(Interactable interactable)
    {
        var interactableCollider = interactable.GetComponent<Collider2D>();

        Vector2 point = interactableCollider != null
            ? interactableCollider.bounds.ClosestPoint(transform.position)
            : (Vector2)interactable.transform.position;

        return Vector2.Distance(transform.position, point);
    }

    private void SetCurrent(Interactable next)
    {
        if (current == next) return;

        if (current != null) current.SetHighlighted(false);
        current = next;
        if (current != null) current.SetHighlighted(true);
    }

    [Rpc(SendTo.Server)]
    private void InteractServerRpc(ulong interactableId, RpcParams rpcParams = default)
    {
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(interactableId, out var netObj)) return;

        var interactable = netObj.GetComponent<Interactable>();
        if (interactable == null) return;

        // Server re-checks range: never trust the client's claim that it is
        // close. The object's own allowance is included, or a door that grants
        // itself extra reach would prompt on the client and be refused here.
        // Getting out of a hiding spot, or down from the tree, skips the
        // range check: the player is where the spot put them.
        ulong sender = rpcParams.Receive.SenderClientId;
        bool leavingSpot = interactable is HidingSpot spot && spot.OccupantClientId == sender
                        || interactable is HangSpot hang && hang.OccupantClientId == sender;

        float distance = DistanceTo(interactable);
        if (!leavingSpot && distance > (interactRange + interactable.ExtraInteractRange) * 1.5f) return;

        interactable.Interact(rpcParams.Receive.SenderClientId);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, interactRange);
    }
}
