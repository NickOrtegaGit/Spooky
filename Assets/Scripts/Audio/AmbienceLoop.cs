using UnityEngine;

/// <summary>
/// A scene's background loop — wind over the menu's forest — that fades with
/// the camera rather than on a timer.
///
/// Its volume follows CameraPan.Darkness: full while the camera rests on the
/// scene, silent once it has panned into the dark. The scene change happens
/// on black, so the loop is already gone when its scene unloads; there is no
/// cut. Coming back, it rises with the camera. Fades in from silence on a
/// plain load too, so the menu never starts with a wall of sound.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class AmbienceLoop : MonoBehaviour
{
    [Tooltip("Optional. The scene camera's pan. Empty: no camera-linked fade.")]
    [SerializeField] private CameraPan cameraPan;

    [Tooltip("The loop's volume at rest, before the mixer.")]
    [SerializeField, Range(0f, 1f)] private float volume = 0.6f;

    [Tooltip("Seconds to fade in when the scene starts.")]
    [SerializeField] private float fadeInSeconds = 2f;

    [Tooltip("Shapes the camera fade. Above 1 keeps the wind loud longer and " +
             "drops it near the end of the pan, as the screen goes black.")]
    [SerializeField, Range(0.25f, 4f)] private float darknessCurve = 1.5f;

    private AudioSource source;
    private float startFade;

    private void Awake()
    {
        source = GetComponent<AudioSource>();
        source.loop = true;
        source.volume = 0f;
    }

    private void Start()
    {
        if (!source.isPlaying) source.Play();
    }

    private void Update()
    {
        startFade = fadeInSeconds > 0f
            ? Mathf.Min(1f, startFade + Time.deltaTime / fadeInSeconds)
            : 1f;

        float light = 1f;
        if (cameraPan != null) light = 1f - Mathf.Pow(cameraPan.Darkness, darknessCurve);

        source.volume = volume * startFade * light;
    }
}
