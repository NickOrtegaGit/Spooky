using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Clips the monster to the room you are in, cut at each doorway's line: as
/// it walks out of your room, the part of it past the doorway disappears
/// while the rest stays visible — it walks out of view instead of popping.
/// See Docs/House Layout.md.
///
/// Room occlusion already blacks out what lies outside your room's polygon,
/// but the polygons include walls and overlap at doorways, so the monster
/// stayed visible over the wall as it went through. This is a tighter cut,
/// for the monster only: a SpriteMask shaped like your room minus the far
/// side of every doorway, with the monster's sprites drawn only inside it.
///
/// Purely local: each client masks to its own player's room (RoomTracker).
/// Put it on the RoomTracker object in the house scene.
/// </summary>
public class MonsterRoomMask : MonoBehaviour
{
    [Tooltip("Mask resolution, in pixels per world unit. Doorway cuts land on " +
             "tile edges, so 4 is plenty.")]
    [SerializeField] private int pixelsPerUnit = 4;

    [Tooltip("How far past a doorway's line the cut reaches, in world units.")]
    [SerializeField] private float cutDepth = 6f;

    [Tooltip("How far beyond the doorway's opening the cut reaches sideways, so " +
             "an arm swinging past the frame is cut too.")]
    [SerializeField] private float cutMargin = 1.5f;

    [Tooltip("For a doorway leading UP out of your room, the cut starts this far " +
             "above the line — about the monster's height. A monster standing in " +
             "your room under a north door keeps its head; walking out, it " +
             "disappears head first as its feet cross.")]
    [SerializeField] private float monsterHeight = 3f;

    [Header("Debug")]
    [Tooltip("Show the mask as a faint overlay while selected.")]
    [SerializeField] private bool drawMask = false;

    private readonly Dictionary<Room, Sprite> maskCache = new Dictionary<Room, Sprite>();
    private readonly Dictionary<MonsterAI, SpriteRenderer[]> monsterSprites =
        new Dictionary<MonsterAI, SpriteRenderer[]>();

    // Doors spawn, and their markers replicate, a little after the scene
    // loads; masks built before then miss doorways. When this changes, every
    // cached mask is rebuilt.
    private int doorSignature = -1;

    private SpriteMask currentMask;
    private SpriteMask previousMask;
    private Room shownRoom;
    private Room previousRoom;

    private void Awake()
    {
        currentMask = CreateMask("Monster Mask (current room)");
        previousMask = CreateMask("Monster Mask (previous room)");
    }

    private SpriteMask CreateMask(string maskName)
    {
        var holder = new GameObject(maskName);
        holder.transform.SetParent(transform, false);

        var mask = holder.AddComponent<SpriteMask>();
        mask.alphaCutoff = 0.5f;
        mask.enabled = false;
        return mask;
    }

    private void LateUpdate()
    {
        RoomTracker tracker = RoomTracker.Instance;
        Room room = tracker != null ? tracker.CurrentRoom : null;

        // No room yet: leave the monster unmasked, or it would be invisible.
        bool masking = room != null;
        ApplyToMonsters(masking);

        if (!masking)
        {
            currentMask.enabled = false;
            previousMask.enabled = false;
            return;
        }

        int signature = DoorSignature();
        if (signature != doorSignature)
        {
            doorSignature = signature;
            ClearCache();
            shownRoom = null;
        }

        if (room != shownRoom)
        {
            // A rebuild (shownRoom cleared) keeps the real previous room.
            if (shownRoom != null) previousRoom = shownRoom;
            shownRoom = room;
            Show(currentMask, room);
            if (previousRoom != null) Show(previousMask, previousRoom);
        }

        // While the room you just left is still easing out, the monster can be
        // seen in it too — matching what the occlusion shows.
        previousMask.enabled = previousRoom != null && tracker.TransitionProgress < 1f;
    }

    private static int DoorSignature()
    {
        int signature = 0;
        foreach (Door door in Door.All)
        {
            if (door != null) signature += door.Marker.HasValue ? 2 : 1;
        }
        return signature;
    }

    private void ClearCache()
    {
        foreach (Sprite sprite in maskCache.Values)
        {
            if (sprite == null) continue;
            Destroy(sprite.texture);
            Destroy(sprite);
        }
        maskCache.Clear();
    }

    private void OnDestroy() => ClearCache();

    private void ApplyToMonsters(bool masking)
    {
        var interaction = masking ? SpriteMaskInteraction.VisibleInsideMask : SpriteMaskInteraction.None;

        foreach (MonsterAI monster in MonsterAI.All)
        {
            if (monster == null) continue;

            if (!monsterSprites.TryGetValue(monster, out SpriteRenderer[] sprites))
            {
                sprites = monster.GetComponentsInChildren<SpriteRenderer>(true);
                monsterSprites[monster] = sprites;
            }

            foreach (SpriteRenderer sprite in sprites)
            {
                if (sprite != null) sprite.maskInteraction = interaction;
            }
        }
    }

    private void Show(SpriteMask mask, Room room)
    {
        if (!maskCache.TryGetValue(room, out Sprite sprite))
        {
            sprite = BuildMask(room);
            maskCache[room] = sprite;
        }

        mask.sprite = sprite;
        mask.transform.position = room.Area.bounds.min;
        mask.enabled = sprite != null;
    }

    /// <summary>
    /// Rasterizes the room's polygon into a mask, then erases the far side of
    /// each doorway in it. Built once per room, the first time you enter it.
    /// </summary>
    private Sprite BuildMask(Room room)
    {
        Bounds bounds = room.Area.bounds;
        int width = Mathf.Max(1, Mathf.CeilToInt(bounds.size.x * pixelsPerUnit));
        int height = Mathf.Max(1, Mathf.CeilToInt(bounds.size.y * pixelsPerUnit));

        List<Cut> cuts = CutsFor(room);

        var texture = new Texture2D(width, height, TextureFormat.Alpha8, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = $"MonsterMask_{room.RoomName}",
        };

        var pixels = new Color32[width * height];
        float step = 1f / pixelsPerUnit;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var point = new Vector2(bounds.min.x + (x + 0.5f) * step, bounds.min.y + (y + 0.5f) * step);
                bool visible = room.Contains(point) && !IsCut(cuts, point);
                pixels[x + y * width] = new Color32(255, 255, 255, visible ? (byte)255 : (byte)0);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        // Pivot bottom-left, so the mask sits at the room's bounds minimum.
        return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.zero, pixelsPerUnit);
    }

    /// <summary>A rectangle erased from a room's mask: the far side of one doorway.</summary>
    private struct Cut
    {
        public bool AlongY;      // the way through is along Y (an UpDown door)
        public float From;       // where the cut starts, along the way through
        public float Side;       // +1 or -1: which way from From the cut runs
        public float Depth;
        public float AcrossMin;  // the cut's extent across the way through
        public float AcrossMax;

        public bool Contains(Vector2 p)
        {
            float along = AlongY ? p.y : p.x;
            float across = AlongY ? p.x : p.y;
            float past = (along - From) * Side;
            return past >= 0f && past <= Depth && across >= AcrossMin && across <= AcrossMax;
        }
    }

    private static bool IsCut(List<Cut> cuts, Vector2 point)
    {
        foreach (Cut cut in cuts)
        {
            if (cut.Contains(point)) return true;
        }
        return false;
    }

    /// <summary>One cut per doorway on this room's edge, on the side away from the room.</summary>
    private List<Cut> CutsFor(Room room)
    {
        var cuts = new List<Cut>();
        NavGrid grid = NavGrid.Instance;

        foreach (Door door in Door.All)
        {
            if (door == null) continue;

            bool alongY = door.PassesAlongY;
            Vector2 axis = alongY ? Vector2.up : Vector2.right;
            Vector2 across = alongY ? Vector2.right : Vector2.up;

            Vector2 center = door.Marker ?? (Vector2)door.DoorwayBounds.center;
            Vector2 line = DoorwayLine(grid, center, axis, across);

            // Only doorways in this room's outline.
            if (!room.Contains(line) && !room.Contains(line + axis) && !room.Contains(line - axis)) continue;

            // The room's side of the doorway: the side it contains. Rooms
            // overlap at doorways, so if it contains both, the side its middle
            // is on.
            bool positiveInside = room.Contains(line + axis * 2.5f);
            bool negativeInside = room.Contains(line - axis * 2.5f);
            float roomSide;
            if (positiveInside != negativeInside)
            {
                roomSide = positiveInside ? 1f : -1f;
            }
            else
            {
                roomSide = Vector2.Dot((Vector2)room.Area.bounds.center - line, axis) >= 0f ? 1f : -1f;
            }
            float farSide = -roomSide;

            float halfOpening = 1f;
            if (grid != null)
            {
                grid.CenterOfOpening(line, alongY, out float openingWidth);
                halfOpening = openingWidth * 0.5f;
            }

            // A doorway leading up: the cut starts a monster's height past the
            // line, so the head is not cut off while the feet are still in
            // your room. Every other direction cuts right at the line.
            float lineAlong = Vector2.Dot(line, axis);
            float start = alongY && farSide > 0f ? lineAlong + monsterHeight : lineAlong;

            // Across a side door the cut also reaches a monster's height up,
            // so its head is cut along with its feet.
            float lateral = Vector2.Dot(center, across);
            float reach = halfOpening + cutMargin;

            cuts.Add(new Cut
            {
                AlongY = alongY,
                From = start,
                Side = farSide,
                Depth = cutDepth,
                AcrossMin = lateral - reach,
                AcrossMax = lateral + reach + (alongY ? 0f : monsterHeight),
            });
        }

        return cuts;
    }

    /// <summary>
    /// The doorway's line: the cell in the wall gap itself, found near the
    /// marker as the cell with wall on both sides of it two cells out. A side
    /// door's marker is in the gap already; an up-down door's sits a row off.
    /// </summary>
    private static Vector2 DoorwayLine(NavGrid grid, Vector2 marker, Vector2 axis, Vector2 across)
    {
        if (grid == null) return marker;

        int[] tries = { 0, -1, 1, -2, 2 };
        foreach (int k in tries)
        {
            Vector2 cell = marker + axis * k;
            if (!grid.IsWalkable(cell)) continue;
            if (!grid.IsWalkable(cell + across * 2f) && !grid.IsWalkable(cell - across * 2f)) return cell;
        }

        return marker;
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawMask || currentMask == null || currentMask.sprite == null) return;

        Gizmos.color = new Color(1f, 0.3f, 0.9f, 0.15f);
        Bounds b = currentMask.sprite.bounds;
        Gizmos.DrawCube(currentMask.transform.position + b.center, b.size);
    }
}
