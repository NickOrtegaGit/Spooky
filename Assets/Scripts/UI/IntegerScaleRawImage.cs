using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Sizes a RawImage so every texel of its texture lands on a whole number of
/// screen pixels — pixel art filmed into a RenderTexture stays crisp and even.
///
/// A Scale With Screen Size canvas resizes UI by an arbitrary factor, so a
/// 64px texture in a 512-unit RawImage might show at 8.5 screen pixels per
/// art pixel: some columns round to 8, others to 9, and the art looks
/// lumpy. This picks the largest whole multiple that fits and converts it
/// back into canvas units.
///
/// Turn on Pixel Perfect on the canvas as well, so the image's position snaps
/// to whole pixels; an integer size on a half-pixel position still smears.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class IntegerScaleRawImage : MonoBehaviour
{
    [Tooltip("Largest share of the screen height the image may take. The " +
             "biggest whole-number scale that fits under this is used.")]
    [SerializeField, Range(0.1f, 1f)] private float maxScreenHeight = 0.5f;

    [Tooltip("Never scale below this, even on a tiny window.")]
    [SerializeField] private int minScale = 1;

    private RawImage image;
    private RectTransform rect;
    private Canvas canvas;

    private int appliedWidth;
    private int appliedHeight;
    private Texture appliedTexture;

    /// <summary>Screen pixels per texel, as last applied.</summary>
    public int Scale { get; private set; }

    private void Awake()
    {
        image = GetComponent<RawImage>();
        rect = (RectTransform)transform;
        canvas = GetComponentInParent<Canvas>();
    }

    private void OnEnable() => appliedTexture = null;

    private void LateUpdate()
    {
        // Only redo the math when something that affects it changed.
        if (Screen.width == appliedWidth && Screen.height == appliedHeight
            && image.texture == appliedTexture) return;

        Apply();
    }

    private void Apply()
    {
        Texture texture = image.texture;
        if (texture == null || canvas == null) return;

        float scaleFactor = canvas.rootCanvas.scaleFactor;
        if (scaleFactor <= 0f) return;

        Scale = Mathf.Max(minScale,
            Mathf.FloorToInt(Screen.height * maxScreenHeight / texture.height));

        // Size wanted on screen, in pixels, converted to canvas units.
        var screenSize = new Vector2(texture.width * Scale, texture.height * Scale);
        rect.sizeDelta = screenSize / scaleFactor;

        appliedWidth = Screen.width;
        appliedHeight = Screen.height;
        appliedTexture = texture;
    }
}
