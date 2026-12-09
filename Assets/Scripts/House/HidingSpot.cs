using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A closet, wardrobe or bed a player hides in. One player per spot, decided
/// by the host; a hidden player is invisible to the monster. See
/// Docs/Capture and Rescue.md.
///
/// Every spot works the same way — only the art differs:
///
///   E          player snaps to the Entry Point, plays its get-in clip while
///              the spot plays its own (doors open and shut)       Entering
///   then       player's sprite gone, the spot loops its "someone's in
///              here" clip (eyes in the dark)                      Hidden
///   E again    the spot plays its get-out clip                   ExitSpot
///   then       player reappears and plays its get-out clip      ExitPlayer
///   then       free to move                                         Empty
///
/// The player cannot be caught from pressing E until they are free again.
/// Whatever they were holding is dropped outside as they get in.
/// Seen going in is still dangerous: a monster already chasing walks to the
/// spot and pulls them out (MonsterAI).
///
/// The host runs the phases on a timer and replicates the phase; every
/// client plays the animations from it, like doors. Set each Seconds field
/// to its clip's length.
///
/// Spot animator: a bool **Occupied**, true from the first E until the
/// player presses E to leave (Entering and Hidden). Wire it idle → enter
/// (Occupied true) → exit (Occupied false) → idle (exit time). Player
/// animator: the same chain on a bool **Hiding**, which stays true until
/// the player reappears, plus a bool **HideLow** (this spot's Low Spot box)
/// that picks the crouching clips. Either works without its parameter — the player simply vanishes and
/// reappears.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class HidingSpot : Interactable
{
    public enum Phase : byte { Empty, Entering, Hidden, ExitSpot, ExitPlayer }

    private static readonly int OccupiedParameter = Animator.StringToHash("Occupied");

    [Header("Hiding")]
    [Tooltip("Where the player stands to get in, and where they come out. " +
             "Empty: this object's position. Keep it within interact reach.")]
    [SerializeField] private Transform entryPoint;

    [Tooltip("Which way the player faces while getting in and out — toward " +
             "the spot. Up for a closet against a north wall.")]
    [SerializeField] private Vector2 faceDirection = Vector2.up;

    [Tooltip("Which way the player faces once they are out and free to move " +
             "(and after a monster pulls them out). Down to face back into a " +
             "room from a closet against a north wall.")]
    [SerializeField] private Vector2 exitFaceDirection = Vector2.down;

    [Tooltip("A low spot (bed, cabinet, crate): the player crouches in and " +
             "out with the low_hide_in / low_hide_out clips instead of the " +
             "standing ones. Sets the player animator's HideLow bool.")]
    [SerializeField] private bool lowSpot;

    [Tooltip("While hidden, the \"press E\" bubble and stamina bar sit this " +
             "many units higher than usual, to clear the spot's art.")]
    [SerializeField] private float hudRaise = 1f;

    [Header("Timing — match the clips")]
    [Tooltip("The player's get-in clip, and the spot's doors opening and shutting.")]
    [SerializeField, Min(0f)] private float enterSeconds = 0.4f;

    [Tooltip("The spot's get-out clip, before the player reappears.")]
    [SerializeField, Min(0f)] private float spotExitSeconds = 0.4f;

    [Tooltip("The player's get-out clip, after they reappear.")]
    [SerializeField, Min(0f)] private float playerExitSeconds = 0.3f;

    [Tooltip("Optional. Found on this object or a child if left empty.")]
    [SerializeField] private Animator animator;

    /// <summary>Every spawned spot, on every client.</summary>
    public static readonly List<HidingSpot> All = new List<HidingSpot>();

    private readonly NetworkVariable<ulong> occupant = new NetworkVariable<ulong>(ulong.MaxValue);
    private readonly NetworkVariable<Phase> phase = new NetworkVariable<Phase>(Phase.Empty);

    // -1 until the Animator is initialized and has been checked: its
    // parameter list reads empty before then.
    private int animatorHasOccupied = -1;
    private float phaseEndsAt;

    // What this client last applied to a player, so a change of occupant or
    // phase is applied once, in whatever order the two variables arrive.
    private PlayerState presentedPlayer;
    private Phase presentedPhase;

    public Phase CurrentPhase => phase.Value;
    public ulong OccupantClientId => occupant.Value;
    public bool IsOccupied => occupant.Value != ulong.MaxValue;
    public Vector2 EntryPosition => entryPoint != null ? (Vector2)entryPoint.position : (Vector2)transform.position;

    /// <summary>The spot this client is in, or null.</summary>
    public static HidingSpot OccupiedBy(ulong clientId)
    {
        foreach (HidingSpot spot in All)
        {
            if (spot != null && spot.occupant.Value == clientId) return spot;
        }
        return null;
    }

    protected override void Awake()
    {
        base.Awake();

        // A Transform dragged in from the Project window belongs to the
        // prefab asset, not this copy: its position is prefab-space, near
        // the world origin, and the player would be put there.
        if (entryPoint != null && !entryPoint.gameObject.scene.IsValid())
        {
            Debug.LogWarning($"HidingSpot '{name}': Entry Point is the prefab asset's object, not " +
                             "this copy's child — drag the child from the Hierarchy instead.", this);
        }
        if (animator == null) animator = GetComponentInChildren<Animator>();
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
        Present(null, Phase.Empty);
    }

    /// <summary>
    /// Empty: anyone not already hiding can get in. Hidden: only the one
    /// inside, to get out. Mid-animation, nobody — no prompt at all.
    /// </summary>
    public override bool IsAvailableTo(ulong clientId)
    {
        if (phase.Value == Phase.Empty) return OccupiedBy(clientId) == null;
        return phase.Value == Phase.Hidden && occupant.Value == clientId;
    }

    public override void Interact(ulong clientId)
    {
        if (!IsServer) return;

        if (phase.Value == Phase.Hidden && occupant.Value == clientId)
        {
            SetPhase(Phase.ExitSpot, spotExitSeconds);
            return;
        }

        if (phase.Value != Phase.Empty) return;

        PlayerState player = PlayerOf(clientId);
        if (player == null || player.IsCaught || player.IsHiding) return;

        occupant.Value = clientId;

        // Nothing comes in with you: the held item is left outside, at the
        // spot you stood in before getting in.
        player.GetComponent<PlayerItemSlot>()?.ServerDropAtFeet();

        Debug.Log($"HidingSpot '{name}' at {(Vector2)transform.position}: placing client {clientId} " +
                  $"from {(Vector2)player.transform.position} at {EntryPosition} " +
                  $"(entry point: {(entryPoint != null ? entryPoint.name : "none — using this object's position")}).", this);
        player.ServerSetHiding(true, EntryPosition, faceDirection);
        SetPhase(Phase.Entering, enterSeconds);
    }

    private void SetPhase(Phase next, float seconds)
    {
        phase.Value = next;
        phaseEndsAt = Time.time + seconds;
    }

    private void Update()
    {
        if (IsServer) ServerAdvance();
        Present(PlayerOf(occupant.Value), phase.Value);
    }

    private void ServerAdvance()
    {
        if (Time.time < phaseEndsAt) return;

        switch (phase.Value)
        {
            case Phase.Entering:
                SetPhase(Phase.Hidden, 0f);
                break;
            case Phase.ExitSpot:
                SetPhase(Phase.ExitPlayer, playerExitSeconds);
                break;
            case Phase.ExitPlayer:
                ServerRelease();
                break;
        }
    }

    /// <summary>
    /// Server only. The monster has reached the spot: the player is out at
    /// once, no animations, and returned for the monster to catch. Null if
    /// nobody is inside.
    /// </summary>
    public PlayerState ServerPullOut()
    {
        if (!IsServer || !IsOccupied) return null;

        PlayerState player = PlayerOf(occupant.Value);
        ServerRelease();
        return player;
    }

    private void ServerRelease()
    {
        PlayerState player = PlayerOf(occupant.Value);
        if (player != null) player.ServerSetHiding(false, EntryPosition, exitFaceDirection);

        occupant.Value = ulong.MaxValue;
        SetPhase(Phase.Empty, 0f);
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (occupant.Value != clientId) return;
        occupant.Value = ulong.MaxValue;
        SetPhase(Phase.Empty, 0f);
    }

    /// <summary>
    /// Local presentation, every client: the spot's animator, and the
    /// player's sprite and get-in / get-out clips.
    /// </summary>
    private void Present(PlayerState player, Phase current)
    {
        // Getting out starts the exit clip; a pull-out does too.
        if (animatorHasOccupied < 0 && animator != null && animator.isInitialized)
        {
            animatorHasOccupied = 0;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.nameHash == OccupiedParameter) animatorHasOccupied = 1;
            }
            if (animatorHasOccupied == 0)
            {
                Debug.LogWarning($"HidingSpot '{name}': its Animator has no Bool named 'Occupied', " +
                                 "so the spot will not animate.", this);
            }
        }

        if (animatorHasOccupied == 1)
        {
            animator.SetBool(OccupiedParameter, current == Phase.Entering || current == Phase.Hidden);
        }

        if (player == presentedPlayer && current == presentedPhase) return;

        // A different player (or none): put the last one back first.
        if (presentedPlayer != null && presentedPlayer != player)
        {
            presentedPlayer.SetConcealed(false);
            presentedPlayer.SetHudRaise(0f);
            presentedPlayer.GetComponent<PlayerAnimator>()?.SetHiding(false);
        }

        presentedPlayer = player;
        presentedPhase = current;
        if (player == null) return;

        // Gone from when the spot takes them until it lets them out.
        bool concealed = current == Phase.Hidden || current == Phase.ExitSpot;
        player.SetConcealed(concealed);
        player.SetHudRaise(concealed ? hudRaise : 0f);

        bool hiding = current == Phase.Entering || current == Phase.Hidden || current == Phase.ExitSpot;
        player.GetComponent<PlayerAnimator>()?.SetHiding(hiding, lowSpot);
    }

    private static PlayerState PlayerOf(ulong clientId) =>
        clientId == ulong.MaxValue ? null : PlayerState.ForClient(clientId);

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.6f, 0.3f, 1f);
        Vector3 entry = EntryPosition;
        Gizmos.DrawWireSphere(entry, 0.2f);
        Gizmos.DrawLine(entry, entry + (Vector3)(faceDirection.normalized * 0.5f));
    }
}
