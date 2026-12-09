using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A door leaf spawned into a DoorTile's frame. Open state is
/// server-authoritative and replicated; the animation is local presentation
/// driven off that state.
///
/// Subclasses Interactable, so it inherits the proximity highlight and the
/// server-validated E press that tasks already use. See Docs/Tasks.md.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class Door : Interactable
{
    private static readonly int OpenParameter = Animator.StringToHash("IsOpen");
    private static readonly int SwingPositiveParameter = Animator.StringToHash("SwingPositive");

    /// <summary>Which axis the leaf swings along. Decides the clips and the animator.</summary>
    public enum Orientation
    {
        /// <summary>A door in a horizontal wall, swinging up or down.</summary>
        UpDown,

        /// <summary>A door in a vertical wall, swinging left or right.</summary>
        LeftRight,
    }

    [Header("Door")]
    [Tooltip("UpDown swings away along Y; LeftRight along X. Each needs its own " +
             "animator controller, with clips for that axis.")]
    [SerializeField] private Orientation orientation = Orientation.UpDown;

    [SerializeField] private bool startsOpen = false;

    [Tooltip("Which way a door that starts open is already swung — up, or right.")]
    [SerializeField] private bool startsSwungPositive = false;

    [Tooltip("Seconds before the door can be toggled again — stops animation spam.")]
    [SerializeField] private float toggleCooldown = 0.5f;

    [Header("Bursting")]
    [Tooltip("A player sprinting flat out opens this door by running at it, " +
             "without pressing anything.")]
    [SerializeField] private bool canBurstOpen = true;

    [Tooltip("Fraction of sprint speed a player must be at to burst through. " +
             "1 means flat out, so a short corridor will not do it.")]
    [SerializeField, Range(0.5f, 1f)] private float burstSpeedFraction = 0.95f;

    [Header("Closing")]
    [Tooltip("Push players standing in the doorway clear when it shuts. Without " +
             "this, physics depenetration picks its own direction and can wedge " +
             "someone into a wall.")]
    [SerializeField] private bool pushPlayersOnClose = true;

    [Tooltip("How far past the doorway edge a pushed player ends up, in world units.")]
    [SerializeField] private float pushClearance = 0.6f;

    [Tooltip("Layers to sweep for players when the door shuts.")]
    [SerializeField] private LayerMask playerLayers = ~0;

    [Header("Open leaf")]
    [Tooltip("Optional. A child collider on the floor footprint of the leaf " +
             "swung up (UpDown) or right (LeftRight) — the thin strip along the " +
             "open leaf's base, not the whole sprite, or it walls off the " +
             "doorway. Solid only while the door is open that way.")]
    [SerializeField] private Collider2D openBlockerPositive;

    [Tooltip("Optional. The same for the leaf swung down (UpDown) or left (LeftRight).")]
    [SerializeField] private Collider2D openBlockerNegative;

    [Tooltip("Optional. Left empty, the door snaps open instead of animating.")]
    [SerializeField] private Animator animator;

    [Header("Sound")]
    [Tooltip("Positional source on the door. Found on this object if left empty. " +
             "Its Output should be the mixer's SFX group.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("One is picked at random each time the door opens.")]
    [SerializeField] private AudioClip[] openClips;

    [Tooltip("One is picked at random each time the door shuts.")]
    [SerializeField] private AudioClip[] closeClips;

    [Tooltip("Played instead of an open clip when a sprinting player bursts " +
             "the door. Empty: bursts use the open clips.")]
    [SerializeField] private AudioClip[] burstClips;

    [Tooltip("Random pitch shift either way, so a door used twice in a row " +
             "does not sound identical. 0.08 is +/- 8%.")]
    [SerializeField, Range(0f, 0.3f)] private float pitchVariation = 0.08f;

    [Header("Sorting")]
    [Tooltip("Flip sorting order with the swing. Off: the SpriteRenderer's " +
             "authored order is left alone.")]
    [SerializeField] private bool flipSortingWithSwing = true;

    [Tooltip("Added to the prefab's authored order while the leaf swings toward " +
             "the camera, so it draws over the player. UpDown doors only — a " +
             "LeftRight leaf never comes forward, so this is ignored for them.")]
    [SerializeField] private int swingDownSortingBoost = 10;

    [Header("Debug")]
    [Tooltip("Logs which side the opener was on and what the Animator plays.")]
    [SerializeField] private bool logSwing = false;

    private readonly NetworkVariable<bool> isOpen = new NetworkVariable<bool>(false);

    private readonly NetworkVariable<Vector2> marker = new NetworkVariable<Vector2>();
    private readonly NetworkVariable<bool> hasMarker = new NetworkVariable<bool>(false);

    // Whether the last open was a sprint burst rather than a press. Replicated
    // alongside isOpen so every client can pick the burst sound — otherwise a
    // burst and an ordinary open look identical off the host.
    private readonly NetworkVariable<bool> openedByBurst = new NetworkVariable<bool>(false);

    // Which way the leaf swung when it was opened — up for UpDown doors, right
    // for LeftRight ones. Meaningless while closed, but it must persist through
    // the close so the right clip plays on the way shut: a door that opened
    // upward closes downward regardless of where the player is standing.
    private readonly NetworkVariable<bool> swingPositive = new NetworkVariable<bool>(false);

    private Collider2D blocker;
    private SpriteRenderer leafRenderer;
    private int baseSortingOrder;
    private float nextToggleTime;

    /// <summary>
    /// Every spawned door. The monster's pathfinder walks this to route
    /// through doorways squarely instead of clipping the frame.
    /// </summary>
    public static readonly System.Collections.Generic.List<Door> All =
        new System.Collections.Generic.List<Door>();

    public bool IsOpen => isOpen.Value;

    /// <summary>The doorway's footprint — the closed door's collider.</summary>
    public Bounds DoorwayBounds => blocker != null ? blocker.bounds : new Bounds(transform.position, Vector3.zero);

    /// <summary>
    /// The center of the Markers tile this door was spawned from — the middle
    /// of the doorway, as painted. The monster walks through on this line,
    /// and every client cuts the monster off at it. Null for a door placed by
    /// hand. Replicated: the marker is only known on the host, which spawns
    /// the doors.
    /// </summary>
    public Vector2? Marker => hasMarker.Value ? marker.Value : (Vector2?)null;

    /// <summary>Server only, called by DoorSpawner right after spawning.</summary>
    public void SetMarker(Vector2 markerCenter)
    {
        marker.Value = markerCenter;
        hasMarker.Value = true;
    }

    /// <summary>The leaf's sprite. OverheadFader fades it like overhead tiles.</summary>
    public SpriteRenderer LeafRenderer => leafRenderer;

    /// <summary>True when you walk through along Y (an UpDown door), false along X.</summary>
    public bool PassesAlongY => orientation == Orientation.UpDown;

    /// <summary>Fraction of sprint speed needed to burst this door open.</summary>
    public float BurstSpeedFraction => burstSpeedFraction;
    public bool SwungPositive => swingPositive.Value;

    protected override void Awake()
    {
        base.Awake();
        blocker = GetComponent<Collider2D>();

        // Only one collider may close the doorway. A stray one — often left on
        // a child, or added alongside the box — never gets toggled and blocks
        // the doorway even while the door reads as open. The open-leaf
        // blockers are the deliberate exception.
        int strays = 0;
        foreach (Collider2D other in GetComponentsInChildren<Collider2D>(true))
        {
            if (other != blocker && other != openBlockerPositive && other != openBlockerNegative) strays++;
        }
        if (strays > 0)
        {
            Debug.LogWarning(
                $"Door '{name}' has {strays} collider(s) besides its doorway blocker and open-leaf " +
                "blockers. Remove them or the doorway stays blocked.", this);
        }
        leafRenderer = GetComponent<SpriteRenderer>();

        // Whatever the prefab was authored with is the resting order; the
        // swing only ever offsets from it.
        if (leafRenderer != null) baseSortingOrder = leafRenderer.sortingOrder;
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            isOpen.Value = startsOpen;
            swingPositive.Value = startsSwungPositive;
        }

        isOpen.OnValueChanged += OnOpenChanged;
        swingPositive.OnValueChanged += OnSwingChanged;
        ApplyState(instant: true);

        All.Add(this);
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        isOpen.OnValueChanged -= OnOpenChanged;
        swingPositive.OnValueChanged -= OnSwingChanged;
    }

    /// <summary>
    /// Server only. A player running flat out opens the door by arriving at
    /// it, so a sprint down a corridor does not stall on a doorway. Ignored if
    /// the door is already open, and it never closes one.
    /// </summary>
    public void ServerTryBurstOpen(ulong clientId)
    {
        if (!IsServer || !canBurstOpen) return;
        if (isOpen.Value) return;
        if (Time.time < nextToggleTime) return;

        // TODO: this should be markedly louder than a normal open once the
        // noise system exists. See Docs/Noise.md.
        Toggle(OpenerPosition(clientId), burst: true);
    }

    /// <summary>
    /// Server only. Opens the door for something that is not a player — the
    /// monster — swinging away from where it stands, as for a player. A burst
    /// falls back to an ordinary open if this door cannot be burst. False if
    /// nothing happened: already open, or still cooling down from the last
    /// toggle.
    /// </summary>
    public bool ServerOpenFrom(Vector2 openerPosition, bool burst)
    {
        if (!IsServer || isOpen.Value) return false;
        if (Time.time < nextToggleTime) return false;

        Toggle(openerPosition, burst && canBurstOpen);
        return true;
    }

    public override void Interact(ulong clientId) => Toggle(OpenerPosition(clientId), burst: false);

    private void Toggle(Vector2 opener, bool burst)
    {
        if (!IsServer) return;
        if (Time.time < nextToggleTime) return;

        nextToggleTime = Time.time + toggleCooldown;

        if (isOpen.Value)
        {
            // Closing: the swing direction is already set and must not change.
            // The door shuts the way it opened, wherever the player stands.
            if (pushPlayersOnClose) ServerPushPlayersClear();
            isOpen.Value = false;
            return;
        }

        // Opening: the leaf swings away from whoever opened it. An UpDown door
        // opened from below swings up; a LeftRight door opened from the left
        // swings right.
        bool swingsPositive = AxisCoord(opener) < DoorCenterOnAxis();

        if (logSwing)
        {
            float doorCenter = DoorCenterOnAxis();
            float playerCoord = AxisCoord(opener);
            string negative = orientation == Orientation.UpDown ? "BELOW" : "LEFT OF";
            string positive = orientation == Orientation.UpDown ? "ABOVE" : "RIGHT OF";
            string swing = orientation == Orientation.UpDown
                ? (swingsPositive ? "UP" : "DOWN")
                : (swingsPositive ? "RIGHT" : "LEFT");

            Debug.Log($"[Door] {name} ({orientation}): opener {playerCoord:0.00} vs door center " +
                      $"{doorCenter:0.00} -> opener is {(swingsPositive ? negative : positive)} " +
                      $"the door, swinging {swing}. SwingPositive = {swingsPositive}", this);
        }

        swingPositive.Value = swingsPositive;
        openedByBurst.Value = burst;
        isOpen.Value = true;
    }

    /// <summary>
    /// Server-side. Moves anyone standing in the doorway out along the door's
    /// axis before it turns solid again.
    ///
    /// Left to physics, depenetration exits by the shortest overlap, which for
    /// a tall vertical door is up or down — straight into the wall. Pushing
    /// deliberately along the axis the door spans always lands in open floor.
    /// </summary>
    private void ServerPushPlayersClear()
    {
        if (blocker == null) return;

        Bounds doorway = blocker.bounds;
        Collider2D[] overlaps = Physics2D.OverlapBoxAll(doorway.center, doorway.size, 0f, playerLayers);
        var pushedMonsters = new System.Collections.Generic.HashSet<MonsterAI>();

        foreach (Collider2D overlap in overlaps)
        {
            // The monster walks through doors now, so a player can shut one on
            // it. It is server-simulated: moving it here is enough. Once each —
            // it has two colliders, and both overlap.
            var monster = overlap.GetComponentInParent<MonsterAI>();
            if (monster != null)
            {
                if (pushedMonsters.Add(monster))
                {
                    monster.ServerPushClearOf(doorway, orientation == Orientation.UpDown, pushClearance);
                }
                continue;
            }

            var playerObject = overlap.GetComponent<NetworkObject>();
            if (playerObject == null || !playerObject.IsPlayerObject) continue;

            Vector3 position = playerObject.transform.position;

            // Push along the axis the player walks THROUGH the door on — up or
            // down through an UpDown door, left or right through a LeftRight
            // one — toward whichever side they are already nearer. Pushing
            // along the doorway's span instead would shove them into the wall
            // the door sits in.
            if (orientation == Orientation.UpDown)
            {
                bool towardNegative = position.y < doorway.center.y;
                position.y = towardNegative
                    ? doorway.min.y - pushClearance
                    : doorway.max.y + pushClearance;
            }
            else
            {
                bool towardNegative = position.x < doorway.center.x;
                position.x = towardNegative
                    ? doorway.min.x - pushClearance
                    : doorway.max.x + pushClearance;
            }

            playerObject.transform.position = position;

            // The owner simulates its own movement, so a server-side move alone
            // gets overwritten on the next input frame.
            TeleportRpc(position, RpcTarget.Single(playerObject.OwnerClientId, RpcTargetUse.Temp));
        }
    }

    /// <summary>Runs on the pushed player's own client.</summary>
    [Rpc(SendTo.SpecifiedInParams)]
    private void TeleportRpc(Vector3 position, RpcParams rpcParams)
    {
        var nm = NetworkManager.Singleton;
        var playerObject = nm != null ? nm.LocalClient?.PlayerObject : null;
        if (playerObject == null) return;

        playerObject.transform.position = position;

        // Zero any carried velocity, or the player drifts back into the doorway.
        var body = playerObject.GetComponent<Rigidbody2D>();
        if (body != null) body.linearVelocity = Vector2.zero;
    }

    /// <summary>
    /// Server-side. Where the opening player stands. If they cannot be
    /// resolved, the doorway's own center — which reads as the positive side,
    /// so the leaf swings the default (negative) way.
    /// </summary>
    private Vector2 OpenerPosition(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.ConnectedClients.TryGetValue(clientId, out var client) && client.PlayerObject != null)
        {
            return client.PlayerObject.transform.position;
        }

        return blocker != null ? (Vector2)blocker.bounds.center : (Vector2)transform.position;
    }

    /// <summary>
    /// The doorway's center along the swing axis. Not transform.position: the
    /// sprite pivots on its hinge at an edge, so the transform sits outside the
    /// opening and every player reads as being on the same side of it.
    /// </summary>
    private float DoorCenterOnAxis()
    {
        Vector3 center = blocker != null ? blocker.bounds.center : transform.position;
        return orientation == Orientation.UpDown ? center.y : center.x;
    }

    /// <summary>A position's coordinate along the swing axis.</summary>
    private float AxisCoord(Vector2 position) => orientation == Orientation.UpDown ? position.y : position.x;

    /// <summary>
    /// Reports what the Animator actually settles into, which is not always the
    /// state the parameters imply — a state can hold the wrong clip.
    /// </summary>
    private System.Collections.IEnumerator LogAnimatorStateNextFrame()
    {
        yield return null;

        if (animator == null) yield break;

        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
        AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(0);
        string clipName = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.name : "none";

        Debug.Log($"[Door] {name}: IsOpen={isOpen.Value}, SwingPositive={swingPositive.Value} -> " +
                  $"Animator playing clip '{clipName}' (state hash {info.shortNameHash})", this);
    }

    /// <summary>
    /// Runs on every client when the replicated state flips, so everyone near
    /// the door hears it — the sound itself is never sent. A door that is
    /// already open when a client joins arrives through spawn, not here, so
    /// late joiners do not hear a phantom creak.
    /// </summary>
    private void OnOpenChanged(bool previous, bool current)
    {
        ApplyState(instant: false);
        if (previous != current && isActiveAndEnabled) StartCoroutine(PlayStateSoundNextFrame(current));
    }

    /// <summary>
    /// Waits a frame before choosing the clip. isOpen and openedByBurst change
    /// in the same server tick, but nothing guarantees which callback a client
    /// runs first; by the next frame both have arrived.
    /// </summary>
    private System.Collections.IEnumerator PlayStateSoundNextFrame(bool opened)
    {
        yield return null;

        if (!opened)
        {
            PlaySound(closeClips);
            yield break;
        }

        bool burst = openedByBurst.Value && burstClips != null && burstClips.Length > 0;
        PlaySound(burst ? burstClips : openClips);
    }

    private void PlaySound(AudioClip[] clips)
    {
        if (audioSource == null || clips == null || clips.Length == 0) return;

        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return;

        // PlayOneShot honours the source's pitch, so set it per play.
        audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        audioSource.PlayOneShot(clip);
    }
    private void OnSwingChanged(bool previous, bool current) => ApplyState(instant: false);

    /// <summary>
    /// Collision flips immediately with the replicated state; the animation is
    /// only presentation. Waiting for the animation to finish would let a
    /// player walk into a door that looks open on their screen but is still
    /// solid on the host's.
    /// </summary>
    private void ApplyState(bool instant)
    {
        if (blocker != null) blocker.isTrigger = isOpen.Value;

        // The open leaf is solid where it swung to: walking into it, not
        // under it. Flips with the state, like the doorway itself.
        if (openBlockerPositive != null) openBlockerPositive.enabled = isOpen.Value && swingPositive.Value;
        if (openBlockerNegative != null) openBlockerNegative.enabled = isOpen.Value && !swingPositive.Value;

        // A leaf swinging down comes toward the camera and should cover the
        // player. Everything else — closed, or swung up and away — sits at the
        // order the prefab was authored with.
        if (leafRenderer != null && flipSortingWithSwing)
        {
            // Only an UpDown leaf swinging down comes toward the camera; a
            // LeftRight leaf stays in the wall plane whichever way it opens.
            bool drawInFront = orientation == Orientation.UpDown
                               && isOpen.Value && !swingPositive.Value;
            leafRenderer.sortingOrder = drawInFront
                ? baseSortingOrder + swingDownSortingBoost
                : baseSortingOrder;
        }

        if (animator == null) return;

        // Set the swing first: the transition out of Closed reads it, so it
        // has to be correct before IsOpen flips.
        animator.SetBool(SwingPositiveParameter, swingPositive.Value);
        animator.SetBool(OpenParameter, isOpen.Value);

        // Skip the animation for the state the door spawns in.
        if (instant) animator.Update(0f);

        // A frame later the transition has resolved, so the clip name is real.
        if (logSwing && !instant && isActiveAndEnabled)
        {
            StartCoroutine(LogAnimatorStateNextFrame());
        }
    }
}
