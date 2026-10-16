using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The click every on-screen button makes. Hooks itself onto every Button in
/// each scene as it loads — inactive ones too, like the Join panel's — so a
/// new button needs no wiring.
///
/// Lives on the persistent NetworkManager object. A button that loads a scene
/// (Host, Continue) would cut its own click off if the sound played from that
/// scene; played from here, it survives the change.
///
/// Local and 2D, through the mixer's UI group: menu feedback for you, never
/// heard by anyone else.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class UISounds : MonoBehaviour
{
    public static UISounds Instance { get; private set; }

    [Tooltip("Played when any button is pressed.")]
    [SerializeField] private AudioClip clickClip;

    [Tooltip("A touch of variation so rapid presses do not sound mechanical.")]
    [SerializeField, Range(0f, 0.2f)] private float pitchVariation = 0.03f;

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

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // The menu is already loaded by the time this object starts.
    private void Start()
    {
        if (Instance == this) HookButtons();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Instance == this) HookButtons();
    }

    private void HookButtons()
    {
        Button[] buttons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (Button button in buttons)
        {
            // Remove first, so a button that survives a scene load is never
            // hooked twice.
            button.onClick.RemoveListener(PlayClick);
            button.onClick.AddListener(PlayClick);
        }
    }

    /// <summary>For actions that work like a button without being one — a key that does a button's job.</summary>
    public static void Click()
    {
        if (Instance != null) Instance.PlayClick();
    }

    private void PlayClick()
    {
        if (clickClip == null) return;

        source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        source.PlayOneShot(clickClip);
    }
}
