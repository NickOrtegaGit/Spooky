using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// The full-screen scare a caught player sees, on their screen only. It pops
/// on — no slide — plays one jumpscare clip, and is gone when it ends. The
/// monster stands channeling and the trail waits until then. See
/// Docs/Capture and Rescue.md.
///
/// Put it on an object that stays active (the HUD canvas, say); Root is the
/// child that is shown and hidden. Each entry's clip animates Animated —
/// an Image with an Animator — and its length is how long the capture
/// pauses. The host picks which entry plays, so its copy of this list must
/// match everyone's (it is the same scene, so it does).
///
/// The canvas is Screen Space – Camera on the main camera, so the VHS pass
/// distorts the scare along with everything else.
/// </summary>
public class JumpscarePanel : MonoBehaviour
{
    [System.Serializable]
    private class Jumpscare
    {
        [Tooltip("Made by dragging the frames onto Animated's Image in the " +
                 "Animation window. Loop Time off.")]
        public AnimationClip clip;

        [Tooltip("Optional. One is picked at random each time it plays, so " +
                 "the same scare does not always sound the same.")]
        public AudioClip[] sounds;
    }

    public static JumpscarePanel Instance { get; private set; }

    /// <summary>
    /// A scare is on screen. The room blackout steps aside meanwhile: this
    /// canvas renders through the camera to get the VHS look, so the
    /// blackout would otherwise cut holes in it.
    /// </summary>
    public static bool IsShowing => Instance != null && Instance.hideAt >= 0f;

    [Tooltip("Shown while a scare plays, hidden otherwise. A child of this " +
             "object, so this script keeps running while it is off.")]
    [SerializeField] private GameObject root;

    [Tooltip("The Image's Animator the clips play on. Leave its Controller " +
             "empty — clips are played on it directly.")]
    [SerializeField] private Animator animated;

    [SerializeField] private AudioSource audioSource;

    [Tooltip("One is picked at random per capture.")]
    [SerializeField] private Jumpscare[] jumpscares;

    [Tooltip("How long the capture pauses for an entry with no clip.")]
    [SerializeField, Min(0f)] private float secondsWithoutClip = 1.5f;

    private PlayableGraph graph;
    private float hideAt = -1f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"Two JumpscarePanels: '{Instance.name}' and '{name}'. Using the first.", this);
            return;
        }
        Instance = this;

        if (root != null) root.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        StopClip();
    }

    /// <summary>Host only. Which scare to play; -1 when there are none.</summary>
    public int PickIndex()
    {
        return jumpscares != null && jumpscares.Length > 0 ? Random.Range(0, jumpscares.Length) : -1;
    }

    /// <summary>How long that scare lasts — how long the capture pauses.</summary>
    public float SecondsOf(int index)
    {
        if (!IsValid(index)) return 0f;
        AnimationClip clip = jumpscares[index].clip;
        return clip != null ? clip.length : secondsWithoutClip;
    }

    /// <summary>The caught player's client: pop the scare on.</summary>
    public void Play(int index)
    {
        if (!IsValid(index)) return;

        Jumpscare scare = jumpscares[index];
        if (root != null) root.SetActive(true);

        StopClip();
        if (scare.clip != null && animated != null)
        {
            // Root was just switched on; the Animator has to be live to bind.
            animated.Rebind();
            AnimationPlayableUtilities.PlayClip(animated, scare.clip, out graph);
        }

        AudioClip sound = PickSound(scare);
        if (sound != null && audioSource != null) audioSource.PlayOneShot(sound);

        hideAt = Time.time + SecondsOf(index);
    }

    private void Update()
    {
        if (hideAt < 0f || Time.time < hideAt) return;

        hideAt = -1f;
        StopClip();
        if (root != null) root.SetActive(false);
    }

    /// <summary>
    /// Local, not the host's pick: only the caught player hears it, so
    /// nobody else has to agree on which.
    /// </summary>
    private static AudioClip PickSound(Jumpscare scare)
    {
        if (scare.sounds == null || scare.sounds.Length == 0) return null;
        return scare.sounds[Random.Range(0, scare.sounds.Length)];
    }

    private void StopClip()
    {
        if (graph.IsValid()) graph.Destroy();
    }

    private bool IsValid(int index) => jumpscares != null && index >= 0 && index < jumpscares.Length;
}
