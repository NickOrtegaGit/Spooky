using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Slow vertical camera pans into and out of darkness, so the menu, the
/// character screen and the van feel like one continuous shot. Each scene's
/// camera carries one.
///
/// On load it reads ScreenTransition and, if asked, starts a screen's worth
/// above or below its rest position — somewhere with nothing drawn, so the
/// camera's black background is all that shows — and pans home. Leaving is
/// the reverse, and the scene load happens once the screen is black.
///
/// The camera's Background must be the same black as the art's darkest
/// area, or the seam shows.
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraPan : MonoBehaviour
{
    public enum Direction { Up, Down }

    [Tooltip("How far past rest the camera goes into the dark, in world units. " +
             "Must clear everything drawn: at camera Size 10 the view is 20 " +
             "units tall, so at least 20 plus however far the art reaches.")]
    [SerializeField] private float distance = 24f;

    [SerializeField] private float duration = 2.5f;
    [SerializeField] private AnimationCurve ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Tooltip("Round the camera to whole art pixels while moving, so pixel art " +
             "steps rather than shimmers.")]
    [SerializeField] private bool snapToPixels = true;
    [SerializeField] private float pixelsPerUnit = 16f;

    [Header("Cued entry")]
    [Tooltip("None: enter as the previous scene asked, as soon as this one " +
             "loads. Otherwise: start in the dark on this side and wait — " +
             "something calls PlayEntry when the scene is ready to be seen.")]
    [SerializeField] private ScreenTransition.Entry cuedEntry = ScreenTransition.Entry.None;

    [Header("UI")]
    [Tooltip("Optional. The screen's overlay UI, faded out while the camera " +
             "moves — an overlay does not travel with the camera.")]
    [SerializeField] private CanvasGroup ui;
    [SerializeField] private float uiFadeDuration = 0.4f;

    [Tooltip("Optional. Slide this UI with the world instead of fading it: it " +
             "moves exactly as the scene does, so it scrolls in as if it were " +
             "part of the scene. A child of the canvas holding all its UI " +
             "(stretched to fill), not the canvas itself.")]
    [SerializeField] private RectTransform slideUi;

    private Vector3 rest;
    private Coroutine running;
    private Camera cam;
    private Canvas slideCanvas;
    private Vector2 slideRest;

    public bool IsPanning => running != null;

    /// <summary>
    /// 0 at rest, 1 a full pan distance away in the dark. Anything that should
    /// fade with the shot — ambience — can follow this instead of timing its
    /// own fade against the pan.
    /// </summary>
    public float Darkness => distance > 0f
        ? Mathf.Clamp01(Mathf.Abs(transform.position.y - rest.y) / distance)
        : 0f;

    /// <summary>True while a cued entry is parked in the dark, waiting for PlayEntry.</summary>
    public bool IsWaitingForCue { get; private set; }

    private void Awake()
    {
        rest = transform.position;
        cam = GetComponent<Camera>();

        if (slideUi != null)
        {
            slideRest = slideUi.anchoredPosition;
            slideCanvas = slideUi.GetComponentInParent<Canvas>();
        }

        // Always consumed, so a cued scene does not leave the note for the next.
        ScreenTransition.Entry entry = ScreenTransition.Take();

        if (cuedEntry != ScreenTransition.Entry.None)
        {
            ParkInDark(cuedEntry);
            IsWaitingForCue = true;
            return;
        }

        if (entry == ScreenTransition.Entry.None) return;

        ParkInDark(entry);
        running = StartCoroutine(PanInRoutine());
    }

    /// <summary>Releases a cued entry: pans from the dark into the scene.</summary>
    public void PlayEntry()
    {
        if (!IsWaitingForCue) return;
        IsWaitingForCue = false;
        PanIn();
    }

    /// <summary>Hide the UI and start in the dark before the first frame draws.</summary>
    private void ParkInDark(ScreenTransition.Entry entry)
    {
        float side = entry == ScreenTransition.Entry.FromAbove ? 1f : -1f;
        transform.position = rest + Vector3.up * (distance * side);
        SetUi(0f, false);
    }

    /// <summary>Pans into the dark, then calls onDark with the screen fully black.</summary>
    public void PanOut(Direction direction, Action onDark)
    {
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(PanOutRoutine(direction, onDark));
    }

    /// <summary>Pans back to rest from wherever the camera is — for a transition that was abandoned.</summary>
    public void PanIn()
    {
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(PanInRoutine());
    }

    private IEnumerator PanInRoutine()
    {
        yield return Move(transform.position, rest);
        yield return FadeUi(1f);

        SetUi(1f, true);
        running = null;
    }

    private IEnumerator PanOutRoutine(Direction direction, Action onDark)
    {
        SetUi(ui != null ? ui.alpha : 0f, false);
        StartCoroutine(FadeUi(0f));

        float side = direction == Direction.Up ? 1f : -1f;
        yield return Move(transform.position, rest + Vector3.up * (distance * side));

        running = null;
        onDark?.Invoke();
    }

    private IEnumerator Move(Vector3 from, Vector3 to)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            Place(Vector3.Lerp(from, to, ease.Evaluate(t / duration)));
            yield return null;
        }

        Place(to);
    }

    private void Place(Vector3 position)
    {
        if (snapToPixels && pixelsPerUnit > 0f)
        {
            position.x = Mathf.Round(position.x * pixelsPerUnit) / pixelsPerUnit;
            position.y = Mathf.Round(position.y * pixelsPerUnit) / pixelsPerUnit;
        }

        transform.position = position;
    }

    /// <summary>
    /// Keeps sliding UI at the same on-screen offset as the world: the
    /// camera's distance from rest, converted from world units to canvas
    /// units. Far out in the dark that puts it well off screen.
    /// </summary>
    private void LateUpdate()
    {
        if (slideUi == null || cam == null || slideCanvas == null) return;

        float scaleFactor = slideCanvas.rootCanvas.scaleFactor > 0f ? slideCanvas.rootCanvas.scaleFactor : 1f;
        float canvasUnitsPerWorldUnit = Screen.height / (2f * cam.orthographicSize) / scaleFactor;

        slideUi.anchoredPosition = slideRest + Vector2.up * ((rest.y - transform.position.y) * canvasUnitsPerWorldUnit);
    }

    private IEnumerator FadeUi(float target)
    {
        if (ui == null) yield break;

        // Sliding UI arrives by moving, not by fading.
        if (slideUi != null)
        {
            ui.alpha = 1f;
            yield break;
        }

        float start = ui.alpha;
        for (float t = 0f; t < uiFadeDuration; t += Time.deltaTime)
        {
            ui.alpha = Mathf.Lerp(start, target, t / uiFadeDuration);
            yield return null;
        }

        ui.alpha = target;
    }

    private void SetUi(float alpha, bool interactable)
    {
        if (ui == null) return;

        ui.alpha = slideUi != null ? 1f : alpha;
        ui.interactable = interactable;
        ui.blocksRaycasts = interactable;
    }
}
