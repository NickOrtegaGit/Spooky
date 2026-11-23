using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Faint, cold moonlight over an outdoor room, dimming and brightening as
/// clouds drift past. See Docs/Shaders.md.
///
/// Sits on a Freeform Light 2D covering the area. Room occlusion already hides
/// it from anyone indoors, so the light needs no on/off logic of its own.
///
/// The clouds run on the network's server time where there is one, so every
/// player standing in the yard sees the same dark spell at the same moment —
/// without replicating anything. Offline it falls back to local time.
/// </summary>
[RequireComponent(typeof(Light2D))]
public class Moonlight : MonoBehaviour
{
    [Header("Clouds")]
    [Tooltip("Intensity with the moon behind the thickest cloud.")]
    [SerializeField] private float minIntensity = 0.15f;

    [Tooltip("Intensity with the sky clear. Keep it low — the yard edges should stay dark.")]
    [SerializeField] private float maxIntensity = 0.35f;

    [Tooltip("Roughly how many seconds one cloud takes to pass. Higher is slower.")]
    [SerializeField] private float cloudSeconds = 15f;

    [Tooltip("Pushes the drift toward its extremes. 1 hovers near the middle; " +
             "2 reaches the dark and clear ends more often.")]
    [SerializeField, Range(1f, 3f)] private float contrast = 1.6f;

    [Tooltip("Offsets the noise, so two moonlights in one scene drift differently.")]
    [SerializeField] private float seed = 0f;

    [Header("Shape")]
    [Tooltip("The room to copy the light's shape from — right-click this " +
             "component, Match Room Shape.")]
    [SerializeField] private Room room;

    private Light2D moon;

    private void Awake()
    {
        moon = GetComponent<Light2D>();
    }

    private void Update()
    {
        float t = SharedClock.Now / Mathf.Max(0.01f, cloudSeconds);
        float n = Mathf.PerlinNoise(t, seed);

        // Perlin noise clusters around 0.5; stretching it lets the moon
        // actually reach both ends of the range.
        n = Mathf.Clamp01((n - 0.5f) * contrast + 0.5f);

        moon.intensity = Mathf.Lerp(minIntensity, maxIntensity, n);
    }

    /// <summary>
    /// Copies the room's polygon into the light's freeform shape, so the
    /// moonlight covers exactly the outdoor area. Run once from the
    /// component's context menu; edit the shape by hand afterwards if needed.
    /// </summary>
    [ContextMenu("Match Room Shape")]
    private void MatchRoomShape()
    {
        var light = GetComponent<Light2D>();
        if (room == null)
        {
            Debug.LogWarning("Moonlight: assign Room first.", this);
            return;
        }
        if (light.lightType != Light2D.LightType.Freeform)
        {
            Debug.LogWarning("Moonlight: set the Light 2D's type to Freeform first.", this);
            return;
        }

        PolygonCollider2D area = room.Area;
        if (area.pathCount > 1)
        {
            Debug.LogWarning($"Moonlight: '{room.RoomName}' has {area.pathCount} paths; " +
                             "only the first is copied.", this);
        }

        // The polygon is in the room's local space and the shape in the
        // light's, so go through world space.
        Vector2[] points = area.GetPath(0);
        var path = new Vector3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 world = room.transform.TransformPoint(points[i] + area.offset);
            Vector3 local = transform.InverseTransformPoint(world);
            path[i] = new Vector3(local.x, local.y, 0f);
        }

#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(light, "Match Room Shape");
#endif
        light.SetShapePath(path);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(light);
#endif
        Debug.Log($"Moonlight: shape set from '{room.RoomName}' ({path.Length} points).", this);
    }
}
