using System;
using UnityEngine;

/// <summary>
/// The hook at the end of the string in the sink-ducky minigame. Reports what
/// it touches; the minigame decides what that means.
///
/// Carries two colliders, one for the bare hook and a larger one covering the
/// hooked duck, and two sprites to match. Only one pair is active at a time.
/// Both colliders are triggers while the run is live: a touch ends it, so the
/// hook never needs to push against anything. Once knocked off the string the
/// active one turns solid, so the hook clatters off the walls as it falls.
///
/// The course — walls, obstacles, the duck — is solid (non-trigger) static
/// colliders. Trigger against solid always reports, which trigger against
/// trigger does not reliably do.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class SinkHook : MonoBehaviour
{
    [Header("Bare hook")]
    [SerializeField] private Sprite hookSprite;
    [SerializeField] private Collider2D hookCollider;

    [Header("Hook with ducky")]
    [SerializeField] private Sprite hookWithDuckySprite;

    [Tooltip("Larger than the bare hook's: the duck hanging off it counts too.")]
    [SerializeField] private Collider2D hookWithDuckyCollider;

    [Header("String")]
    [Tooltip("Where the string meets the bare hook — the top of the eye.")]
    [SerializeField] private Transform ropeAttach;

    [Tooltip("Where the string meets the hook-with-ducky sprite, whose eye is " +
             "drawn somewhere else. Empty: same as the bare hook.")]
    [SerializeField] private Transform ropeAttachWithDucky;

    [Tooltip("Layers that fail the run on contact. Walls and obstacles.")]
    [SerializeField] private LayerMask hazardLayers = ~0;

    [Header("Knocked off")]
    [Tooltip("How much speed survives the rebound off whatever was hit.")]
    [SerializeField, Range(0f, 1f)] private float bounce = 0.5f;

    [Tooltip("Minimum speed away from the hit, so even a graze visibly clangs.")]
    [SerializeField] private float kick = 1.5f;

    [Tooltip("Spin given on the hit, in degrees per second.")]
    [SerializeField] private float spin = 540f;

    [Tooltip("Bounciness against the walls while falling.")]
    [SerializeField, Range(0f, 1f)] private float fallBounciness = 0.4f;

    /// <summary>Raised when the hook touches the duck.</summary>
    public event Action DuckyTouched;

    /// <summary>Raised when the hook (or hooked duck) touches a wall or obstacle, with what it hit.</summary>
    public event Action<Collider2D> HazardHit;

    private SpriteRenderer spriteRenderer;
    private Collider2D ducky;
    private PhysicsMaterial2D fallMaterial;

    public Rigidbody2D Body { get; private set; }
    public bool HasDucky { get; private set; }

    private Transform ActiveAttach =>
        HasDucky && ropeAttachWithDucky != null ? ropeAttachWithDucky : ropeAttach;

    /// <summary>Where the string attaches, in world space.</summary>
    public Vector3 RopeAttachPosition => ActiveAttach != null ? ActiveAttach.position : transform.position;

    /// <summary>Where the string attaches, relative to the hook — for the joint.</summary>
    public Vector2 RopeAttachLocal => ActiveAttach != null ? (Vector2)ActiveAttach.localPosition : Vector2.zero;

    private void Awake()
    {
        Body = GetComponent<Rigidbody2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();

        fallMaterial = new PhysicsMaterial2D("SinkHookFall") { bounciness = fallBounciness, friction = 0.2f };
    }

    /// <summary>Back to a bare hook, ready for a new run.</summary>
    public void ResetHook(Collider2D duckyCollider)
    {
        ducky = duckyCollider;

        SetSolid(hookCollider, false);
        SetSolid(hookWithDuckyCollider, false);

        Body.freezeRotation = true;
        Body.angularVelocity = 0f;
        Body.rotation = 0f;
        transform.rotation = Quaternion.identity;

        SetCarrying(false);
        SetCollidersEnabled(true);
    }

    /// <summary>
    /// Knocked off the string by a hit: rebound away from what was struck,
    /// spin, and turn solid so the fall clatters off the walls instead of
    /// passing through them.
    /// </summary>
    public void KnockOff(Collider2D struck)
    {
        Collider2D active = HasDucky ? hookWithDuckyCollider : hookCollider;
        if (active == null) return;

        // Which way is "away" from what was hit. A trigger contact carries no
        // normal, so measure from the nearest point on the struck shape to the
        // hook's center — at first contact only the hook's edge is inside it.
        Vector2 center = active.bounds.center;
        Vector2 away = Vector2.up;
        if (struck != null)
        {
            Vector2 offset = center - struck.ClosestPoint(center);
            if (offset.sqrMagnitude > 0.0001f) away = offset.normalized;
        }

        Vector2 velocity = Body.linearVelocity;
        Vector2 rebound = Vector2.Reflect(velocity, away) * bounce;
        if (Vector2.Dot(rebound, away) < kick) rebound += away * kick;

        Body.freezeRotation = false;
        Body.linearVelocity = rebound;
        Body.angularVelocity = spin * (away.x >= 0f ? -1f : 1f);

        SetSolid(active, true);
    }

    private void SetSolid(Collider2D collider, bool solid)
    {
        if (collider == null) return;

        collider.isTrigger = !solid;
        collider.sharedMaterial = solid ? fallMaterial : null;
    }

    /// <summary>
    /// Swap to the hook-with-ducky sprite and its larger collider. The new
    /// sprite's eye is elsewhere, so the hook shifts until that eye sits
    /// exactly where the string already ends — the string never jumps.
    /// Returns the new attach point, for the joint.
    /// </summary>
    public Vector2 PickUpDucky()
    {
        Vector3 stringEnd = RopeAttachPosition;

        SetCarrying(true);

        Vector2 shift = stringEnd - RopeAttachPosition;
        Body.position += shift;
        transform.position += (Vector3)shift;

        return RopeAttachLocal;
    }

    /// <summary>Stops reporting contacts — once a run is over, a falling hook should not keep failing it.</summary>
    public void SetCollidersEnabled(bool enabled)
    {
        if (hookCollider != null) hookCollider.enabled = enabled && !HasDucky;
        if (hookWithDuckyCollider != null) hookWithDuckyCollider.enabled = enabled && HasDucky;
    }

    private void SetCarrying(bool carrying)
    {
        HasDucky = carrying;

        if (spriteRenderer != null)
        {
            Sprite sprite = carrying ? hookWithDuckySprite : hookSprite;
            if (sprite != null) spriteRenderer.sprite = sprite;
        }

        SetCollidersEnabled(true);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == ducky)
        {
            if (!HasDucky) DuckyTouched?.Invoke();
            return;
        }

        if ((hazardLayers.value & (1 << other.gameObject.layer)) == 0) return;

        HazardHit?.Invoke(other);
    }
}
