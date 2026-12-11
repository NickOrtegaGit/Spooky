using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A child's colouring page: colour the drawing inside the lines. Hold left
/// click for the small crayon, right click for the big one. Colour enough of
/// it and the task is done; spill too much outside the lines and the page
/// rips. See Docs/Tasks.md.
///
/// Each drawing is three or four full-canvas images of the same size, all
/// Read/Write enabled:
///
///   Paper         the blank page, drawn underneath
///   Lines         the outline, drawn on top; pixels under it are neutral
///   Fill          every colourable pixel, in the colour it ends up;
///                 transparent is outside the lines
///   Pre-coloured  optional; what a kid already did
///
/// The page is one texture built here and shown on the Page RawImage, so
/// nothing about it is set up per drawing beyond the four images.
/// </summary>
public class ColouringMinigame : PanelMinigame
{
    [Serializable]
    public class Drawing
    {
        public Texture2D paper;
        public Texture2D lines;
        public Texture2D fill;

        [Tooltip("Optional. Starts coloured in.")]
        public Texture2D preColoured;
    }

    // What a pixel of the page is, for the rules.
    private const byte Neutral = 0;
    private const byte Inside = 1;
    private const byte Outside = 2;

    [Header("Page")]
    [Tooltip("Shows the page. Give it IntegerScaleRawImage.")]
    [SerializeField] private RawImage page;

    [Tooltip("One is picked at random each time the panel opens.")]
    [SerializeField] private Drawing[] drawings;

    [Header("Crayons")]
    [Tooltip("Left click. Radius in page pixels: 1 is 3 across.")]
    [SerializeField, Min(0)] private int smallRadius = 1;

    [Tooltip("Right click. 4 is 9 across.")]
    [SerializeField, Min(0)] private int bigRadius = 4;

    [Tooltip("Chance each pixel on a stamp's rim is coloured. Under 1 gives the " +
             "ragged, waxy edge of a crayon; 1 is a clean circle.")]
    [SerializeField, Range(0f, 1f)] private float edgeCoverage = 0.6f;

    [Tooltip("How much each coloured pixel's shade varies, for crayon grain.")]
    [SerializeField, Range(0f, 0.5f)] private float grain = 0.12f;

    [Tooltip("Colour scribbled outside the lines before the crayon has touched " +
             "any part of the drawing. After that it is the last colour used.")]
    [SerializeField] private Color32 startingCrayon = new Color32(102, 57, 49, 255);

    [Tooltip("Optional. Follows the mouse and takes the crayon's colour. Put its " +
             "pivot on the tip.")]
    [SerializeField] private Graphic crayonCursor;

    [Header("Lighting")]
    [Tooltip("Lights the page like the other minigames' stages: a dim ambient " +
             "everywhere and a spotlight. 2D lights do not reach UI, so it is " +
             "done here, per page pixel.")]
    [SerializeField] private bool lit = true;

    [Tooltip("What the page gets outside the spotlight.")]
    [SerializeField] private Color ambient = new Color(0.12f, 0.14f, 0.22f);

    [Tooltip("The dish stage's Spot Light 2D colour.")]
    [SerializeField] private Color lightColour = new Color(0.572f, 0.585f, 0.174f);

    [SerializeField, Min(0f)] private float lightIntensity = 1.6f;

    [Tooltip("Where the spotlight points, across and up the page: 0,0 is the " +
             "bottom-left corner, 1,1 the top-right.")]
    [SerializeField] private Vector2 lightCentre = new Vector2(0.5f, 0.55f);

    [Tooltip("Spotlight radius, in page pixels.")]
    [SerializeField, Min(1f)] private float lightRadius = 48f;

    [Tooltip("How fast the light fades toward its edge. 1 is linear; higher " +
             "keeps the middle bright and the edge dark.")]
    [SerializeField, Min(0.1f)] private float lightFalloff = 1.5f;

    [Tooltip("0 fades smoothly. A few steps (3–5) bands the light like pixel art.")]
    [SerializeField, Min(0)] private int lightBands = 0;

    [Tooltip("The spotlight follows the crayon instead of staying put.")]
    [SerializeField] private bool lightFollowsCrayon = false;

    [Header("Rules")]
    [Tooltip("Share of the colourable area to colour for the task to complete.")]
    [SerializeField, Range(0.5f, 1f)] private float completeAt = 0.92f;

    [Tooltip("Spill allowed outside the lines, as a share of the colourable " +
             "area. Reaching it rips the page.")]
    [SerializeField, Range(0f, 0.5f)] private float ripAt = 0.06f;

    [Header("Ending")]
    [Tooltip("Seconds to see the finished page before the panel slides away.")]
    [SerializeField] private float finishedSeconds = 0.6f;

    [SerializeField] private float ripShakeSeconds = 0.4f;

    [Tooltip("How far the page shakes when it rips, in canvas units.")]
    [SerializeField] private float ripShakeDistance = 14f;

    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip ripSound;

    [Header("Leaving")]
    [Tooltip("Abandons the task. The next attempt starts on a fresh page.")]
    [SerializeField] private Key quitKey = Key.X;

    private Texture2D shown;
    private Color32[] pixels;
    private Color32[] litPixels;
    private Vector2 lightPoint;
    private bool lightMoved;
    private Color32[] linePixels;
    private Color32[] fillPixels;
    private Color32[] paperPixels;
    private byte[] kind;
    private bool[] coloured;
    private int width;
    private int height;

    private int insideTotal;
    private int insideColoured;
    private int spilled;
    private Color32 crayon;
    private bool dirty;
    private bool ready;
    private bool over;

    private bool stroking;
    private Vector2 lastPoint;

    public override bool UsesPointer => true;

    private bool Ripped => spilled > 0 && spilled >= ripAt * insideTotal;

    /// <summary>Share of the colourable area coloured so far, 0 to 1.</summary>
    public float Coverage => insideTotal > 0 ? (float)insideColoured / insideTotal : 0f;

    /// <summary>Spill so far as a share of the rip limit, 0 to 1 — for a warning.</summary>
    public float SpillWarning => ripAt > 0f && insideTotal > 0 ? Mathf.Clamp01(spilled / (ripAt * insideTotal)) : 0f;

    protected override void OnBegin()
    {
        // Build the page first, so it is on the panel as it slides up.
        ready = BuildPage();
        if (crayonCursor != null) crayonCursor.enabled = false;
        base.OnBegin();
    }

    protected override void OnPanelReady()
    {
        if (!ready)
        {
            Debug.LogError("ColouringMinigame has no usable drawing; completing so the " +
                           "player is not stuck in an empty panel.", this);
            over = true;
            EndWithSuccess();
        }
    }

    protected override void OnEnd()
    {
        over = true;
        if (shown != null) Destroy(shown);
    }

    /// <summary>Picks a drawing and builds the page and the rules from its images.</summary>
    private bool BuildPage()
    {
        if (page == null || drawings == null || drawings.Length == 0) return false;

        Drawing drawing = drawings[UnityEngine.Random.Range(0, drawings.Length)];
        if (drawing == null || drawing.paper == null || drawing.lines == null || drawing.fill == null) return false;

        width = drawing.paper.width;
        height = drawing.paper.height;

        if (!Readable(drawing.paper) || !Readable(drawing.lines) || !Readable(drawing.fill) ||
            drawing.preColoured != null && !Readable(drawing.preColoured)) return false;

        paperPixels = drawing.paper.GetPixels32();
        linePixels = drawing.lines.GetPixels32();
        fillPixels = drawing.fill.GetPixels32();
        Color32[] startPixels = drawing.preColoured != null ? drawing.preColoured.GetPixels32() : null;

        int count = width * height;
        pixels = new Color32[count];
        kind = new byte[count];
        coloured = new bool[count];
        insideTotal = insideColoured = spilled = 0;

        for (int i = 0; i < count; i++)
        {
            if (linePixels[i].a > 0) kind[i] = Neutral;
            else if (fillPixels[i].a > 0) kind[i] = Inside;
            else kind[i] = Outside;

            if (kind[i] == Inside) insideTotal++;

            bool started = startPixels != null && startPixels[i].a > 0 && kind[i] != Neutral;
            if (started)
            {
                coloured[i] = true;
                if (kind[i] == Inside) insideColoured++;
            }

            pixels[i] = Compose(i, started ? startPixels[i] : default);
        }

        if (insideTotal == 0) return false;

        shown = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "Colouring page",
        };
        litPixels = new Color32[count];
        lightPoint = new Vector2(lightCentre.x * width, lightCentre.y * height);
        dirty = true;
        LateUpdate();
        page.texture = shown;

        crayon = startingCrayon;
        return true;
    }

    private bool Readable(Texture2D texture)
    {
        bool sameSize = texture.width == width && texture.height == height;
        if (!texture.isReadable) Debug.LogError($"ColouringMinigame: turn on Read/Write for {texture.name}.", texture);
        else if (!sameSize) Debug.LogError($"ColouringMinigame: {texture.name} is not the paper's size.", texture);
        return texture.isReadable && sameSize;
    }

    /// <summary>Lines over crayon over paper.</summary>
    private Color32 Compose(int i, Color32 colour)
    {
        if (linePixels[i].a > 0) return Over(linePixels[i], paperPixels[i]);
        return colour.a > 0 ? Over(colour, paperPixels[i]) : paperPixels[i];
    }

    private static Color32 Over(Color32 top, Color32 under) =>
        top.a == 255 ? top : Color32.Lerp(under, top, top.a / 255f);

    private void Update()
    {
        if (over || !ready) return;

        Vector2 point;
        bool onPage = TryPagePoint(out point);
        MoveCursor(onPage);

        if (lit && lightFollowsCrayon && onPage && point != lightPoint)
        {
            lightPoint = point;
            lightMoved = true;
        }

        if (!InputReady) return;

        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard[quitKey].wasPressedThisFrame)
        {
            over = true;
            EndWithFailure();
            return;
        }

        Mouse mouse = Mouse.current;
        bool big = mouse != null && mouse.rightButton.isPressed;
        bool small = mouse != null && mouse.leftButton.isPressed;

        if (!onPage || !big && !small)
        {
            stroking = false;
            return;
        }

        // Stamp the whole way from last frame's point: a fast drag would
        // otherwise leave gaps, and a fast swipe would skip its spill.
        Vector2 from = stroking ? lastPoint : point;
        Stroke(from, point, big ? bigRadius : smallRadius);
        stroking = true;
        lastPoint = point;

        if (Ripped)
        {
            over = true;
            EndWithFailure();
        }
        else if (insideColoured >= completeAt * insideTotal)
        {
            over = true;
            EndWithSuccess();
        }
    }

    private void LateUpdate()
    {
        if (!dirty && !lightMoved || shown == null) return;
        dirty = false;
        lightMoved = false;

        if (lit) Relight();
        shown.SetPixels32(lit ? litPixels : pixels);
        shown.Apply(false);
    }

    /// <summary>The page as it looks under the ambient and the spotlight.</summary>
    private void Relight()
    {
        Color spot = lightColour * lightIntensity;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), lightPoint);
                float strength = Mathf.Pow(Mathf.Clamp01(1f - distance / lightRadius), lightFalloff);
                if (lightBands > 0) strength = Mathf.Ceil(strength * lightBands) / lightBands;

                Color light = ambient + spot * strength;
                int i = x + y * width;
                Color32 c = pixels[i];
                litPixels[i] = new Color32(
                    (byte)Mathf.Min(255f, c.r * light.r),
                    (byte)Mathf.Min(255f, c.g * light.g),
                    (byte)Mathf.Min(255f, c.b * light.b),
                    c.a);
            }
        }
    }

    /// <summary>The mouse in page pixels, x right and y up from the bottom-left corner.</summary>
    private bool TryPagePoint(out Vector2 point)
    {
        point = default;
        if (Mouse.current == null || page == null) return false;

        Canvas canvas = page.canvas;
        Camera eventCamera = canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : canvas.rootCanvas.worldCamera;

        RectTransform rect = page.rectTransform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rect, Mouse.current.position.ReadValue(), eventCamera, out Vector2 local)) return false;

        Rect r = rect.rect;
        float u = (local.x - r.xMin) / r.width;
        float v = (local.y - r.yMin) / r.height;

        point = new Vector2(u * width, v * height);
        return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
    }

    private void MoveCursor(bool onPage)
    {
        if (crayonCursor == null || Mouse.current == null) return;

        crayonCursor.enabled = true;
        crayonCursor.color = crayon;

        RectTransform parent = (RectTransform)crayonCursor.rectTransform.parent;
        Canvas canvas = crayonCursor.canvas;
        Camera eventCamera = canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : canvas.rootCanvas.worldCamera;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                parent, Mouse.current.position.ReadValue(), eventCamera, out Vector2 local))
        {
            crayonCursor.rectTransform.localPosition = local;
        }
    }

    private void Stroke(Vector2 from, Vector2 to, int radius)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to)));
        for (int s = 0; s <= steps; s++)
        {
            Vector2 p = Vector2.Lerp(from, to, (float)s / steps);
            Stamp(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), radius);
        }
    }

    /// <summary>
    /// One crayon dab. Inside the lines it reveals the drawing's colour, and
    /// the crayon takes that colour; outside it scribbles the crayon's
    /// colour and counts as spill. Lines are never coloured.
    /// </summary>
    private void Stamp(int cx, int cy, int radius)
    {
        int centre = Index(cx, cy);
        if (centre >= 0 && kind[centre] == Inside) crayon = fillPixels[centre];

        float rim = (radius - 0.5f) * (radius - 0.5f);
        int reach = radius * radius + radius;

        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                int d2 = dx * dx + dy * dy;
                if (d2 > reach) continue;

                int i = Index(cx + dx, cy + dy);
                if (i < 0 || kind[i] == Neutral || coloured[i]) continue;

                // The rim is patchy, like wax: a second pass fills it in.
                if (d2 > rim && UnityEngine.Random.value > edgeCoverage) continue;

                Color32 colour = kind[i] == Inside ? fillPixels[i] : crayon;
                coloured[i] = true;
                if (kind[i] == Inside) insideColoured++;
                else spilled++;

                pixels[i] = Compose(i, Grain(colour));
                dirty = true;
            }
        }
    }

    private int Index(int x, int y) =>
        x < 0 || y < 0 || x >= width || y >= height ? -1 : x + y * width;

    private Color32 Grain(Color32 colour)
    {
        float shade = 1f - UnityEngine.Random.value * grain;
        return new Color32(
            (byte)(colour.r * shade),
            (byte)(colour.g * shade),
            (byte)(colour.b * shade),
            colour.a);
    }

    protected override IEnumerator EndSequence(bool success)
    {
        if (success)
        {
            if (finishedSeconds > 0f) yield return new WaitForSeconds(finishedSeconds);
            yield break;
        }

        // Quitting is not a rip.
        if (!Ripped) yield break;

        if (audioSource != null && ripSound != null) audioSource.PlayOneShot(ripSound);

        RectTransform rect = page.rectTransform;
        Vector2 rest = rect.anchoredPosition;
        for (float t = 0f; t < ripShakeSeconds; t += Time.deltaTime)
        {
            float strength = ripShakeDistance * (1f - t / ripShakeSeconds);
            rect.anchoredPosition = rest + UnityEngine.Random.insideUnitCircle * strength;
            yield return null;
        }
        rect.anchoredPosition = rest;
    }
}
