using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class MonsterAI : NetworkBehaviour
{
    // Appended, not inserted: the state replicates as its number.
    public enum State { Patrol, Chase, Alert, Capturing }

    [Header("Movement")]
    [SerializeField] private float patrolSpeed = 2f;
    [SerializeField] private float chaseSpeed = 3.5f;
    [SerializeField] private float waypointTolerance = 0.2f;

    [Header("Detection")]
    [SerializeField] private float detectionRadius = 6f;
    [SerializeField] private float loseInterestRadius = 9f;
    [SerializeField] private LayerMask sightBlockers;

    [Header("Alert")]
    [Tooltip("Seconds it stands still, facing the player, between spotting " +
             "them and giving chase — the player's moment to react. Match " +
             "the alert animation's length. 0 chases at once.")]
    [SerializeField, Min(0f)] private float alertDuration = 0.8f;

    [Header("Losing sight")]
    [Tooltip("When the player gets out of sight mid-chase (round a corner, " +
             "into another room), it runs to where it last saw them, this " +
             "much further along the way they were going — so it ends up " +
             "inside the room, not at its door — then looks again.")]
    [SerializeField, Min(0f)] private float searchOvershoot = 1.5f;

    [Tooltip("How close to that point counts as arrived.")]
    [SerializeField, Min(0.05f)] private float searchReach = 0.4f;

    [Tooltip("Gives up on that point after this long if it cannot get there.")]
    [SerializeField, Min(0f)] private float searchGiveUpSeconds = 6f;

    [Header("Hiding spots")]
    [Tooltip("How close it gets to a hiding spot's entry point before it " +
             "pulls out the player it saw go in.")]
    [SerializeField] private float pullOutReach = 1f;

    [Tooltip("Gives up on a hiding spot it cannot reach after this long.")]
    [SerializeField, Min(0f)] private float pullOutGiveUpSeconds = 15f;

    [Header("Doors")]
    [Tooltip("How far ahead of its feet it looks for a closed door to open.")]
    [SerializeField] private float doorProbeDistance = 0.6f;

    [Tooltip("Seconds it stands at a door it opened on patrol before walking " +
             "through. Chasing, it bursts the door and does not stop.")]
    [SerializeField, Min(0f)] private float doorPauseSeconds = 0.5f;

    [Tooltip("Layers doors are on. Everything works; narrowing it just skips " +
             "checking other colliders.")]
    [SerializeField] private LayerMask doorLayers = ~0;

    // Resolved at spawn from the scene's PatrolRoute; a prefab cannot hold
    // references to scene objects.
    private Transform[] waypoints;

    // Replicated so clients can react to state (audio, animation) later.
    private readonly NetworkVariable<State> currentState =
        new NetworkVariable<State>(State.Patrol);

    private Rigidbody2D rb;
    private Collider2D body;
    private IPathfinder pathfinder;
    private float pausedUntil;
    private readonly Collider2D[] doorHits = new Collider2D[4];
    private int waypointIndex;
    private Transform chaseTarget;
    private float alertEndsAt;
    private float pullOutGivesUpAt = -1f;

    // Where and which way the target was going when last seen; while
    // searching, it is heading there instead of at the target itself.
    private Vector2 lastSeenPosition;
    private Vector2 lastSeenHeading;
    private bool searching;
    private float searchGivesUpAt;

    // Who it is channeling to the tree; it stands still until they arrive.
    private PlayerState capturing;

    /// <summary>
    /// Every spawned monster, on every client — for presentation that needs
    /// to find it, like the overhead fade. Not a server-only list.
    /// </summary>
    public static readonly System.Collections.Generic.List<MonsterAI> All =
        new System.Collections.Generic.List<MonsterAI>();

    public State CurrentState => currentState.Value;

    /// <summary>Server only. Who it is alerted by or chasing; null on patrol.</summary>
    public Transform ServerTarget => chaseTarget;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        pathfinder = new DirectPathfinder();

        // The solid collider is its feet — what walls and doors actually stop
        // — and it sits below the pivot. Paths are planned for it, not the
        // pivot, or the monster would steer its head through doorways.
        foreach (Collider2D candidate in GetComponents<Collider2D>())
        {
            if (!candidate.isTrigger)
            {
                body = candidate;
                break;
            }
        }
    }

    /// <summary>Server only. The solid collider's box — the cells it stands on.</summary>
    public Bounds FeetBounds => body != null ? body.bounds : new Bounds(rb.position, Vector3.one * 0.5f);

    /// <summary>Where the solid collider is: the point that has to fit through doorways.</summary>
    private Vector2 Feet => body != null ? (Vector2)body.bounds.center : rb.position;

    public override void OnNetworkSpawn()
    {
        All.Add(this);

        // Host simulates the monster; clients only receive the result.
        rb.bodyType = IsServer ? RigidbodyType2D.Dynamic : RigidbodyType2D.Kinematic;

        if (!IsServer) return;

        if (NavGrid.Instance != null)
        {
            pathfinder = new AStarPathfinder(NavGrid.Instance);
        }
        else
        {
            Debug.LogWarning("MonsterAI found no NavGrid; it will walk straight at things.");
        }

        if (PatrolRoute.Instance != null)
        {
            waypoints = PatrolRoute.Instance.GetWaypoints();
        }

        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogWarning("MonsterAI found no PatrolRoute; it will stand still.");
        }
        else if (NavGrid.Instance != null)
        {
            // A waypoint the feet cannot stand on is never reached, and the
            // patrol stalls there for good.
            Vector2 feetOffset = Feet - rb.position;
            foreach (Transform waypoint in waypoints)
            {
                if (waypoint != null && !NavGrid.Instance.IsWalkable((Vector2)waypoint.position + feetOffset))
                {
                    Debug.LogWarning($"Patrol waypoint '{waypoint.name}' puts the monster's feet off " +
                                     "the walkable grid — move it onto open floor.", waypoint);
                }
            }
        }
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
    }

    private void FixedUpdate()
    {
        if (!IsServer) return;

        switch (currentState.Value)
        {
            case State.Patrol:
                TickPatrol();
                break;
            case State.Alert:
                TickAlert();
                break;
            case State.Chase:
                TickChase();
                break;
            case State.Capturing:
                TickCapturing();
                break;
        }
    }

    private void TickPatrol()
    {
        Transform player = FindVisiblePlayer(detectionRadius);
        if (player != null)
        {
            chaseTarget = player;
            alertEndsAt = Time.time + alertDuration;
            lastSeenPosition = player.position;
            lastSeenHeading = Vector2.zero;
            searching = false;
            rb.linearVelocity = Vector2.zero;
            currentState.Value = State.Alert;
            return;
        }

        if (waypoints == null || waypoints.Length == 0)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        Transform waypoint = waypoints[waypointIndex];
        if (Vector2.Distance(rb.position, waypoint.position) <= waypointTolerance)
        {
            waypointIndex = (waypointIndex + 1) % waypoints.Length;
            waypoint = waypoints[waypointIndex];
        }

        // Waypoints mark where the pivot should stand; the path is for the feet.
        MoveToward((Vector2)waypoint.position + (Feet - rb.position), patrolSpeed);
    }

    /// <summary>
    /// Stands still while the alert plays, watching, then chases. Out of
    /// sight by then, it goes to where it last saw them; only hiding, or
    /// getting out of range, is a real escape.
    /// </summary>
    private void TickAlert()
    {
        rb.linearVelocity = Vector2.zero;
        if (chaseTarget != null && HasLineOfSight(chaseTarget)) RememberSighting();
        if (Time.time < alertEndsAt) return;

        // Hiding during the alert is a clean escape: it was not chasing yet.
        bool stillThere = chaseTarget != null
            && !IsHiding(chaseTarget)
            && !IsOutOfPlay(chaseTarget)
            && Vector2.Distance(rb.position, chaseTarget.position) <= loseInterestRadius;

        if (!stillThere)
        {
            chaseTarget = null;
            currentState.Value = State.Patrol;
            return;
        }

        currentState.Value = State.Chase;
        if (!HasLineOfSight(chaseTarget)) StartSearch();
    }

    /// <summary>Notes where the target is and which way they are moving.</summary>
    private void RememberSighting()
    {
        Vector2 now = chaseTarget.position;
        Vector2 moved = now - lastSeenPosition;
        if (moved.sqrMagnitude > 0.0001f) lastSeenHeading = moved.normalized;
        lastSeenPosition = now;
        searching = false;
    }

    private void StartSearch()
    {
        searching = true;
        searchGivesUpAt = Time.time + searchGiveUpSeconds;
    }

    /// <summary>
    /// The last sighting, carried on the way they were going so it ends up
    /// inside the room they ran into — if that spot is walkable.
    /// </summary>
    private Vector2 SearchPoint()
    {
        Vector2 ahead = lastSeenPosition + lastSeenHeading * searchOvershoot;
        Vector2 feetOffset = Feet - rb.position;
        bool walkable = NavGrid.Instance == null || NavGrid.Instance.IsWalkable(ahead + feetOffset);
        return walkable ? ahead : lastSeenPosition;
    }

    private void TickChase()
    {
        // Caught (by this monster or another): nothing left to chase.
        if (chaseTarget == null || IsOutOfPlay(chaseTarget))
        {
            chaseTarget = null;
            currentState.Value = State.Patrol;
            rb.linearVelocity = Vector2.zero;
            return;
        }

        // Seen going in: it was chasing with them in sight, so it knows.
        // Hiding while it was searching, out of sight, is a clean escape.
        if (IsHiding(chaseTarget) && !searching)
        {
            TickPullOut();
            return;
        }
        pullOutGivesUpAt = -1f;

        bool visible = !IsHiding(chaseTarget) && HasLineOfSight(chaseTarget);
        if (visible)
        {
            RememberSighting();

            if (Vector2.Distance(rb.position, chaseTarget.position) > loseInterestRadius)
            {
                StopChasing();
                return;
            }

            MoveToward(chaseTarget.position, chaseSpeed);
            return;
        }

        // Out of sight: run to where they were last seen, look again there.
        if (!searching) StartSearch();

        Vector2 point = SearchPoint();
        if (Vector2.Distance(rb.position, point) <= searchReach || Time.time >= searchGivesUpAt)
        {
            StopChasing();
            return;
        }

        // Search points are where the player stood, i.e. a pivot position.
        MoveToward(point + (Feet - rb.position), chaseSpeed);
    }

    private void StopChasing()
    {
        searching = false;
        chaseTarget = null;
        currentState.Value = State.Patrol;
    }

    /// <summary>
    /// The player it was chasing hid. Walks to the spot and pulls them out —
    /// a capture, like any catch.
    /// </summary>
    private void TickPullOut()
    {
        var targetObject = chaseTarget.GetComponent<NetworkObject>();
        HidingSpot spot = targetObject != null ? HidingSpot.OccupiedBy(targetObject.OwnerClientId) : null;

        if (pullOutGivesUpAt < 0f) pullOutGivesUpAt = Time.time + pullOutGiveUpSeconds;

        if (spot == null || Time.time >= pullOutGivesUpAt)
        {
            pullOutGivesUpAt = -1f;
            chaseTarget = null;
            currentState.Value = State.Patrol;
            return;
        }

        // Entry points are where the player stands, i.e. a pivot position.
        if (Vector2.Distance(rb.position, spot.EntryPosition) > pullOutReach)
        {
            MoveToward(spot.EntryPosition + (Feet - rb.position), chaseSpeed);
            return;
        }

        rb.linearVelocity = Vector2.zero;
        PlayerState pulled = spot.ServerPullOut();

        pullOutGivesUpAt = -1f;
        chaseTarget = null;
        currentState.Value = State.Patrol;

        ServerTryCapture(pulled);
    }

    /// <summary>
    /// Server only. Takes this player — a catch or a pull-out — and stands
    /// channeling its roots until they are on the tree. False if they could
    /// not be taken (already out of play, or just rescued).
    /// </summary>
    public bool ServerTryCapture(PlayerState player)
    {
        if (!IsServer || !CaptureTree.Capture(player, FeetBounds)) return false;

        searching = false;
        chaseTarget = null;
        pullOutGivesUpAt = -1f;
        rb.linearVelocity = Vector2.zero;

        // No tree: the player stays captured where they are, so there is no
        // arrival to wait for.
        if (CaptureTree.Instance == null) return true;

        capturing = player;
        currentState.Value = State.Capturing;
        return true;
    }

    /// <summary>
    /// Stationary through the jumpscare and the whole trail; back to patrol
    /// from right here once the player is on the tree (or gone).
    /// </summary>
    private void TickCapturing()
    {
        rb.linearVelocity = Vector2.zero;
        if (capturing != null && capturing.CurrentLife == PlayerState.Life.Captured) return;

        capturing = null;
        currentState.Value = State.Patrol;
    }

    private static bool IsHiding(Transform player)
    {
        var state = player.GetComponent<PlayerState>();
        return state != null && state.IsHiding;
    }

    /// <summary>Captured, hanging or dead — not someone to see or chase.</summary>
    private static bool IsOutOfPlay(Transform player)
    {
        var state = player.GetComponent<PlayerState>();
        return state != null && state.IsCaught;
    }

    /// <summary>
    /// Steers the feet toward a destination along the pathfinder's route,
    /// opening any closed door in the way.
    /// </summary>
    private void MoveToward(Vector2 destination, float speed)
    {
        if (Time.time < pausedUntil)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        Vector2 feet = Feet;
        Vector2 step = pathfinder.GetNextStep(feet, destination);
        Vector2 direction = (step - feet).normalized;

        if (OpenDoorAhead(feet, direction))
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        rb.linearVelocity = direction * speed;
    }

    /// <summary>
    /// Opens a closed door just ahead, the way a player would: walking, it
    /// opens it and waits a moment; chasing, it bursts it and keeps going.
    /// True when it has stopped to wait.
    /// </summary>
    private bool OpenDoorAhead(Vector2 feet, Vector2 direction)
    {
        if (direction == Vector2.zero) return false;

        Vector2 size = body != null ? (Vector2)body.bounds.size : Vector2.one;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(doorLayers);

        int count = Physics2D.OverlapBox(feet + direction * doorProbeDistance, size, 0f, filter, doorHits);
        for (int i = 0; i < count; i++)
        {
            var door = doorHits[i].GetComponentInParent<Door>();
            if (door == null || door.IsOpen) continue;

            bool chasing = currentState.Value == State.Chase;
            if (!door.ServerOpenFrom(feet, burst: chasing)) continue;

            if (!chasing && doorPauseSeconds > 0f)
            {
                pausedUntil = Time.time + doorPauseSeconds;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Server only. Moves the monster out of a doorway that is shutting on it,
    /// along the axis through the door, toward the side it is nearer. Called
    /// by Door; without it the closed door would trap it.
    /// </summary>
    public void ServerPushClearOf(Bounds doorway, bool alongY, float clearance)
    {
        if (!IsServer) return;

        Bounds feet = body != null ? body.bounds : new Bounds(rb.position, Vector3.zero);
        Vector2 shift = Vector2.zero;

        if (alongY)
        {
            shift.y = feet.center.y < doorway.center.y
                ? doorway.min.y - clearance - feet.max.y
                : doorway.max.y + clearance - feet.min.y;
        }
        else
        {
            shift.x = feet.center.x < doorway.center.x
                ? doorway.min.x - clearance - feet.max.x
                : doorway.max.x + clearance - feet.min.x;
        }

        rb.position += shift;
        transform.position = rb.position;
        rb.linearVelocity = Vector2.zero;
    }

    private Transform FindVisiblePlayer(float radius)
    {
        Transform closest = null;
        float closestDistance = float.MaxValue;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            var playerObject = client.PlayerObject;
            if (playerObject == null) continue;

            float distance = Vector2.Distance(rb.position, playerObject.transform.position);
            if (distance > radius || distance >= closestDistance) continue;
            if (IsHiding(playerObject.transform) || IsOutOfPlay(playerObject.transform)) continue;
            if (!HasLineOfSight(playerObject.transform)) continue;

            closest = playerObject.transform;
            closestDistance = distance;
        }

        return closest;
    }

    private bool HasLineOfSight(Transform target)
    {
        Vector2 origin = rb.position;
        Vector2 toTarget = (Vector2)target.position - origin;
        RaycastHit2D hit = Physics2D.Raycast(origin, toTarget.normalized, toTarget.magnitude, sightBlockers);
        return hit.collider == null;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(transform.position, loseInterestRadius);

        if (pathfinder is AStarPathfinder astar && astar.Path.Count > 0)
        {
            // Red: the whole route; white: the point it is heading for now.
            Gizmos.color = Color.red;
            Vector3 previous = Feet;
            for (int i = astar.PathIndex; i < astar.Path.Count; i++)
            {
                Gizmos.DrawLine(previous, astar.Path[i]);
                previous = astar.Path[i];
            }
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(astar.Path[astar.PathIndex], 0.2f);

            // Yellow: the fixed points squaring it up through doorways.
            Gizmos.color = Color.yellow;
            for (int i = astar.PathIndex; i < astar.Path.Count; i++)
            {
                if (astar.IsDoorwayPoint(i)) Gizmos.DrawWireCube(astar.Path[i], Vector3.one * 0.3f);
            }
        }

        if (waypoints == null) return;
        Gizmos.color = Color.cyan;
        for (int i = 0; i < waypoints.Length; i++)
        {
            if (waypoints[i] == null) continue;
            Gizmos.DrawWireCube(waypoints[i].position, Vector3.one * 0.3f);
            Transform next = waypoints[(i + 1) % waypoints.Length];
            if (next != null) Gizmos.DrawLine(waypoints[i].position, next.position);
        }
    }
}
