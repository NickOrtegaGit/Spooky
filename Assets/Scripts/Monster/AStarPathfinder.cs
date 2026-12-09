using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Steers along an A* path through the <see cref="NavGrid"/>, replacing
/// DirectPathfinder once the house has walls to go around.
///
/// Keeps its path between calls and only searches again when the target moves
/// to another cell (at most every <see cref="minReplanSeconds"/>) or the path
/// gets old. Each step it aims at the furthest point along the path it can
/// reach in a straight line, so the walker cuts across open rooms instead of
/// following the grid's staircase.
///
/// Doorways are the exception. Shortcutting through one skims the frame's
/// corner, and the walker snags on it. So where a path crosses a door it gets
/// two fixed points — square in front of the doorway and square behind it —
/// and the shortcut may aim at those but never past them. The walker lines
/// up, goes straight through the middle, then carries on.
/// </summary>
public class AStarPathfinder : IPathfinder
{
    private const float minReplanSeconds = 0.2f;
    private const float maxPathAgeSeconds = 1f;
    private const float reachedDistance = 0.3f;
    private const int lookahead = 8;

    // How far in front of and behind the doorway the fixed points sit,
    // measured from its edge. Far enough to line up square before entering.
    private const float doorApproach = 0.7f;

    // Roughly the walker's half-width: how far inside the doorway's sides it
    // must be to count as lined up.
    private const float laneInset = 0.4f;

    private readonly NavGrid grid;
    private readonly List<Vector2> path = new List<Vector2>();

    // Parallel to path: true for a doorway point the shortcut must not skip.
    private readonly List<bool> fixedPoint = new List<bool>();

    private int index;
    private bool hasPath;
    private Vector2 goal;
    private float plannedAt = float.NegativeInfinity;

    public AStarPathfinder(NavGrid grid)
    {
        this.grid = grid;
    }

    /// <summary>The current path, for gizmos. Empty when there is none.</summary>
    public IReadOnlyList<Vector2> Path => path;
    public int PathIndex => index;

    /// <summary>True for a doorway point the shortcut will not skip.</summary>
    public bool IsDoorwayPoint(int i) => i >= 0 && i < fixedPoint.Count && fixedPoint[i];

    public Vector2 GetNextStep(Vector2 from, Vector2 to)
    {
        float age = Time.time - plannedAt;
        bool goalMoved = (to - goal).sqrMagnitude > 0.25f;

        if (!hasPath || age >= maxPathAgeSeconds || (goalMoved && age >= minReplanSeconds))
        {
            goal = to;
            plannedAt = Time.time;
            hasPath = grid.TryFindPath(from, to, path);
            index = 0;
            fixedPoint.Clear();
            for (int i = 0; i < path.Count; i++) fixedPoint.Add(false);
            if (hasPath) AddDoorwayPoints(from);
        }

        // No route at all (target outside the house, or the walker is stuck
        // in a wall): heading straight at it is the least-bad guess.
        if (!hasPath || path.Count == 0) return to;

        // The last point is the target itself, kept up to date between
        // searches — unless the target is somewhere unwalkable, where the
        // path ends at the nearest open cell instead.
        if (grid.IsWalkable(to)) path[path.Count - 1] = to;

        while (index < path.Count - 1 && Vector2.Distance(from, path[index]) < reachedDistance) index++;

        // Skip ahead to the furthest point in a straight, clear line — but
        // never past a doorway point it has not reached yet.
        int furthest = Mathf.Min(path.Count - 1, index + lookahead);
        for (int i = index; i < furthest; i++)
        {
            if (fixedPoint[i])
            {
                furthest = i;
                break;
            }
        }
        for (int i = furthest; i > index; i--)
        {
            if (grid.IsClearLine(from, path[i]))
            {
                index = i;
                break;
            }
        }

        return path[index];
    }

    /// <summary>
    /// Replaces each stretch of path that crosses a doorway with a point
    /// square in front of it and one square behind, both fixed.
    /// </summary>
    private void AddDoorwayPoints(Vector2 from)
    {
        foreach (Door door in Door.All)
        {
            if (door == null) continue;

            Bounds doorway = door.DoorwayBounds;
            if (doorway.size == Vector3.zero) continue;

            bool alongY = door.PassesAlongY;
            Vector2 axis = alongY ? Vector2.up : Vector2.right;

            // The run of path points in the doorway. Grown half a tile along
            // the way through, so a row of cell centers always lands inside
            // however the door's collider sits on the grid.
            Bounds crossing = doorway;
            crossing.Expand(alongY ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f));

            int first = -1, last = -1;
            for (int i = 0; i < path.Count; i++)
            {
                if (!Inside(crossing, path[i])) continue;
                if (first < 0) first = i;
                last = i;
            }
            if (first < 0) continue;

            // The line through the doorway. Across it: the door's marker tile,
            // painted in the middle of the doorway — or, for a door placed by
            // hand, the middle of the open cells the path uses (not the
            // collider, whose center can sit up the wall above the gap).
            // Along it: the middle of the path's cells in the doorway.
            Vector2 sum = Vector2.zero;
            float minDepth = float.MaxValue, maxDepth = float.MinValue;
            for (int i = first; i <= last; i++)
            {
                sum += path[i];
                float depth = Vector2.Dot(path[i], axis);
                minDepth = Mathf.Min(minDepth, depth);
                maxDepth = Mathf.Max(maxDepth, depth);
            }
            Vector2 center = grid.CenterOfOpening(sum / (last - first + 1), alongY, out float openingWidth);
            if (door.Marker.HasValue)
            {
                Vector2 across = alongY ? Vector2.right : Vector2.up;
                center += across * Vector2.Dot(door.Marker.Value - center, across);
            }
            float centerDepth = Vector2.Dot(center, axis);
            float halfDepth = (maxDepth - minDepth) * 0.5f + 0.5f + doorApproach;
            center += axis * ((minDepth + maxDepth) * 0.5f - centerDepth);

            // Which way it goes through: toward where the path continues
            // after the doorway. More reliable than where it came from, which
            // is the walker itself when it is already in the doorway.
            Vector2 after = last + 1 < path.Count ? path[last + 1] : path[last];
            float exitSide = Mathf.Sign(Vector2.Dot(after - center, axis));
            if (exitSide == 0f)
            {
                exitSide = -Mathf.Sign(Vector2.Dot((first > 0 ? path[first - 1] : from) - center, axis));
                if (exitSide == 0f) exitSide = 1f;
            }

            Vector2 inFront = center - axis * (exitSide * halfDepth);
            Vector2 behind = center + axis * (exitSide * halfDepth);

            // Never hand the walker a line through a wall: if the squared-up
            // route is not clear, keep the grid's own route for this door.
            if (!grid.IsWalkable(behind) || !grid.IsClearLine(center, behind)) continue;

            // Skip the front point if it is already lined up in the doorway's
            // lane — standing in it, or square in front — or a re-plan there
            // would send it back out to line up again. The lane is narrower
            // than the doorway by about a body width, so "lined up" means
            // clear of both sides of the frame.
            Bounds lane = new Bounds(center, alongY
                ? new Vector3(openingWidth, 0f, 0f)
                : new Vector3(0f, openingWidth, 0f));
            lane.Expand(alongY
                ? new Vector3(-laneInset * 2f, doorApproach * 2f, 0f)
                : new Vector3(doorApproach * 2f, -laneInset * 2f, 0f));
            bool needsFront = !Inside(lane, from)
                              && grid.IsWalkable(inFront)
                              && grid.IsClearLine(inFront, center);

            // The target is in the doorway itself (a player standing in it):
            // go to them, not out the far side.
            bool goalInDoorway = last == path.Count - 1;
            Vector2 goalPoint = path[path.Count - 1];

            int removeCount = last - first + 1;
            path.RemoveRange(first, removeCount);
            fixedPoint.RemoveRange(first, removeCount);

            int insertAt = first;
            if (needsFront)
            {
                path.Insert(insertAt, inFront);
                fixedPoint.Insert(insertAt, true);
                insertAt++;
            }
            path.Insert(insertAt, goalInDoorway ? goalPoint : behind);
            fixedPoint.Insert(insertAt, !goalInDoorway);
        }
    }

    private static bool Inside(Bounds b, Vector2 p) =>
        p.x >= b.min.x && p.x <= b.max.x && p.y >= b.min.y && p.y <= b.max.y;
}
