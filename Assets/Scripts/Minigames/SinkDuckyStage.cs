using UnityEngine;

/// <summary>
/// The off-screen physics stage the sink-ducky minigame plays on: the drain
/// pipe and its obstacles, the string's anchor, the hook, the duck, and the
/// camera filming it all into a RenderTexture.
///
/// A scene singleton, like DishStackStage — the minigame panel is a prefab and
/// cannot hold references to scene objects, so it looks this up at runtime.
///
/// Lay the course out top to bottom in world space, far from the house and
/// the dish stage. The hook really travels down through it; the camera
/// follows, so on screen the hook stays put and the pipe scrolls.
/// </summary>
public class SinkDuckyStage : MonoBehaviour
{
    public static SinkDuckyStage Instance { get; private set; }

    [Header("Rig")]
    [Tooltip("Kinematic Rigidbody2D at the top of the string. Moved by A/D " +
             "and the descent; never by physics.")]
    [SerializeField] private Rigidbody2D anchor;

    [Tooltip("The hook. Needs a DistanceJoint2D connected to the anchor — " +
             "the minigame configures its length.")]
    [SerializeField] private SinkHook hook;

    [Tooltip("The string, drawn from anchor to hook. Two positions.")]
    [SerializeField] private LineRenderer rope;

    [Tooltip("The camera filming the stage. Follows the anchor vertically only.")]
    [SerializeField] private Transform stageCamera;

    [Header("Course")]
    [Tooltip("Where the anchor starts, and where the run ends on the way back up.")]
    [SerializeField] private Transform startPoint;

    [Tooltip("Optional. The hook must climb past this height to finish. " +
             "Empty: the height the hook started at.")]
    [SerializeField] private Transform finishLine;

    [Tooltip("Where the hook should hang when the descent stops — level with the duck.")]
    [SerializeField] private Transform duckyLevel;

    [Tooltip("The duck: a solid (non-trigger) collider with its sprite. Hidden once hooked.")]
    [SerializeField] private Collider2D ducky;

    [Tooltip("How far left and right the anchor may go — the pipe's inner walls.")]
    [SerializeField] private Transform leftLimit;
    [SerializeField] private Transform rightLimit;

    [Header("Sound")]
    [Tooltip("Optional. Plays the clang. Set to 2D — the stage is far from the " +
             "listener in the house.")]
    [SerializeField] private AudioSource audioSource;

    public Rigidbody2D Anchor => anchor;
    public SinkHook Hook => hook;
    public LineRenderer Rope => rope;
    public Transform StageCamera => stageCamera;
    public Transform StartPoint => startPoint;
    public Transform DuckyLevel => duckyLevel;
    public Transform FinishLine => finishLine;
    public Collider2D Ducky => ducky;
    public float LeftX => leftLimit != null ? leftLimit.position.x : float.NegativeInfinity;
    public float RightX => rightLimit != null ? rightLimit.position.x : float.PositiveInfinity;
    public AudioSource AudioSource => audioSource;

    /// <summary>
    /// How far the camera sits above or below the start point in the scene
    /// as laid out. Measured once on load: the camera moves during a run, so
    /// measuring at the start of a retry would capture where the last run
    /// left it.
    /// </summary>
    public float CameraOffsetY { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (stageCamera != null && startPoint != null)
        {
            CameraOffsetY = stageCamera.position.y - startPoint.position.y;
        }

        // The stage sits far from the AudioListener; a 3D source would be inaudible.
        if (audioSource != null) audioSource.spatialBlend = 0f;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
