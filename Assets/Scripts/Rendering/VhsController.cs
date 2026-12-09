using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Drives the VHS effect's strength from what is happening to the local
/// player. Purely visual and entirely local — every client computes its own
/// dread level, nothing replicates.
///
/// Lives on the NetworkManager object in MainMenu, so it persists and the
/// effect runs in every scene — baseline in the menus, gameplay-driven in the
/// house. Only one may exist: two would fight over the same material. Assign
/// the same material the VhsRenderFeature uses.
/// </summary>
public class VhsController : MonoBehaviour
{
    private static readonly int StrengthId = Shader.PropertyToID("_Strength");
    private static readonly int TimeId = Shader.PropertyToID("_VhsTime");
    private static readonly int WobbleId = Shader.PropertyToID("_WobbleAmount");

    // Each scene has its own controller, so the last strength is carried
    // across the cut — the new one picks up where the old one left off.
    private static float carriedStrength = -1f;

    [Header("Material")]
    [Tooltip("The material using Spooky/VhsDistortion — the same one on the Renderer Feature.")]
    [SerializeField] private Material vhsMaterial;

    [Header("Baseline")]
    [Tooltip("Always-on strength when nothing is happening.")]
    [SerializeField, Range(0f, 1f)] private float baseStrength = 0.25f;

    [Header("Monster proximity")]
    [Tooltip("Beyond this distance the monster adds nothing.")]
    [SerializeField] private float farDistance = 12f;
    [Tooltip("At or inside this distance the monster's contribution is at full.")]
    [SerializeField] private float nearDistance = 3f;
    [Tooltip("How much strength a monster at nearDistance adds.")]
    [SerializeField, Range(0f, 1f)] private float proximityStrength = 0.6f;
    [Tooltip("Shapes the falloff. >1 keeps it calm until the monster is close.")]
    [SerializeField, Range(0.25f, 4f)] private float proximityFalloff = 2f;
    [Tooltip("Off: distance alone drives it, through walls. On: only when actually visible.")]
    [SerializeField] private bool requireLineOfSight = false;
    [SerializeField] private LayerMask sightBlockers;

    [Header("States")]
    [Tooltip("Added while the local player is caught.")]
    [SerializeField, Range(0f, 1f)] private float caughtStrength = 0.9f;
    [Tooltip("Added while the local player is in a task panel.")]
    [SerializeField, Range(0f, 1f)] private float taskStrength = 0.35f;

    [Header("Jumpscare")]
    [Tooltip("Held while a jumpscare is on screen — no easing in, it hits " +
             "with the scare.")]
    [SerializeField, Range(0f, 1f)] private float jumpscareStrength = 1f;
    [Tooltip("The tape wobble during a jumpscare: the heavier, blurrier " +
             "look the house was toned down from (0.006). Back to the " +
             "material's own value when it ends.")]
    [SerializeField, Range(0f, 0.05f)] private float jumpscareWobble = 0.006f;

    [Header("Response")]
    [Tooltip("Seconds to ease toward a new strength. 0 snaps.")]
    [SerializeField] private float smoothing = 0.4f;

    [Header("Debug")]
    [Tooltip("Ignore gameplay and hold the slider below — for dialing the look in play mode.")]
    [SerializeField] private bool overrideStrength = false;
    [SerializeField, Range(0f, 1f)] private float overrideValue = 0.5f;

    private Transform localPlayer;
    private PlayerState localPlayerState;
    private Transform monster;
    private float current;
    private float restWobble = -1f;   // the material's wobble while a scare overrides it

    /// <summary>What the effect is actually at right now. Read-only, for debugging.</summary>
    public float CurrentStrength => current;

    private void OnEnable()
    {
        current = carriedStrength >= 0f ? carriedStrength : baseStrength;
        Apply(current);
    }

    private void OnDisable()
    {
        carriedStrength = current;

        // Leave the material clean — it is an asset, so edits persist.
        SetScareWobble(false);
        Apply(0f);
    }

    private void Update()
    {
        // Game time, never reset by a scene load. Unscaled, so the tape keeps
        // rolling if timeScale is ever paused.
        Shader.SetGlobalFloat(TimeId, Time.unscaledTime);

        bool scare = JumpscarePanel.IsShowing && !overrideStrength;
        SetScareWobble(scare);

        float target = overrideStrength ? overrideValue : ComputeTarget();

        // A scare snaps straight to full; easing would soften the hit. After
        // it, the usual smoothing brings it back down.
        if (scare) current = Mathf.Max(target, jumpscareStrength);
        else current = smoothing > 0f
            ? Mathf.Lerp(current, target, 1f - Mathf.Exp(-Time.deltaTime / smoothing))
            : target;

        Apply(current);
    }

    private float ComputeTarget()
    {
        ResolveReferences();

        float strength = baseStrength;

        strength += ProximityContribution();

        if (localPlayerState != null && localPlayerState.IsCaught)
        {
            strength += caughtStrength;
        }

        if (MinigameRunner.Instance != null && MinigameRunner.Instance.IsBusy)
        {
            strength += taskStrength;
        }

        return Mathf.Clamp01(strength);
    }

    private float ProximityContribution()
    {
        if (monster == null || localPlayer == null || proximityStrength <= 0f) return 0f;

        float distance = Vector2.Distance(localPlayer.position, monster.position);
        if (distance >= farDistance) return 0f;

        if (requireLineOfSight && !CanSeeMonster(distance)) return 0f;

        // 0 at farDistance, 1 at nearDistance and closer.
        float t = Mathf.InverseLerp(farDistance, nearDistance, distance);
        return Mathf.Pow(Mathf.Clamp01(t), proximityFalloff) * proximityStrength;
    }

    private bool CanSeeMonster(float distance)
    {
        Vector2 origin = localPlayer.position;
        Vector2 direction = ((Vector2)monster.position - origin).normalized;
        return Physics2D.Raycast(origin, direction, distance, sightBlockers).collider == null;
    }

    /// <summary>
    /// Both the local player and the monster spawn after this component, and
    /// the player can respawn, so these are re-resolved rather than cached once.
    /// </summary>
    private void ResolveReferences()
    {
        if (localPlayer == null)
        {
            var nm = NetworkManager.Singleton;
            var playerObject = nm != null && nm.IsClient ? nm.LocalClient?.PlayerObject : null;

            if (playerObject != null)
            {
                localPlayer = playerObject.transform;
                localPlayerState = playerObject.GetComponent<PlayerState>();
            }
        }

        if (monster == null)
        {
            var ai = FindFirstObjectByType<MonsterAI>();
            if (ai != null) monster = ai.transform;
        }
    }

    /// <summary>
    /// Swaps the material's wobble for the jumpscare's, and puts it back.
    /// The material is an asset, so the original is remembered, not lost.
    /// </summary>
    private void SetScareWobble(bool on)
    {
        if (vhsMaterial == null) return;

        if (on && restWobble < 0f)
        {
            restWobble = vhsMaterial.GetFloat(WobbleId);
            vhsMaterial.SetFloat(WobbleId, jumpscareWobble);
        }
        else if (!on && restWobble >= 0f)
        {
            vhsMaterial.SetFloat(WobbleId, restWobble);
            restWobble = -1f;
        }
    }

    private void Apply(float strength)
    {
        if (vhsMaterial == null) return;
        vhsMaterial.SetFloat(StrengthId, strength);
    }

    private void OnValidate()
    {
        // Keep the band ordered so the falloff math cannot invert.
        nearDistance = Mathf.Max(0f, nearDistance);
        farDistance = Mathf.Max(nearDistance + 0.1f, farDistance);
    }

    private void OnDrawGizmosSelected()
    {
        Transform origin = localPlayer != null ? localPlayer : transform;

        Gizmos.color = new Color(1f, 0.4f, 0.4f);
        Gizmos.DrawWireSphere(origin.position, nearDistance);
        Gizmos.color = new Color(0.4f, 0.4f, 1f);
        Gizmos.DrawWireSphere(origin.position, farDistance);
    }
}
