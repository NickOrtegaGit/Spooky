using System.Collections;
using UnityEngine;

/// <summary>
/// The menu's opening: a moment of just the night sky, then the title fades
/// in, then Host and Join a beat after it. The buttons cannot be pressed until
/// they have appeared.
///
/// The title can be UI (a CanvasGroup) or a sprite in the world — a world
/// sprite sits in the sky, sinks with it when the camera pans down, and gets
/// the VHS and CRT treatment; UI draws over all of that. Assign whichever it is.
///
/// Coming back from the character screen the camera rises from the dark
/// first; the intro waits for that pan to finish, so it plays over a settled
/// sky rather than during the climb.
/// </summary>
public class MainMenuIntro : MonoBehaviour
{
    [Header("Title")]
    [Tooltip("Assign this if the title is UI — give its object a CanvasGroup.")]
    [SerializeField] private CanvasGroup titleUi;

    [Tooltip("Assign this if the title is a sprite in the world sky.")]
    [SerializeField] private SpriteRenderer titleSprite;

    [Header("Buttons")]
    [Tooltip("A CanvasGroup around Host and Join. Not the error message — that " +
             "should show straight away.")]
    [SerializeField] private CanvasGroup buttons;

    [Header("Timing")]
    [Tooltip("Seconds of empty sky after the scene loads, before the title.")]
    [SerializeField] private float titleDelay = 0.8f;
    [SerializeField] private float titleFadeSeconds = 1.5f;

    [Tooltip("Seconds after the title has fully appeared, before the buttons.")]
    [SerializeField] private float buttonsDelay = 0.5f;
    [SerializeField] private float buttonsFadeSeconds = 0.8f;

    [Tooltip("Optional. The menu camera's pan, so a return trip waits for it.")]
    [SerializeField] private CameraPan cameraPan;

    private void Awake()
    {
        // Hidden before the first frame draws, so nothing pops in and back out.
        SetTitleAlpha(0f);
        SetButtons(0f, false);
    }

    private IEnumerator Start()
    {
        while (cameraPan != null && cameraPan.IsPanning) yield return null;

        yield return new WaitForSeconds(titleDelay);
        yield return Fade(titleFadeSeconds, SetTitleAlpha);

        yield return new WaitForSeconds(buttonsDelay);
        yield return Fade(buttonsFadeSeconds, alpha => SetButtons(alpha, false));

        SetButtons(1f, true);
    }

    private static IEnumerator Fade(float seconds, System.Action<float> apply)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            // Ease in and out: a straight ramp reads as mechanical.
            apply(Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }

        apply(1f);
    }

    private void SetTitleAlpha(float alpha)
    {
        if (titleUi != null) titleUi.alpha = alpha;

        if (titleSprite != null)
        {
            Color color = titleSprite.color;
            color.a = alpha;
            titleSprite.color = color;
        }
    }

    private void SetButtons(float alpha, bool interactable)
    {
        if (buttons == null) return;

        buttons.alpha = alpha;
        buttons.interactable = interactable;
        buttons.blocksRaycasts = interactable;
    }
}
