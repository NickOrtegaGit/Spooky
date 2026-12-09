using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Hides chosen tilemap layers inside a polygon while the local player is in
/// one room. For a neighbour's wall top that overhangs this room's floor:
/// the room's polygon has to keep the floor, so it cannot leave the wall out,
/// but from inside this room that wall is the far side of the wall and should
/// not be drawn. See Docs/House Layout.md.
///
/// Put it on a CHILD of the Room, with its own PolygonCollider2D traced over
/// the tiles to hide. The collider is only a shape to edit — it is switched
/// off at runtime, so it never touches physics or room tracking. A tile is
/// hidden when its center is inside the polygon.
///
/// Purely local: each client hides based on its own player's room.
/// </summary>
[RequireComponent(typeof(PolygonCollider2D))]
public class RoomHideZone : MonoBehaviour
{
    [Tooltip("The room this applies in. Empty: the Room on a parent.")]
    [SerializeField] private Room room;

    [Tooltip("Tilemaps to hide inside the polygon, e.g. OverheadLow.")]
    [SerializeField] private List<Tilemap> layers = new List<Tilemap>();

    private static readonly List<RoomHideZone> active = new List<RoomHideZone>();

    private readonly List<(Tilemap layer, Vector3Int cell)> cells = new List<(Tilemap, Vector3Int)>();
    private readonly HashSet<(Tilemap, Vector3Int)> cellSet = new HashSet<(Tilemap, Vector3Int)>();
    private bool hiding;

    /// <summary>
    /// True while some zone is hiding this cell. OverheadFader asks before it
    /// sets a tile's alpha, so the fade never brings a hidden tile back.
    /// </summary>
    public static bool IsHidden(Tilemap layer, Vector3Int cell)
    {
        foreach (RoomHideZone zone in active)
        {
            if (zone.cellSet.Contains((layer, cell))) return true;
        }
        return false;
    }

    private void Awake()
    {
        if (room == null) room = GetComponentInParent<Room>();

        var shape = GetComponent<PolygonCollider2D>();
        CollectCells(shape);

        // Only a shape: off so it never registers as a trigger, and never as
        // the Room's own polygon.
        shape.enabled = false;

        if (room == null) Debug.LogWarning($"RoomHideZone '{name}' has no Room.", this);
    }

    private void CollectCells(PolygonCollider2D shape)
    {
        var polygons = new List<Vector2[]>();
        for (int path = 0; path < shape.pathCount; path++)
        {
            Vector2[] points = shape.GetPath(path);
            for (int i = 0; i < points.Length; i++) points[i] = transform.TransformPoint(points[i] + shape.offset);
            polygons.Add(points);
        }

        // From the points, not shape.bounds: the collider may not be synced
        // into physics yet this early.
        var bounds = new Bounds(polygons.Count > 0 && polygons[0].Length > 0 ? polygons[0][0] : (Vector2)transform.position, Vector3.zero);
        foreach (Vector2[] polygon in polygons)
        {
            foreach (Vector2 point in polygon) bounds.Encapsulate(point);
        }

        foreach (Tilemap layer in layers)
        {
            if (layer == null) continue;

            Vector3Int min = layer.WorldToCell(bounds.min);
            Vector3Int max = layer.WorldToCell(bounds.max);

            for (int x = min.x; x <= max.x; x++)
            {
                for (int y = min.y; y <= max.y; y++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    if (!layer.HasTile(cell)) continue;
                    if (!InsideAny(polygons, layer.GetCellCenterWorld(cell))) continue;

                    // Tiles from a sprite sheet lock their color, which makes
                    // SetColor do nothing.
                    layer.RemoveTileFlags(cell, TileFlags.LockColor);
                    cells.Add((layer, cell));
                    cellSet.Add((layer, cell));
                }
            }
        }
    }

    private static bool InsideAny(List<Vector2[]> polygons, Vector2 point)
    {
        foreach (Vector2[] polygon in polygons)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[j];
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }
            if (inside) return true;
        }
        return false;
    }

    private void LateUpdate()
    {
        RoomTracker tracker = RoomTracker.Instance;
        bool shouldHide = room != null && tracker != null && tracker.CurrentRoom == room;
        if (shouldHide == hiding) return;

        hiding = shouldHide;
        if (hiding) active.Add(this);
        else active.Remove(this);

        foreach ((Tilemap layer, Vector3Int cell) in cells)
        {
            if (layer == null) continue;

            // Leaving, another zone may still be hiding the same tile.
            float alpha = hiding || IsHidden(layer, cell) ? 0f : 1f;
            Color color = layer.GetColor(cell);
            color.a = alpha;
            layer.SetColor(cell, color);
        }
    }

    private void OnDisable()
    {
        if (!hiding) return;
        hiding = false;
        active.Remove(this);

        foreach ((Tilemap layer, Vector3Int cell) in cells)
        {
            if (layer == null || IsHidden(layer, cell)) continue;
            Color color = layer.GetColor(cell);
            color.a = 1f;
            layer.SetColor(cell, color);
        }
    }

    private void OnDrawGizmos()
    {
        var shape = GetComponent<PolygonCollider2D>();
        if (shape == null) return;

        Gizmos.color = new Color(1f, 0.35f, 0.2f, 0.9f);
        for (int path = 0; path < shape.pathCount; path++)
        {
            Vector2[] points = shape.GetPath(path);
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 from = transform.TransformPoint(points[i] + shape.offset);
                Vector3 to = transform.TransformPoint(points[(i + 1) % points.Length] + shape.offset);
                Gizmos.DrawLine(from, to);
            }
        }
    }
}
