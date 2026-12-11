using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The laundry fetch quest: bring Required Count pieces of clothing
/// (ClothingItem) from around the house and load them, one per trip. The
/// last one starts the wash; when it ends, the task is complete. A held
/// LaundryBasket loads as many as it still needs in one go; the rest stay in
/// the basket. See Docs/Tasks.md.
///
///   E holding clothing   the piece is gone, the door opens and shuts  Loading
///   then                 the door closing                             Closing
///   last piece in        the drum turns for Wash Seconds              Washing
///   then                 the task is done                             Done
///
/// Anyone can load it; the host counts. Another load while the door is
/// still open just keeps it open. The prompt only shows to a player
/// holding clothing or a basket with some in, and not while the door is
/// closing.
///
/// Animator bools, each optional: **Open** (Loading), **Washing**, **Done**.
/// Wire closed → opening (Open) → opened (exit time) → closing (!Open) →
/// closed (exit time); closed → washing (Washing) → closed (!Washing); and
/// Done to whichever end state you want. Set each Seconds field to its
/// clip's length.
/// </summary>
public class LaundryWasher : TaskObject
{
    public enum Phase : byte { Idle, Loading, Closing, Washing, Done }

    private static readonly int OpenHash = Animator.StringToHash("Open");
    private static readonly int WashingHash = Animator.StringToHash("Washing");
    private static readonly int DoneHash = Animator.StringToHash("Done");

    [Header("Laundry")]
    [Tooltip("Pieces of clothing to load before it washes.")]
    [SerializeField, Min(1)] private int requiredCount = 5;

    [Tooltip("How long the wash runs before the task is complete.")]
    [SerializeField, Min(0f)] private float washSeconds = 6f;

    [Header("Timing — match the clips")]
    [Tooltip("The opening clip plus how long the door stays open.")]
    [SerializeField, Min(0f)] private float openSeconds = 0.8f;

    [Tooltip("The closing clip.")]
    [SerializeField, Min(0f)] private float closeSeconds = 0.3f;

    [Tooltip("Optional. Found on this object or a child if left empty.")]
    [SerializeField] private Animator animator;

    private readonly NetworkVariable<Phase> phase = new NetworkVariable<Phase>(Phase.Idle);
    private readonly NetworkVariable<int> loaded = new NetworkVariable<int>(0);

    private float phaseEndsAt;
    private bool hasOpen, hasWashing, hasDone;
    private bool parametersChecked;

    public Phase CurrentPhase => phase.Value;
    public int Loaded => loaded.Value;
    public int RequiredCount => requiredCount;

    protected override void Awake()
    {
        base.Awake();
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        loaded.OnValueChanged += OnLoadedChanged;
    }

    public override void OnNetworkDespawn()
    {
        base.OnNetworkDespawn();
        loaded.OnValueChanged -= OnLoadedChanged;
    }

    // Progress shows in the console until there is a task list to show it in.
    private void OnLoadedChanged(int previous, int current)
    {
        Debug.Log($"Laundry: {current}/{requiredCount} loaded.", this);
    }

    /// <summary>Only to a player holding clothing, while the door can take it.</summary>
    public override bool IsAvailableTo(ulong clientId)
    {
        if (IsComplete) return false;
        if (phase.Value != Phase.Idle && phase.Value != Phase.Loading) return false;

        if (PlayerItemSlot.HeldBy<ClothingItem>(clientId) != null) return true;
        LaundryBasket basket = PlayerItemSlot.HeldBy<LaundryBasket>(clientId);
        return basket != null && basket.Count > 0;
    }

    public override void Interact(ulong clientId)
    {
        if (!IsServer || IsComplete) return;
        if (phase.Value != Phase.Idle && phase.Value != Phase.Loading) return;
        if (loaded.Value >= requiredCount) return;

        PlayerState player = PlayerState.ForClient(clientId);
        PlayerItemSlot slot = player != null ? player.GetComponent<PlayerItemSlot>() : null;
        if (slot == null) return;

        if (slot.Held is LaundryBasket basket)
        {
            // Only what the drum still needs; the rest stay in the basket.
            int taken = basket.ServerTake(requiredCount - loaded.Value);
            if (taken == 0) return;
            loaded.Value += taken;
        }
        else if (slot.Held is ClothingItem)
        {
            // Into the drum: out of their hands and out of the game.
            CarryableItem piece = slot.ServerTakeHeld();
            piece.ServerDrop(transform.position);
            piece.NetworkObject.Despawn(true);
            loaded.Value++;
        }
        else
        {
            return;
        }

        SetPhase(Phase.Loading, openSeconds);
    }

    private void SetPhase(Phase next, float seconds)
    {
        phase.Value = next;
        phaseEndsAt = Time.time + seconds;
    }

    private void Update()
    {
        if (IsServer) ServerAdvance();
        Present();
    }

    private void ServerAdvance()
    {
        if (Time.time < phaseEndsAt) return;

        switch (phase.Value)
        {
            case Phase.Loading:
                SetPhase(Phase.Closing, closeSeconds);
                break;
            case Phase.Closing:
                if (loaded.Value >= requiredCount)
                {
                    Debug.Log("Laundry: washing.", this);
                    SetPhase(Phase.Washing, washSeconds);
                }
                else
                {
                    SetPhase(Phase.Idle, 0f);
                }
                break;
            case Phase.Washing:
                SetPhase(Phase.Done, 0f);
                Debug.Log("Laundry: done — task complete.", this);
                ServerComplete();
                break;
        }
    }

    /// <summary>Every client plays the door and drum from the phase.</summary>
    private void Present()
    {
        if (animator == null) return;

        // Its parameter list reads empty until the Animator is initialized.
        if (!parametersChecked && animator.isInitialized)
        {
            parametersChecked = true;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.nameHash == OpenHash) hasOpen = true;
                if (parameter.nameHash == WashingHash) hasWashing = true;
                if (parameter.nameHash == DoneHash) hasDone = true;
            }
        }

        if (hasOpen) animator.SetBool(OpenHash, phase.Value == Phase.Loading);
        if (hasWashing) animator.SetBool(WashingHash, phase.Value == Phase.Washing);
        if (hasDone) animator.SetBool(DoneHash, phase.Value == Phase.Done);
    }
}
