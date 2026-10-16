using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// The game's volume controls: Master, SFX, UI and Music, each a 0–1 slider
/// value, saved between launches and pushed into the AudioMixer's exposed
/// parameters. A settings menu only has to call Set and Get.
///
/// Lives on the persistent NetworkManager object in MainMenu, like
/// VhsController, so volumes apply from launch and survive every scene.
/// </summary>
public class AudioVolume : MonoBehaviour
{
    public enum Channel { Master, Sfx, UI, Music, Ambience }

    public static AudioVolume Instance { get; private set; }

    [Tooltip("The game's AudioMixer. Each channel's group volume must be " +
             "exposed under the names below.")]
    [SerializeField] private AudioMixer mixer;

    [Header("Exposed parameter names")]
    [SerializeField] private string masterParameter = "MasterVolume";
    [SerializeField] private string sfxParameter = "SFXVolume";
    [SerializeField] private string uiParameter = "UIVolume";
    [SerializeField] private string musicParameter = "MusicVolume";
    [SerializeField] private string ambienceParameter = "AmbienceVolume";

    [Header("Defaults (first launch)")]
    [SerializeField, Range(0f, 1f)] private float defaultMaster = 1f;
    [SerializeField, Range(0f, 1f)] private float defaultSfx = 1f;
    [SerializeField, Range(0f, 1f)] private float defaultUI = 1f;
    [SerializeField, Range(0f, 1f)] private float defaultMusic = 0.8f;
    [SerializeField, Range(0f, 1f)] private float defaultAmbience = 0.8f;

    // Mixer volumes are decibels; -80 dB is the mixer's floor and is silent.
    private const float SilentDb = -80f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            if (Instance.gameObject == gameObject) Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Start, not Awake: AudioMixer.SetFloat called during Awake is silently
    // ignored — the mixer is not ready yet.
    private void Start()
    {
        if (Instance != this) return;

        foreach (Channel channel in System.Enum.GetValues(typeof(Channel)))
        {
            Apply(channel, Get(channel));
        }
    }

    /// <summary>The saved slider value for a channel, 0 to 1.</summary>
    public float Get(Channel channel) => PlayerPrefs.GetFloat(Key(channel), Default(channel));

    /// <summary>Sets, saves and applies a channel's volume, 0 to 1.</summary>
    public void Set(Channel channel, float value)
    {
        value = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(Key(channel), value);
        PlayerPrefs.Save();
        Apply(channel, value);
    }

    private void Apply(Channel channel, float value)
    {
        if (mixer == null) return;

        if (!mixer.SetFloat(Parameter(channel), ToDecibels(value)))
        {
            Debug.LogWarning($"AudioVolume: the mixer has no exposed parameter named " +
                             $"'{Parameter(channel)}'. Expose that group's Volume and name it so.", this);
        }
    }

    /// <summary>
    /// Loudness is heard logarithmically, so a slider mapped straight onto
    /// decibels feels wrong — nearly all its range would be near-silent.
    /// This makes halfway sound like half.
    /// </summary>
    private static float ToDecibels(float value) =>
        value <= 0.0001f ? SilentDb : Mathf.Log10(value) * 20f;

    private string Parameter(Channel channel) => channel switch
    {
        Channel.Master => masterParameter,
        Channel.Sfx => sfxParameter,
        Channel.UI => uiParameter,
        Channel.Ambience => ambienceParameter,
        _ => musicParameter,
    };

    private float Default(Channel channel) => channel switch
    {
        Channel.Master => defaultMaster,
        Channel.Sfx => defaultSfx,
        Channel.UI => defaultUI,
        Channel.Ambience => defaultAmbience,
        _ => defaultMusic,
    };

    private static string Key(Channel channel) => $"Spooky.Volume.{channel}";
}
