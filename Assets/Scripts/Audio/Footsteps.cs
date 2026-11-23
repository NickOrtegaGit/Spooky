using UnityEngine;

/// <summary>
/// Footsteps for anything that walks — a player or the monster — played on
/// every client that can see it.
///
/// Nothing is networked: movement already is. Each client watches this copy
/// move and plays a step every stride length it covers, so the host, the
/// owner and every remote client hear the same footsteps without a single
/// message. Walk versus run is read from the animator on the same object
/// (PlayerAnimator, MonsterAnimator — any IFootstepSource), so the sound
/// always matches the animation on screen.
///
/// Steps are triggered by distance rather than animation events: a stride is
/// a stride however fast it moves, so the rhythm cannot drift out of
/// step with speed.
/// </summary>
public class Footsteps : MonoBehaviour
{
    [Tooltip("Positional source on this object. Output: the mixer's SFX group.")]
    [SerializeField] private AudioSource audioSource;

    [Header("Clips")]
    [Tooltip("Single footfalls. Six or more hides the repetition.")]
    [SerializeField] private AudioClip[] walkClips;

    [Tooltip("Running footfalls — sprinting, or the monster chasing. Empty: " +
             "running uses the walk clips.")]
    [SerializeField] private AudioClip[] sprintClips;

    [Header("Rhythm")]
    [Tooltip("World units between steps while walking.")]
    [SerializeField] private float walkStride = 1.25f;

    [Tooltip("World units between steps while sprinting. Longer than walking — " +
             "running strides are longer — though steps still come faster.")]
    [SerializeField] private float sprintStride = 1.6f;

    [Tooltip("How far it moves from standing before the first step " +
             "plays, so starting to walk sounds immediate.")]
    [SerializeField] private float firstStepDistance = 0.25f;

    [Header("Variation")]
    [SerializeField, Range(0f, 0.3f)] private float pitchVariation = 0.08f;
    [SerializeField, Range(0f, 0.5f)] private float volumeVariation = 0.1f;

    [Tooltip("Your own footsteps, relative to other players'. Below 1 keeps " +
             "them from crowding out everything else you hear.")]
    [SerializeField, Range(0f, 1f)] private float ownVolume = 0.7f;

    [Tooltip("A jump bigger than this in one frame is a teleport — a spawn or a " +
             "door push — not walking, and makes no steps.")]
    [SerializeField] private float teleportDistance = 1f;

    private IFootstepSource source;
    private Vector3 lastPosition;
    private float travelled;
    private AudioClip lastClip;

    private void Awake()
    {
        source = GetComponent<IFootstepSource>();
        if (source == null) Debug.LogError("Footsteps needs an IFootstepSource (PlayerAnimator, MonsterAnimator) on the same object.", this);
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
    }

    private void OnEnable()
    {
        lastPosition = transform.position;
        travelled = walkStride - firstStepDistance;
    }

    private void Update()
    {
        if (source == null) return;

        Vector3 position = transform.position;
        float moved = Vector2.Distance(position, lastPosition);
        lastPosition = position;

        if (moved > teleportDistance) return;

        // The replicated moving flag, not this frame's distance: a host's copy
        // can move only on physics frames, and reading frame-by-frame would
        // treat every frame in between as stopping.
        if (!source.IsMoving)
        {
            travelled = walkStride - firstStepDistance;
            return;
        }

        bool sprinting = source.IsSprinting;
        float stride = sprinting ? sprintStride : walkStride;

        travelled += moved;
        if (travelled < stride) return;

        travelled -= stride;

        // A long stretch of a big gap (a stall, a hitch) should not unload
        // a burst of queued-up steps.
        if (travelled > stride) travelled = 0f;

        bool useSprint = sprinting && sprintClips != null && sprintClips.Length > 0;
        PlayStep(useSprint ? sprintClips : walkClips);
    }

    private void PlayStep(AudioClip[] clips)
    {
        if (audioSource == null || clips == null || clips.Length == 0) return;

        AudioClip clip = PickClip(clips);
        if (clip == null) return;

        float volume = 1f + Random.Range(-volumeVariation, volumeVariation);
        if (source.IsOwnSteps) volume *= ownVolume;

        audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        audioSource.PlayOneShot(clip, volume);
    }

    /// <summary>Random, but never the same clip twice running — repeats are what give footsteps away.</summary>
    private AudioClip PickClip(AudioClip[] clips)
    {
        if (clips.Length == 1) return clips[0];

        AudioClip clip;
        int guard = 0;
        do
        {
            clip = clips[Random.Range(0, clips.Length)];
        } while (clip == lastClip && ++guard < 8);

        lastClip = clip;
        return clip;
    }
}
