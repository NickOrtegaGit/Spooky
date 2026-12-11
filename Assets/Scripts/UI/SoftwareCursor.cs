using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The mouse cursor as a pixel-art sprite drawn inside the game, so the VHS
/// and CRT pass covers it like everything else. A hardware cursor
/// (Cursor.SetCursor) is drawn by the operating system on top of the finished
/// frame and can never be affected.
///
/// Lives on the persistent NetworkManager object and builds its own canvas,
/// re-attached to each scene's main camera as scenes load. Whenever the real
/// cursor would be visible it hides the system one and draws the sprite;
/// while CursorControl has it locked for play, the sprite hides too.
///
/// Sized in whole screen pixels per art pixel, about one art pixel per row of
/// the 320-row screen, so it matches the art's grid and stays crisp.
/// </summary>
public class SoftwareCursor : MonoBehaviour
{
    public static SoftwareCursor Instance { get; private set; }

    [SerializeField] private Sprite cursorSprite;

    [Tooltip("The click point, in art pixels from the sprite's TOP-LEFT corner — " +
             "the tip of an arrow, the centre of a crosshair.")]
    [SerializeField] private Vector2 hotspot = Vector2.zero;

    [Tooltip("The art's height in pixels at camera Size 10. One art pixel is " +
             "about screen height / this many screen pixels.")]
    [SerializeField] private float artRows = 320f;

    [Tooltip("Distance in front of the camera. Smaller than any other " +
             "Screen Space - Camera canvas, so the cursor draws in front.")]
    [SerializeField] private float planeDistance = 1f;

    [SerializeField] private int sortingOrder = 1000;

    private Canvas canvas;
    private RectTransform canvasRect;
    private Image image;
    private int sizedForHeight;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            if (Instance.gameObject == gameObject) Destroy(this);
            return;
        }
        Instance = this;

        BuildCanvas();
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start() => AttachToCamera();

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachToCamera();

    private void BuildCanvas()
    {
        var canvasObject = new GameObject("SoftwareCursorCanvas", typeof(Canvas));
        canvasObject.transform.SetParent(transform, false);

        canvas = canvasObject.GetComponent<Canvas>();
        canvas.sortingOrder = sortingOrder;
        canvas.pixelPerfect = true;
        canvasRect = (RectTransform)canvasObject.transform;

        var imageObject = new GameObject("Cursor", typeof(Image));
        imageObject.transform.SetParent(canvasObject.transform, false);

        image = imageObject.GetComponent<Image>();
        image.sprite = cursorSprite;
        image.raycastTarget = false;   // never block the buttons it points at
        image.enabled = false;

        // The pivot is the hotspot, so placing the image at the mouse puts the
        // click point exactly under it.
        if (cursorSprite != null)
        {
            Vector2 size = cursorSprite.rect.size;
            image.rectTransform.pivot = new Vector2(hotspot.x / size.x, 1f - hotspot.y / size.y);
        }
    }

    /// <summary>
    /// Each scene brings its own main camera. Rendering through it is what
    /// puts the cursor under the VHS pass; without one — mid-load — it falls
    /// back to overlay so it never vanishes.
    /// </summary>
    private void AttachToCamera()
    {
        if (canvas == null) return;

        Camera main = Camera.main;
        if (main != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = main;
            canvas.planeDistance = planeDistance;
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }
    }

    private void LateUpdate()
    {
        if (Instance != this || image == null || cursorSprite == null) return;

        // The camera can be destroyed with its scene before the next one's
        // load event; reattach rather than draw through nothing.
        if (canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == null) AttachToCamera();

        // A mouse minigame draws its own pointer (the colouring page's crayon).
        bool minigamePointer = MinigameRunner.Instance != null && MinigameRunner.Instance.WantsPointer;
        bool show = Cursor.lockState != CursorLockMode.Locked && Mouse.current != null && !minigamePointer;
        image.enabled = show;
        if (!show) return;

        // CursorControl turns the system cursor back on whenever it unlocks;
        // ours replaces it.
        Cursor.visible = false;

        if (Screen.height != sizedForHeight) Resize();

        Vector2 mouse = Mouse.current.position.ReadValue();
        Camera eventCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, mouse, eventCamera, out Vector2 local))
        {
            image.rectTransform.localPosition = local;
        }
    }

    private void Resize()
    {
        sizedForHeight = Screen.height;

        int screenPixelsPerArtPixel = Mathf.Max(1, Mathf.RoundToInt(Screen.height / Mathf.Max(artRows, 1f)));
        float scaleFactor = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;

        image.rectTransform.sizeDelta = cursorSprite.rect.size * screenPixelsPerArtPixel / scaleFactor;
    }

    private void OnApplicationFocus(bool focused)
    {
        // Leaving the window: let the operating system have its cursor back.
        // Coming back: hide it now, not a frame later.
        Cursor.visible = !focused;
    }
}
