using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Sprint stamina. Server-authoritative, like movement — a client that
/// reported its own stamina could sprint forever, and sprinting away from the
/// monster is exactly the thing worth cheating at.
///
/// The amount replicates to the owner only, for the HUD — other players
/// cannot read how much you have left. Running out entirely is different:
/// you pant, and anyone nearby hears it. So the exhausted flag replicates to
/// everyone, and the pant plays on every client from it.
/// </summary>
public class PlayerStamina : NetworkBehaviour
{
    [Header("Capacity")]
    [Tooltip("Seconds of continuous sprinting from full.")]
    [SerializeField] private float maxStamina = 4f;

    [Tooltip("Stamina spent per second of sprinting.")]
    [SerializeField] private float drainPerSecond = 1f;

    [Tooltip("Stamina recovered per second. Below the drain rate, so sprinting " +
             "is rationed rather than tapped.")]
    [SerializeField] private float recoverPerSecond = 0.65f;

    [Header("Recovery")]
    [Tooltip("Seconds after releasing sprint before recovery begins.")]
    [SerializeField] private float recoveryDelay = 0.6f;

    [Tooltip("Longer pause before recovery when stamina is run to empty — the " +
             "cost of not watching the bar.")]
    [SerializeField] private float exhaustedRecoveryDelay = 2.5f;

    [Tooltip("Fraction of the bar that must refill before sprinting is allowed " +
             "again after bottoming out. 1 means a full bar.")]
    [SerializeField, Range(0f, 1f)] private float exhaustedResumeFraction = 1f;

    [Header("Sound")]
    [Tooltip("Positional source for the player's voice — its own, not the " +
             "footsteps' one: a source's pitch applies to everything it is " +
             "playing, so every footstep would warp the pant mid-breath. " +
             "Output: the mixer's SFX group.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Played once, the moment stamina runs out. Several: one at random.")]
    [SerializeField] private AudioClip[] pantClips;

    [SerializeField, Range(0f, 0.3f)] private float pitchVariation = 0.05f;

    // Server writes, owner reads for its HUD.
    private readonly NetworkVariable<float> stamina = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

    // Everyone reads this one: the owner's HUD shows the lockout, and every
    // client plays the pant when it starts. Being out of breath is audible.
    private readonly NetworkVariable<bool> exhausted = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private float recoverAtTime;

    /// <summary>0..1 for the HUD.</summary>
    public float Normalized => maxStamina > 0f ? stamina.Value / maxStamina : 0f;

    /// <summary>True while locked out after running the bar to empty.</summary>
    public bool IsExhausted => exhausted.Value;

    /// <summary>True when the bar is untouched, so the HUD can hide itself.</summary>
    public bool IsFull => stamina.Value >= maxStamina - 0.001f;

    public override void OnNetworkSpawn()
    {
        if (IsServer) stamina.Value = maxStamina;

        exhausted.OnValueChanged += OnExhaustedChanged;
    }

    public override void OnNetworkDespawn()
    {
        exhausted.OnValueChanged -= OnExhaustedChanged;
    }

    /// <summary>
    /// Runs on every client. Only the moment of running out pants — not
    /// recovering, and not a player who joins mid-lockout, since that arrives
    /// through spawn rather than as a change.
    /// </summary>
    private void OnExhaustedChanged(bool previous, bool current)
    {
        if (!previous && current) PlayPant();
    }

    private void PlayPant()
    {
        if (audioSource == null || pantClips == null || pantClips.Length == 0) return;

        AudioClip clip = pantClips[Random.Range(0, pantClips.Length)];
        if (clip == null) return;

        audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        audioSource.PlayOneShot(clip);

        // TODO: running out of breath should be a noise event the monster can
        // hear once the noise system exists. See Docs/Noise.md.
    }

    /// <summary>
    /// Server only. True if sprinting is allowed right now — called by
    /// PlayerMovement each fixed step.
    /// </summary>
    public bool ServerCanSprint() => !exhausted.Value && stamina.Value > 0f;

    /// <summary>
    /// Server only. Spends or recovers stamina for this step. Pass whether the
    /// player is actually sprinting, not merely holding the key.
    /// </summary>
    public void ServerTick(bool sprinting, float deltaTime)
    {
        if (!IsServer) return;

        if (sprinting && ServerCanSprint())
        {
            stamina.Value = Mathf.Max(0f, stamina.Value - drainPerSecond * deltaTime);

            // Running it all the way down locks sprinting out until it has
            // refilled, and waits longer before it starts.
            if (stamina.Value <= 0f)
            {
                exhausted.Value = true;
                recoverAtTime = Time.time + exhaustedRecoveryDelay;
            }
            else
            {
                recoverAtTime = Time.time + recoveryDelay;
            }

            return;
        }

        if (Time.time < recoverAtTime) return;

        stamina.Value = Mathf.Min(maxStamina, stamina.Value + recoverPerSecond * deltaTime);

        if (exhausted.Value && Normalized >= exhaustedResumeFraction)
        {
            exhausted.Value = false;
        }
    }
}
