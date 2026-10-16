using UnityEngine;

/// <summary>
/// One-shot sounds that must outlive the scene that triggered them — the
/// engine turning over as the character screen hands off to the van. Played
/// from a scene object, a sound dies with its scene; played from here, on
/// the persistent NetworkManager object, it carries across the load.
///
/// Local and 2D, through the mixer's SFX group.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class PersistentSfx : MonoBehaviour
{
    public static PersistentSfx Instance { get; private set; }

    private AudioSource source;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            if (Instance.gameObject == gameObject) Destroy(this);
            return;
        }
        Instance = this;

        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public static void Play(AudioClip clip, float volume = 1f)
    {
        if (Instance == null || clip == null) return;
        Instance.source.PlayOneShot(clip, volume);
    }
}
