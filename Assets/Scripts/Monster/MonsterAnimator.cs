using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Drives the monster's Animator from the server's simulation, so every
/// client sees it walk on patrol and run when it locks on.
///
/// Uses the player's parameter names (MoveX, MoveY, IsMoving, IsSprinting),
/// plus IsAlerted for the moment between spotting a player and chasing, and
/// IsCapturing while it stands channeling a caught player to the tree
/// (optional: a controller without it just stands idle).
/// The monster's controller is a copy of the player's with an Alert state
/// added; the override controller swaps the monster's clips into the rest.
/// </summary>
[RequireComponent(typeof(Animator))]
public class MonsterAnimator : NetworkBehaviour, IFootstepSource
{
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveYHash = Animator.StringToHash("MoveY");
    private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");
    private static readonly int IsSprintingHash = Animator.StringToHash("IsSprinting");
    private static readonly int IsAlertedHash = Animator.StringToHash("IsAlerted");
    private static readonly int IsCapturingHash = Animator.StringToHash("IsCapturing");

    [SerializeField] private float movingThreshold = 0.05f;

    [Tooltip("How much the new axis must beat the current one before the " +
             "facing flips. Stops flicker between two directions when moving " +
             "close to diagonally.")]
    [SerializeField, Range(1f, 2f)] private float turnBias = 1.2f;

    // Server writes, everyone reads. Facing holds the last direction moved,
    // so it keeps facing that way when it stops.
    private readonly NetworkVariable<Vector2> facing =
        new NetworkVariable<Vector2>(Vector2.down);
    private readonly NetworkVariable<bool> isMoving =
        new NetworkVariable<bool>(false);

    /// <summary>Whether it is walking or running, as every client sees it.</summary>
    public bool IsMoving => isMoving.Value;

    /// <summary>Running is chasing — what footsteps and anything matching the run animation read.</summary>
    public bool IsSprinting => ai != null && ai.CurrentState == MonsterAI.State.Chase;

    // The host owns the monster, but these are never "your own" steps.
    bool IFootstepSource.IsOwnSteps => false;

    private Animator animator;
    private Rigidbody2D rb;
    private MonsterAI ai;
    private int hasCapturing = -1;   // -1 until the Animator can be asked

    private void Awake()
    {
        animator = GetComponent<Animator>();
        rb = GetComponent<Rigidbody2D>();
        ai = GetComponent<MonsterAI>();
    }

    private void Update()
    {
        animator.SetFloat(MoveXHash, facing.Value.x);
        animator.SetFloat(MoveYHash, facing.Value.y);
        animator.SetBool(IsMovingHash, isMoving.Value);

        // Running is chasing, and the alert comes before it. The AI state
        // already replicates, so nothing extra crosses the wire for either.
        MonsterAI.State state = ai != null ? ai.CurrentState : MonsterAI.State.Patrol;
        animator.SetBool(IsSprintingHash, IsSprinting);
        animator.SetBool(IsAlertedHash, state == MonsterAI.State.Alert);

        // Its parameter list reads empty until the Animator is initialized.
        if (hasCapturing < 0 && animator.isInitialized)
        {
            hasCapturing = 0;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.nameHash == IsCapturingHash) hasCapturing = 1;
            }
        }
        if (hasCapturing == 1) animator.SetBool(IsCapturingHash, state == MonsterAI.State.Capturing);
    }

    private void FixedUpdate()
    {
        if (!IsServer) return;

        Vector2 velocity = rb.linearVelocity;
        bool moving = velocity.sqrMagnitude > movingThreshold * movingThreshold;

        isMoving.Value = moving;

        // Standing still while alerted, so it turns to face who it spotted.
        if (ai != null && ai.CurrentState == MonsterAI.State.Alert && ai.ServerTarget != null)
        {
            Vector2 toTarget = (Vector2)ai.ServerTarget.position - rb.position;
            if (toTarget != Vector2.zero) facing.Value = SnapToFourWays(toTarget, facing.Value);
        }
        else if (moving)
        {
            facing.Value = SnapToFourWays(velocity, facing.Value);
        }
    }

    /// <summary>
    /// The four-way direction of the velocity. The current facing is kept
    /// unless the other axis clearly wins, so a diagonal path does not
    /// alternate sprites every step.
    /// </summary>
    private Vector2 SnapToFourWays(Vector2 velocity, Vector2 current)
    {
        float x = Mathf.Abs(velocity.x);
        float y = Mathf.Abs(velocity.y);

        bool facingHorizontal = current.x != 0f;
        bool horizontal = facingHorizontal ? x * turnBias >= y : x > y * turnBias;

        return horizontal
            ? new Vector2(Mathf.Sign(velocity.x), 0f)
            : new Vector2(0f, Mathf.Sign(velocity.y));
    }
}
