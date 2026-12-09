using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// The house as a grid of walkable cells, and A* over it. See
/// Docs/Monster AI.md.
///
/// One cell per tile. A cell is walkable when it has floor and nothing in
/// <see cref="blockers"/> overlaps it — so the Walls tilemap's collider is the
/// map, and anything later put on an Obstacles layer joins it without code.
/// Doors are not blockers: a doorway is walkable, and the monster deals with
/// a closed door when it gets there.
///
/// Server only in practice — only the host moves the monster. Built once, on
/// first use, because the house does not change during a round.
/// </summary>
public class NavGrid : MonoBehaviour
{
    public static NavGrid Instance { get; private set; }

    [Tooltip("Tilemaps whose tiles count as floor. A cell with no floor is never " +
             "walkable, which keeps paths out of the empty space around the house.")]
    [SerializeField] private Tilemap[] floorTilemaps;

    [Tooltip("Layers that block walking: Walls, plus an Obstacles layer for props " +
             "if you add one. Not doors, and not Interactable.")]
    [SerializeField] private LayerMask blockers;

    [Tooltip("Width of the walker, in world units. A cell is walkable only if a " +
             "square this size fits in it. Keep it at or under the tile size, " +
             "or one-tile corridors close up.")]
    [SerializeField, Range(0.1f, 1f)] private float agentSize = 0.9f;

    [Header("Debug")]
    [Tooltip("Draw walkable cells (green) and blocked floor (red) when selected.")]
    [SerializeField] private bool drawCells = true;

    private const float Diagonal = 1.41421356f;

    private Tilemap reference;
    private BoundsInt bounds;
    private bool[] walkable;
    private ContactFilter2D blockerFilter;

    // A* scratch, reused between searches. A search stamps the cells it
    // touches instead of clearing the arrays, so each one costs only the
    // cells it visits.
    private float[] gScore;
    private int[] cameFrom;
    private int[] visitedStamp;
    private int[] closedStamp;
    private int stamp;
    private readonly MinHeap open = new MinHeap();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("A second NavGrid in the scene was ignored.", this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public bool IsBuilt => walkable != null;

    /// <summary>The tilemap whose cells this grid uses — for converting world points to cells.</summary>
    public Tilemap CellLayout => floorTilemaps != null && floorTilemaps.Length > 0 ? floorTilemaps[0] : null;

    /// <summary>Scans every floor cell against the blockers. Runs on first use.</summary>
    [ContextMenu("Rebuild")]
    public void Build()
    {
        if (floorTilemaps == null || floorTilemaps.Length == 0 || floorTilemaps[0] == null)
        {
            Debug.LogError("NavGrid: assign at least one floor tilemap.", this);
            return;
        }

        reference = floorTilemaps[0];

        bounds = reference.cellBounds;
        foreach (Tilemap map in floorTilemaps)
        {
            if (map == null || map == reference) continue;
            map.CompressBounds();
            bounds = Union(bounds, map.cellBounds);
        }

        blockerFilter = new ContactFilter2D { useTriggers = false };
        blockerFilter.SetLayerMask(blockers);

        // Colliders may not have caught up with transforms placed this frame.
        Physics2D.SyncTransforms();

        int count = bounds.size.x * bounds.size.y;
        walkable = new bool[count];
        gScore = new float[count];
        cameFrom = new int[count];
        visitedStamp = new int[count];
        closedStamp = new int[count];
        stamp = 0;

        var hits = new Collider2D[1];
        Vector2 box = Vector2.one * agentSize;
        int walkableCount = 0;

        for (int y = 0; y < bounds.size.y; y++)
        {
            for (int x = 0; x < bounds.size.x; x++)
            {
                var cell = new Vector3Int(bounds.xMin + x, bounds.yMin + y, 0);
                if (!HasFloor(cell)) continue;

                Vector2 center = reference.GetCellCenterWorld(cell);
                bool free = Physics2D.OverlapBox(center, box, 0f, blockerFilter, hits) == 0;

                walkable[x + y * bounds.size.x] = free;
                if (free) walkableCount++;
            }
        }

        Debug.Log($"NavGrid: {bounds.size.x}x{bounds.size.y} cells, {walkableCount} walkable.", this);
    }

    /// <summary>
    /// Fills <paramref name="path"/> with world points from near
    /// <paramref name="from"/> to <paramref name="to"/>, the last point being
    /// <paramref name="to"/> itself when it is reachable. False if no route
    /// exists.
    /// </summary>
    public bool TryFindPath(Vector2 from, Vector2 to, List<Vector2> path)
    {
        path.Clear();
        if (!IsBuilt) Build();
        if (!IsBuilt) return false;

        if (!TryNearestWalkable(from, out int start)) return false;
        bool goalExact = TryIndex(to, out int goalIndex) && walkable[goalIndex];
        if (!goalExact && !TryNearestWalkable(to, out goalIndex)) return false;

        if (!Search(start, goalIndex)) return false;

        // Walk back from the goal, then reverse into start-to-goal order.
        for (int i = goalIndex; i != start; i = cameFrom[i]) path.Add(CenterOf(i));
        path.Reverse();

        // End on the real target rather than its cell's center, so the walker
        // arrives where it was sent.
        if (goalExact)
        {
            if (path.Count > 0) path[path.Count - 1] = to;
            else path.Add(to);
        }
        else if (path.Count == 0)
        {
            path.Add(CenterOf(goalIndex));
        }

        return true;
    }

    /// <summary>True if the point's cell exists and is walkable.</summary>
    public bool IsWalkable(Vector2 world)
    {
        if (!IsBuilt) Build();
        return IsBuilt && TryIndex(world, out int index) && walkable[index];
    }

    /// <summary>
    /// The middle of the open gap a point stands in, measured across the
    /// direction of travel — the center of a doorway's width — and how wide
    /// the gap is. Walks out from the point's cell both ways while cells stay
    /// walkable.
    /// </summary>
    public Vector2 CenterOfOpening(Vector2 world, bool travelAlongY, out float width)
    {
        width = 1f;
        if (!IsBuilt) Build();
        if (!IsBuilt || !TryIndex(world, out int index) || !walkable[index]) return world;

        Vector3Int cell = reference.WorldToCell(world);
        Vector3Int step = travelAlongY ? Vector3Int.right : Vector3Int.up;
        const int maxReach = 6;

        Vector3Int low = cell, high = cell;
        for (int i = 0; i < maxReach && IsWalkableCell(low - step); i++) low -= step;
        for (int i = 0; i < maxReach && IsWalkableCell(high + step); i++) high += step;

        Vector2 lowCenter = reference.GetCellCenterWorld(low);
        Vector2 highCenter = reference.GetCellCenterWorld(high);
        Vector2 middle = (lowCenter + highCenter) * 0.5f;

        // Edge to edge: the outermost centers plus half a cell each side.
        width = Vector2.Distance(lowCenter, highCenter) + 1f;

        // Keep the point's own position along the direction of travel.
        return travelAlongY ? new Vector2(middle.x, world.y) : new Vector2(world.x, middle.y);
    }

    private bool IsWalkableCell(Vector3Int cell) => TryIndex(cell, out int index) && walkable[index];

    /// <summary>The grid cell a world point is in.</summary>
    public Vector3Int CellOf(Vector2 world) => CellLayout.WorldToCell(world);

    /// <summary>The world-space middle of a cell.</summary>
    public Vector2 CenterOfCell(Vector3Int cell) => CellLayout.GetCellCenterWorld(cell);

    /// <summary>True if the cell exists and is walkable.</summary>
    public bool IsWalkable(Vector3Int cell)
    {
        if (!IsBuilt) Build();
        return IsBuilt && IsWalkableCell(cell);
    }

    /// <summary>The walkable cell nearest a point, a few rings out at most.</summary>
    public bool TryNearestWalkableCell(Vector2 world, out Vector3Int cell)
    {
        cell = default;
        if (!IsBuilt) Build();
        if (!IsBuilt || !TryNearestWalkable(world, out int index)) return false;
        cell = new Vector3Int(bounds.xMin + index % bounds.size.x, bounds.yMin + index / bounds.size.x, 0);
        return true;
    }

    // Each turn costs this much on top of a step: far less than a step, so
    // the path is always as short as possible, and among the shortest it
    // takes the one with the fewest turns.
    private const float TurnCost = 0.001f;

    private static readonly Vector3Int[] Steps =
        { Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left };

    /// <summary>
    /// The root trail's route: walkable cells from start to goal, both
    /// included, moving in 4 directions only. Shortest first, then fewest
    /// turns, so it runs straight instead of zigzagging. Doors are walkable
    /// here as everywhere, open or closed. False if no route exists.
    ///
    /// <paramref name="alsoOpen"/> cells count as walkable for this search
    /// only — the tree the trail runs into. Null for none.
    ///
    /// Searches (cell, direction arrived from) pairs, since the cost of the
    /// next step depends on whether it turns. Allocates per call — it runs
    /// once per capture, not every frame.
    /// </summary>
    public bool TryFindTrail(Vector3Int start, Vector3Int goal, List<Vector3Int> cells,
                             ICollection<Vector3Int> alsoOpen = null)
    {
        cells.Clear();
        if (!IsBuilt) Build();
        if (!IsBuilt || !TryIndex(start, out int startIndex) || !TryIndex(goal, out int goalIndex)) return false;

        int width = bounds.size.x;
        int count = walkable.Length;

        var passable = (bool[])walkable.Clone();
        if (alsoOpen != null)
        {
            foreach (Vector3Int extra in alsoOpen)
            {
                if (TryIndex(extra, out int index)) passable[index] = true;
            }
        }
        if (!passable[startIndex] || !passable[goalIndex]) return false;

        // State = cell * 5 + direction; direction 4 means "no step yet".
        var cost = new float[count * 5];
        var parent = new int[count * 5];
        var closed = new bool[count * 5];
        for (int i = 0; i < cost.Length; i++) cost[i] = float.MaxValue;

        var heap = new MinHeap();
        int first = startIndex * 5 + 4;
        cost[first] = 0f;
        parent[first] = -1;
        heap.Push(first, 0f);

        int gx = goalIndex % width, gy = goalIndex / width;
        int found = -1;

        while (heap.Count > 0)
        {
            int state = heap.Pop();
            if (closed[state]) continue;
            closed[state] = true;

            int cell = state / 5, arrivedBy = state % 5;
            if (cell == goalIndex)
            {
                found = state;
                break;
            }

            int cx = cell % width, cy = cell / width;
            for (int direction = 0; direction < 4; direction++)
            {
                int nx = cx + Steps[direction].x, ny = cy + Steps[direction].y;
                if (nx < 0 || ny < 0 || nx >= width || ny >= bounds.size.y) continue;

                int next = nx + ny * width;
                if (!passable[next]) continue;

                int nextState = next * 5 + direction;
                if (closed[nextState]) continue;

                bool turns = arrivedBy != 4 && arrivedBy != direction;
                float nextCost = cost[state] + 1f + (turns ? TurnCost : 0f);
                if (nextCost >= cost[nextState]) continue;

                cost[nextState] = nextCost;
                parent[nextState] = state;
                heap.Push(nextState, nextCost + Mathf.Abs(nx - gx) + Mathf.Abs(ny - gy));
            }
        }

        if (found < 0) return false;

        for (int state = found; state >= 0; state = parent[state])
        {
            int cell = state / 5;
            cells.Add(new Vector3Int(bounds.xMin + cell % width, bounds.yMin + cell / width, 0));
        }
        cells.Reverse();
        return true;
    }

    /// <summary>
    /// True if a walker can go straight from a to b without touching a
    /// blocker — used to smooth the grid path into straight lines.
    /// </summary>
    public bool IsClearLine(Vector2 a, Vector2 b)
    {
        Vector2 delta = b - a;
        float distance = delta.magnitude;
        if (distance < 0.001f) return true;

        var hits = new RaycastHit2D[1];
        return Physics2D.BoxCast(a, Vector2.one * agentSize, 0f, delta / distance,
                                 blockerFilter, hits, distance) == 0;
    }

    private bool Search(int start, int goal)
    {
        stamp++;
        open.Clear();

        int width = bounds.size.x;
        int height = bounds.size.y;
        int gx = goal % width, gy = goal / width;

        Visit(start, start, 0f);
        open.Push(start, Heuristic(start % width, start / width, gx, gy));

        while (open.Count > 0)
        {
            int current = open.Pop();
            if (current == goal) return true;
            if (closedStamp[current] == stamp) continue;
            closedStamp[current] = stamp;

            int cx = current % width, cy = current / width;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;

                    int nx = cx + dx, ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;

                    int next = nx + ny * width;
                    if (!walkable[next] || closedStamp[next] == stamp) continue;

                    bool diagonal = dx != 0 && dy != 0;

                    // No cutting corners: a diagonal step needs both of the
                    // straight cells beside it open, or the walker clips the
                    // wall corner and sticks.
                    if (diagonal && (!walkable[cx + dx + cy * width] || !walkable[cx + (cy + dy) * width]))
                        continue;

                    float cost = gScore[current] + (diagonal ? Diagonal : 1f);
                    if (visitedStamp[next] == stamp && cost >= gScore[next]) continue;

                    Visit(next, current, cost);
                    open.Push(next, cost + Heuristic(nx, ny, gx, gy));
                }
            }
        }

        return false;
    }

    private void Visit(int cell, int parent, float cost)
    {
        visitedStamp[cell] = stamp;
        gScore[cell] = cost;
        cameFrom[cell] = parent;
    }

    /// <summary>Octile distance: the exact cost on an open 8-way grid, so A* stays optimal.</summary>
    private static float Heuristic(int x, int y, int gx, int gy)
    {
        int dx = Mathf.Abs(x - gx), dy = Mathf.Abs(y - gy);
        return Mathf.Max(dx, dy) + (Diagonal - 1f) * Mathf.Min(dx, dy);
    }

    /// <summary>
    /// The walkable cell nearest a point, searching outward a few rings. A
    /// walker hugging a wall, or a target standing in one, still gets a path.
    /// </summary>
    private bool TryNearestWalkable(Vector2 world, out int index)
    {
        Vector3Int cell = reference.WorldToCell(world);
        const int maxRing = 3;

        for (int ring = 0; ring <= maxRing; ring++)
        {
            int best = -1;
            float bestDistance = float.MaxValue;

            for (int dy = -ring; dy <= ring; dy++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
                    if (!TryIndex(new Vector3Int(cell.x + dx, cell.y + dy, 0), out int candidate)) continue;
                    if (!walkable[candidate]) continue;

                    float distance = (CenterOf(candidate) - world).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = candidate;
                    }
                }
            }

            if (best >= 0)
            {
                index = best;
                return true;
            }
        }

        index = -1;
        return false;
    }

    private bool TryIndex(Vector2 world, out int index) => TryIndex(reference.WorldToCell(world), out index);

    private bool TryIndex(Vector3Int cell, out int index)
    {
        int x = cell.x - bounds.xMin, y = cell.y - bounds.yMin;
        if (x < 0 || y < 0 || x >= bounds.size.x || y >= bounds.size.y)
        {
            index = -1;
            return false;
        }
        index = x + y * bounds.size.x;
        return true;
    }

    private Vector2 CenterOf(int index)
    {
        var cell = new Vector3Int(bounds.xMin + index % bounds.size.x, bounds.yMin + index / bounds.size.x, 0);
        return reference.GetCellCenterWorld(cell);
    }

    private bool HasFloor(Vector3Int cell)
    {
        foreach (Tilemap map in floorTilemaps)
        {
            if (map != null && map.HasTile(cell)) return true;
        }
        return false;
    }

    private static BoundsInt Union(BoundsInt a, BoundsInt b)
    {
        Vector3Int min = Vector3Int.Min(a.min, b.min);
        Vector3Int max = Vector3Int.Max(a.max, b.max);
        return new BoundsInt(min, max - min);
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawCells) return;

        // Built here too so the grid can be checked without entering play mode.
        if (!IsBuilt) Build();
        if (!IsBuilt) return;

        Vector3 size = Vector3.one * 0.8f;
        for (int i = 0; i < walkable.Length; i++)
        {
            var cell = new Vector3Int(bounds.xMin + i % bounds.size.x, bounds.yMin + i / bounds.size.x, 0);
            if (!HasFloor(cell)) continue;

            Gizmos.color = walkable[i] ? new Color(0.3f, 1f, 0.4f, 0.35f) : new Color(1f, 0.25f, 0.2f, 0.5f);
            Gizmos.DrawWireCube(reference.GetCellCenterWorld(cell), size);
        }
    }

    /// <summary>A binary min-heap of cell indices by priority. Duplicates are fine; stale ones are skipped on pop.</summary>
    private class MinHeap
    {
        private readonly List<int> items = new List<int>();
        private readonly List<float> priorities = new List<float>();

        public int Count => items.Count;

        public void Clear()
        {
            items.Clear();
            priorities.Clear();
        }

        public void Push(int item, float priority)
        {
            items.Add(item);
            priorities.Add(priority);

            int i = items.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (priorities[parent] <= priorities[i]) break;
                Swap(i, parent);
                i = parent;
            }
        }

        public int Pop()
        {
            int top = items[0];
            int last = items.Count - 1;

            items[0] = items[last];
            priorities[0] = priorities[last];
            items.RemoveAt(last);
            priorities.RemoveAt(last);

            int i = 0;
            while (true)
            {
                int left = i * 2 + 1, right = left + 1, smallest = i;
                if (left < items.Count && priorities[left] < priorities[smallest]) smallest = left;
                if (right < items.Count && priorities[right] < priorities[smallest]) smallest = right;
                if (smallest == i) break;
                Swap(i, smallest);
                i = smallest;
            }

            return top;
        }

        private void Swap(int a, int b)
        {
            (items[a], items[b]) = (items[b], items[a]);
            (priorities[a], priorities[b]) = (priorities[b], priorities[a]);
        }
    }
}
