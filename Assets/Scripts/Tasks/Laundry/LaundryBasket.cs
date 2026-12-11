using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Carries several pieces of clothing at once. Held, E on a piece puts it in
/// the basket instead of picking it up; E on the LaundryWasher loads as many
/// as it still needs. Dropped, it keeps what is inside. See Docs/Tasks.md.
///
/// The pieces themselves are gone once inside — the basket holds a count,
/// shown by its sprite. Each fill level has its own sprite and slows the
/// holder by its own amount; the last level is the capacity.
///
/// Leave Ground Sprite and Held Sprite empty: the fill sprite is used both
/// on the floor and in hand.
/// </summary>
public class LaundryBasket : CarryableItem
{
    [Serializable]
    public class Load
    {
        public Sprite sprite;
        [Range(0f, 1f)] public float walkMultiplier = 1f;
        [Range(0f, 1f)] public float sprintMultiplier = 1f;
        public bool canSprint = true;
    }

    [Header("Basket")]
    [Tooltip("One entry per fill level: element 0 is empty, the last is " +
             "full. Its length sets the capacity (4 entries hold 3).")]
    [SerializeField] private Load[] loads =
    {
        new Load { walkMultiplier = 0.9f, sprintMultiplier = 0.9f },
        new Load { walkMultiplier = 0.8f, sprintMultiplier = 0.8f },
        new Load { walkMultiplier = 0.7f, sprintMultiplier = 0.7f },
        new Load { walkMultiplier = 0.6f, sprintMultiplier = 0.6f, canSprint = false },
    };

    private readonly NetworkVariable<int> count = new NetworkVariable<int>(0);

    public int Count => count.Value;
    public int Capacity => Mathf.Max(0, loads.Length - 1);
    public bool IsFull => count.Value >= Capacity;

    private Load Current =>
        loads.Length > 0 ? loads[Mathf.Clamp(count.Value, 0, loads.Length - 1)] : null;

    public override float WalkMultiplier => Current != null ? Current.walkMultiplier : 1f;
    public override float SprintMultiplier => Current != null ? Current.sprintMultiplier : 1f;
    public override bool AllowsSprint => Current == null || Current.canSprint;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        count.OnValueChanged += OnCountChanged;
        ShowFill();
    }

    public override void OnNetworkDespawn()
    {
        base.OnNetworkDespawn();
        count.OnValueChanged -= OnCountChanged;
    }

    /// <summary>Nothing to use it for but carrying.</summary>
    public override void Use(ulong clientId) { }

    /// <summary>Server only. One more piece in, if there is room.</summary>
    public bool ServerTryAdd()
    {
        if (!IsServer || IsFull) return false;
        count.Value++;
        return true;
    }

    /// <summary>Server only. Takes up to amount out; returns how many came out.</summary>
    public int ServerTake(int amount)
    {
        if (!IsServer) return 0;

        int taken = Mathf.Clamp(amount, 0, count.Value);
        count.Value -= taken;
        return taken;
    }

    private void OnCountChanged(int previous, int current) => ShowFill();

    // The base swaps ground and held sprites on pickup and drop; the fill
    // sprite wins either way.
    protected override void OnHeldStateChanged(bool held) => ShowFill();

    private void ShowFill()
    {
        if (ItemSprite == null || Current == null || Current.sprite == null) return;
        ItemSprite.sprite = Current.sprite;
    }
}
