using System.Collections.Generic;
using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// The root trail a captured player travels along to the CaptureTree, grown
/// tile by tile and left behind for a while as a sign for the team. See
/// Docs/Capture and Rescue.md.
///
/// The host plans the route (NavGrid.TryFindTrail) and sends it once; every
/// client grows the same tiles on the same clock. On the captured player's
/// own screen, the camera follows the trail's head and rooms are revealed as
/// it passes through them.
///
/// Put it on its own Tilemap, a child of the same Grid as the floor, with a
/// NetworkObject. One per scene.
/// </summary>
[RequireComponent(typeof(Tilemap))]
public class CaptureTrail : NetworkBehaviour
{
    public static CaptureTrail Instance { get; private set; }

    [Header("Pieces")]
    [SerializeField] private TileBase horizontal;
    [SerializeField] private TileBase vertical;

    [Tooltip("Connects up and right: └")]
    [SerializeField] private TileBase cornerUpRight;

    [Tooltip("Connects up and left: ┘")]
    [SerializeField] private TileBase cornerUpLeft;

    [Tooltip("Connects down and right: ┌")]
    [SerializeField] private TileBase cornerDownRight;

    [Tooltip("Connects down and left: ┐")]
    [SerializeField] private TileBase cornerDownLeft;

    [Tooltip("The first and last tile — where it bursts out by the monster " +
             "and where it ends by the tree. Empty: a straight piece.")]
    [SerializeField] private TileBase end;

    [Header("Timing")]
    [Tooltip("Seconds for the trail to grow one tile. Fixed per tile, so a " +
             "capture across the map is a long ride — tune it so it does not drag.")]
    [SerializeField, Min(0.005f)] private float secondsPerTile = 0.06f;

    [Tooltip("Seconds the whole trail stays once it has reached the tree.")]
    [SerializeField, Min(0f)] private float lifetimeSeconds = 25f;

    [Tooltip("Seconds it takes to fade away — at the end of its lifetime, or " +
             "at once when someone else is captured.")]
    [SerializeField, Min(0.01f)] private float fadeSeconds = 2f;

    [Header("Look")]
    [Tooltip("Multiplies the tiles. With an unlit material the trail ignores " +
             "the dark; lower the alpha (and color) for a faint glow.")]
    [SerializeField] private Color tint = new Color(1f, 1f, 1f, 0.75f);

    private class Trail
    {
        public Vector3Int[] cells;
        public double startTime;
        public float secondsPerTile;
        public ulong capturedClientId;
        public int placed;
        public double fadeStartTime = -1;
        public bool cleared;

        public double GrownTime => startTime + cells.Length * secondsPerTile;
    }

    private Tilemap tilemap;
    private readonly List<Trail> trails = new List<Trail>();

    // Which trail drew each cell last; where two trails cross, the newer
    // one owns the tile and the older one's fade leaves it alone.
    private readonly Dictionary<Vector3Int, Trail> owner = new Dictionary<Vector3Int, Trail>();

    private Transform head;
    private CinemachineCamera followCamera;
    private bool followingHead;

    /// <summary>Seconds per tile, as the host has it.</summary>
    public float SecondsPerTile => secondsPerTile;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"Two CaptureTrails: '{Instance.name}' and '{name}'. Using the first.", this);
            return;
        }
        Instance = this;

        tilemap = GetComponent<Tilemap>();
        head = new GameObject("TrailHead").transform;
        head.SetParent(transform, false);
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    /// <summary>
    /// Server only. Plans the route from where the monster stands to the
    /// trail end and starts it on every client. Returns the seconds until it
    /// reaches the end, or -1 if there is no route.
    /// </summary>
    public float ServerStart(Bounds monsterFeet, Vector2 end, ulong capturedClientId)
    {
        if (!IsServer || NavGrid.Instance == null) return -1f;

        NavGrid grid = NavGrid.Instance;
        if (!TryStartCell(grid, monsterFeet, out Vector3Int start)) return -1f;

        // The tree itself does not block the trail: it runs into it.
        HashSet<Vector3Int> treeCells = TreeCells(grid);

        Vector3Int goal = grid.CellOf(end);
        if (!grid.IsWalkable(goal) && !treeCells.Contains(goal))
        {
            Debug.LogWarning("CaptureTrail: the trail end is not on a walkable cell — " +
                             "using the nearest one. Move it onto open floor.", this);
            if (!grid.TryNearestWalkableCell(end, out goal)) return -1f;
        }

        var cells = new List<Vector3Int>();
        if (!grid.TryFindTrail(start, goal, cells, treeCells))
        {
            Debug.LogWarning($"CaptureTrail: no route from {start} to {goal}.", this);
            return -1f;
        }

        // Packed x, y, x, y — plain ints serialize everywhere.
        var packed = new int[cells.Count * 2];
        for (int i = 0; i < cells.Count; i++)
        {
            packed[i * 2] = cells[i].x;
            packed[i * 2 + 1] = cells[i].y;
        }

        StartTrailRpc(packed, NetworkManager.ServerTime.Time, secondsPerTile, capturedClientId);
        return cells.Count * secondsPerTile;
    }

    /// <summary>
    /// Every cell the CaptureTree's solid colliders cover. Its HangSpots are
    /// triggers, so they are not counted.
    /// </summary>
    private static HashSet<Vector3Int> TreeCells(NavGrid grid)
    {
        var treeCells = new HashSet<Vector3Int>();
        if (CaptureTree.Instance == null) return treeCells;

        foreach (Collider2D part in CaptureTree.Instance.GetComponentsInChildren<Collider2D>())
        {
            if (part.isTrigger) continue;

            Vector3Int min = grid.CellOf(part.bounds.min);
            Vector3Int max = grid.CellOf(part.bounds.max);
            for (int x = min.x; x <= max.x; x++)
            {
                for (int y = min.y; y <= max.y; y++) treeCells.Add(new Vector3Int(x, y, 0));
            }
        }
        return treeCells;
    }

    /// <summary>
    /// Of the cells the monster stands on and the ring around them: the
    /// nearest walkable one it is NOT on, so the trail does not start
    /// sloppily under its feet. If it is boxed in, the nearest walkable one
    /// it is on.
    /// </summary>
    private static bool TryStartCell(NavGrid grid, Bounds feet, out Vector3Int start)
    {
        Vector2 center = feet.center;
        Vector3Int min = grid.CellOf(feet.min);
        Vector3Int max = grid.CellOf(feet.max - new Vector3(0.001f, 0.001f));

        bool foundBeside = false, foundUnder = false;
        float bestBeside = float.MaxValue, bestUnder = float.MaxValue;
        Vector3Int beside = default, under = default;

        for (int x = min.x - 1; x <= max.x + 1; x++)
        {
            for (int y = min.y - 1; y <= max.y + 1; y++)
            {
                var cell = new Vector3Int(x, y, 0);
                if (!grid.IsWalkable(cell)) continue;

                bool isUnder = x >= min.x && x <= max.x && y >= min.y && y <= max.y;
                float distance = (grid.CenterOfCell(cell) - center).sqrMagnitude;

                if (isUnder && distance < bestUnder)
                {
                    bestUnder = distance;
                    under = cell;
                    foundUnder = true;
                }
                else if (!isUnder && distance < bestBeside)
                {
                    bestBeside = distance;
                    beside = cell;
                    foundBeside = true;
                }
            }
        }

        if (foundBeside) start = beside;
        else if (foundUnder) start = under;
        else return grid.TryNearestWalkableCell(center, out start);

        return true;
    }

    [Rpc(SendTo.Everyone)]
    private void StartTrailRpc(int[] packed, double startTime, float tileSeconds, ulong capturedClientId)
    {
        var cells = new Vector3Int[packed.Length / 2];
        for (int i = 0; i < cells.Length; i++) cells[i] = new Vector3Int(packed[i * 2], packed[i * 2 + 1], 0);
        if (cells.Length == 0) return;

        double now = Now();

        // Only one trail on the map: the last one starts fading now.
        foreach (Trail old in trails)
        {
            if (old.fadeStartTime < 0) old.fadeStartTime = now;
        }

        trails.Add(new Trail
        {
            cells = cells,
            startTime = startTime,
            secondsPerTile = tileSeconds,
            capturedClientId = capturedClientId,
        });
    }

    private double Now() => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

    private void Update()
    {
        double now = Now();

        for (int i = trails.Count - 1; i >= 0; i--)
        {
            Trail trail = trails[i];
            Grow(trail, now);

            if (trail.fadeStartTime < 0 && trail.placed == trail.cells.Length && now >= trail.GrownTime + lifetimeSeconds)
            {
                trail.fadeStartTime = now;
            }

            if (trail.fadeStartTime >= 0)
            {
                float alpha = 1f - (float)((now - trail.fadeStartTime) / fadeSeconds);
                SetAlpha(trail, Mathf.Clamp01(alpha));
                if (alpha <= 0f)
                {
                    Clear(trail);
                    trails.RemoveAt(i);
                }
            }
        }

        UpdateCamera(now);
    }

    private void Grow(Trail trail, double now)
    {
        if (trail.cleared) return;

        int due = Mathf.Clamp((int)((now - trail.startTime) / trail.secondsPerTile) + 1, 0, trail.cells.Length);
        if (now < trail.startTime) due = 0;

        for (; trail.placed < due; trail.placed++)
        {
            int index = trail.placed;
            Vector3Int cell = trail.cells[index];

            // An older trail still growing does not draw over a newer one.
            if (owner.TryGetValue(cell, out Trail drawnBy) && trails.IndexOf(drawnBy) > trails.IndexOf(trail)) continue;

            tilemap.SetTile(cell, PieceFor(trail.cells, index));
            tilemap.SetTileFlags(cell, TileFlags.None);
            tilemap.SetColor(cell, tint);
            owner[cell] = trail;
        }
    }

    /// <summary>The piece for a cell, from the cells before and after it.</summary>
    private TileBase PieceFor(Vector3Int[] cells, int index)
    {
        if (end != null && (index == 0 || index == cells.Length - 1)) return end;

        bool up = false, down = false, left = false, right = false;

        void Link(Vector3Int other)
        {
            Vector3Int step = other - cells[index];
            if (step == Vector3Int.up) up = true;
            else if (step == Vector3Int.down) down = true;
            else if (step == Vector3Int.left) left = true;
            else if (step == Vector3Int.right) right = true;
        }

        if (index > 0) Link(cells[index - 1]);
        if (index < cells.Length - 1) Link(cells[index + 1]);

        if (up && right) return cornerUpRight;
        if (up && left) return cornerUpLeft;
        if (down && right) return cornerDownRight;
        if (down && left) return cornerDownLeft;
        if (up || down) return vertical;
        return horizontal;
    }

    private void SetAlpha(Trail trail, float alpha)
    {
        Color color = tint;
        color.a *= alpha;

        for (int i = 0; i < trail.placed; i++)
        {
            Vector3Int cell = trail.cells[i];
            if (owner.TryGetValue(cell, out Trail drawnBy) && drawnBy == trail) tilemap.SetColor(cell, color);
        }
    }

    private void Clear(Trail trail)
    {
        trail.cleared = true;
        for (int i = 0; i < trail.placed; i++)
        {
            Vector3Int cell = trail.cells[i];
            if (!owner.TryGetValue(cell, out Trail drawnBy) || drawnBy != trail) continue;

            tilemap.SetTile(cell, null);
            owner.Remove(cell);
        }
    }

    /// <summary>
    /// The captured player's own screen: the camera and the room reveal
    /// follow the trail's head until the host puts them on the tree.
    /// </summary>
    private void UpdateCamera(double now)
    {
        PlayerState local = LocalPlayer();
        Trail mine = null;
        if (local != null && local.CurrentLife == PlayerState.Life.Captured)
        {
            for (int i = trails.Count - 1; i >= 0; i--)
            {
                if (trails[i].capturedClientId == local.OwnerClientId)
                {
                    mine = trails[i];
                    break;
                }
            }
        }

        if (mine == null)
        {
            if (followingHead) StopFollowing(local);
            return;
        }

        head.position = HeadPosition(mine, now);

        if (!followingHead)
        {
            if (followCamera == null) followCamera = FindFirstObjectByType<CinemachineCamera>();
            if (followCamera != null) followCamera.Follow = head;
            if (RoomTracker.Instance != null) RoomTracker.Instance.SetFocus(head);
            local.SetLightAnchor(head);
            followingHead = true;
        }
    }

    /// <summary>Between cell centers, smoothly, at the trail's growth rate.</summary>
    private Vector3 HeadPosition(Trail trail, double now)
    {
        NavGrid grid = NavGrid.Instance;
        Tilemap layout = grid != null && grid.CellLayout != null ? grid.CellLayout : tilemap;

        double progress = (now - trail.startTime) / trail.secondsPerTile;
        int last = trail.cells.Length - 1;
        if (progress <= 0) return layout.GetCellCenterWorld(trail.cells[0]);
        if (progress >= last) return layout.GetCellCenterWorld(trail.cells[last]);

        int from = (int)progress;
        float t = (float)(progress - from);
        return Vector3.Lerp(layout.GetCellCenterWorld(trail.cells[from]),
                            layout.GetCellCenterWorld(trail.cells[from + 1]), t);
    }

    private void StopFollowing(PlayerState local)
    {
        followingHead = false;
        if (local != null) local.SetLightAnchor(null);
        if (followCamera != null && local != null) followCamera.Follow = local.transform;
        if (RoomTracker.Instance != null) RoomTracker.Instance.SetFocus(null);
    }

    private static PlayerState LocalPlayer()
    {
        var nm = NetworkManager.Singleton;
        var playerObject = nm != null && nm.IsClient ? nm.LocalClient?.PlayerObject : null;
        return playerObject != null ? playerObject.GetComponent<PlayerState>() : null;
    }
}
