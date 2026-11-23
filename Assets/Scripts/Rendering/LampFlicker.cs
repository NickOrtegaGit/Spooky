using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// A lamp that won't sit still: a constant faint unsteadiness, plus now and
/// then a stutter where it cuts out and back. See Docs/Shaders.md.
///
/// Put it on any Light 2D. Optionally drives the lamp's glow sprite and a
/// buzz sound along with the light, so they all die together.
///
/// Runs on SharedClock, and every random decision is a hash of the time and
/// the lamp — not Random — so every client computes the same flicker at the
/// same moment without anything replicated. Two players in the yard see the
/// lamp die together.
/// </summary>
[RequireComponent(typeof(Light2D))]
public class LampFlicker : MonoBehaviour
{
    [Header("Steady")]
    [Tooltip("Intensity when burning normally. Taken from the Light 2D on start if 0.")]
    [SerializeField] private float baseIntensity = 0f;

    [Tooltip("How far the light wavers while burning, as a fraction of its intensity.")]
    [SerializeField, Range(0f, 0.5f)] private float jitter = 0.08f;

    [Tooltip("How fast it wavers. Higher is twitchier.")]
    [SerializeField] private float jitterSpeed = 6f;

    [Header("Stutters")]
    [Tooltip("Seconds per chance to stutter.")]
    [SerializeField] private float checkSeconds = 2f;

    [Tooltip("Chance each check starts a stutter. 0 never flickers out; 1 always.")]
    [SerializeField, Range(0f, 1f)] private float stutterChance = 0.15f;

    [Tooltip("How long a stutter lasts, at most. Capped at Check Seconds.")]
    [SerializeField] private float stutterSeconds = 0.8f;

    [Tooltip("Length of each on/off blink during a stutter.")]
    [SerializeField] private float blinkSeconds = 0.06f;

    [Tooltip("Share of the blinks during a stutter that are off.")]
    [SerializeField, Range(0f, 1f)] private float offShare = 0.55f;

    [Tooltip("Intensity while cut out, as a fraction. 0 is fully dark; a little " +
             "reads as a dying filament.")]
    [SerializeField, Range(0f, 1f)] private float offLevel = 0.05f;

    [Header("Optional")]
    [Tooltip("The lamp's glow or bulb sprite; its alpha follows the light.")]
    [SerializeField] private SpriteRenderer glow;

    [Tooltip("A looping buzz; its volume follows the light.")]
    [SerializeField] private AudioSource buzz;

    [Tooltip("Shifts this lamp's pattern. Lamps are already offset by position, " +
             "so only change this to re-roll one you don't like.")]
    [SerializeField] private int seed = 0;

    private Light2D lamp;
    private float glowAlpha = 1f;
    private float buzzVolume = 1f;
    private int lampId;

    private void Awake()
    {
        lamp = GetComponent<Light2D>();
        if (baseIntensity <= 0f) baseIntensity = lamp.intensity;
        if (glow != null) glowAlpha = glow.color.a;
        if (buzz != null) buzzVolume = buzz.volume;

        // From the position, so each lamp flickers on its own pattern and every
        // client derives the same one.
        Vector2 p = transform.position;
        lampId = Mathf.RoundToInt(p.x * 100f) * 73856093 ^ Mathf.RoundToInt(p.y * 100f) * 19349663 ^ seed;
    }

    private void Update()
    {
        float t = SharedClock.Now;
        float level = Stuttering(t) && BlinkOff(t) ? offLevel : 1f + Waver(t);

        lamp.intensity = baseIntensity * level;

        float lit = Mathf.Clamp01(level);
        if (glow != null)
        {
            Color c = glow.color;
            c.a = glowAlpha * lit;
            glow.color = c;
        }
        if (buzz != null) buzz.volume = buzzVolume * lit;
    }

    private float Waver(float t)
    {
        // Perlin is 0..1; centred so it wavers both ways.
        return (Mathf.PerlinNoise(t * jitterSpeed, lampId * 0.001f) - 0.5f) * 2f * jitter;
    }

    /// <summary>Whether this check window has a stutter running at time t.</summary>
    private bool Stuttering(float t)
    {
        float window = Mathf.Max(0.1f, checkSeconds);
        int slot = Mathf.FloorToInt(t / window);
        if (Hash01(slot, 1) >= stutterChance) return false;

        // The stutter starts somewhere in the window and runs its length.
        float length = Mathf.Min(stutterSeconds, window);
        float start = slot * window + Hash01(slot, 2) * (window - length);
        return t >= start && t < start + length;
    }

    private bool BlinkOff(float t)
    {
        int blink = Mathf.FloorToInt(t / Mathf.Max(0.01f, blinkSeconds));
        return Hash01(blink, 3) < offShare;
    }

    /// <summary>
    /// A repeatable 0..1 from this lamp, a time slot, and a channel — the same
    /// on every machine, unlike Random.
    /// </summary>
    private float Hash01(int slot, int channel)
    {
        unchecked
        {
            uint h = (uint)lampId * 2654435761u ^ (uint)slot * 2246822519u ^ (uint)channel * 3266489917u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            h *= 3266489917u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }
}
