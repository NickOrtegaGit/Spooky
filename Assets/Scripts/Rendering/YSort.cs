using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Makes an object draw in front of or behind the player by where its base
/// is: walk up from below and you pass in front of it; come from above and
/// it covers you. See Docs/Shaders.md.
///
/// The sorting itself is done by the renderer — Renderer2D's Transparency
/// Sort Mode set to Custom Axis (0, 1, 0), which draws lower-on-screen things
/// in front among sprites that share a sorting layer and order. This component
/// only puts the object into that shared bucket:
///
/// - the world order (100, same as the player), so neither always wins;
/// - Sprite Sort Point = Pivot, so it sorts by its base rather than the
///   middle of its sprite — the sprite's pivot must sit at its feet;
/// - several sprites (a tree with a separate canopy, a dog with a collar)
///   get a Sorting Group, so they sort as one at this object's position.
///
/// Add it to any prefab; select many objects and Add Component to do them all.
/// </summary>
[DisallowMultipleComponent]
public class YSort : MonoBehaviour
{
    /// <summary>
    /// Order in Layer shared by everything that Y-sorts: the player, props,
    /// the monster. Things that must always win (UI over the player's head)
    /// sit above it; floor decals below.
    /// </summary>
    public const int WorldOrder = 100;

    [Tooltip("Leave at 100 to sort against the player. Change only to push this " +
             "object permanently in front of (higher) or behind (lower) everything.")]
    [SerializeField] private int order = WorldOrder;

    private void Awake() => Apply();

#if UNITY_EDITOR
    // Shows the result in the editor as soon as the component is added.
    // Deferred: Unity forbids adding components (the Sorting Group) inside
    // OnValidate itself.
    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null) Apply();
        };
    }
#endif

    private void Apply()
    {
        var renderers = GetComponentsInChildren<SpriteRenderer>(true);
        if (renderers.Length == 0) return;

        if (renderers.Length == 1 && renderers[0].gameObject == gameObject)
        {
            renderers[0].sortingOrder = order;
            renderers[0].spriteSortPoint = SpriteSortPoint.Pivot;
            return;
        }

        // Several sprites, or one on a child: group them so the whole object
        // sorts once, at this transform — put this object's origin at the base.
        var group = GetComponent<SortingGroup>();
        if (group == null) group = gameObject.AddComponent<SortingGroup>();
        group.sortingLayerID = renderers[0].sortingLayerID;
        group.sortingOrder = order;
    }
}
