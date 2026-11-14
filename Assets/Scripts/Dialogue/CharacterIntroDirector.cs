using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Mr. Magee's phone call around the character screen.
///
///   scene loads, camera waiting in the dark
///   -> ringtone -> intro lines ("remind me your name...")
///   -> box closes, the camera pans the character screen into view
///   ... the player picks a name and a look ...
///   -> Continue -> screen fades out -> outro lines -> hang-up -> box closes
///   -> CharacterSelectUI carries on as before: engine, pan, connect.
///
/// It gives the name and skin an in-world reason: the boss needs them.
/// Input that would interfere — Esc, the A/D skin keys — is blocked while he
/// is talking, and the name field is not focused until the screen is seen,
/// or pressing E to advance would type an "e" into it.
///
/// The CameraPan on this scene's camera needs a cued entry (FromBelow, for the
/// screen to come in from above), or it pans in on load without waiting.
/// </summary>
public class CharacterIntroDirector : MonoBehaviour
{
    private enum Phase { Intro, Customizing, Outro, Done }

    [Header("Dialogue")]
    [Tooltip("Must be on its own canvas — the character screen's canvas is " +
             "hidden until the camera pans in, and the box has to show before that.")]
    [SerializeField] private DialogueBox dialogue;
    [SerializeField] private DialogueSequence intro;
    [SerializeField] private DialogueSequence outro;

    [Header("Phone")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip ringtone;

    [Tooltip("How many times the ringtone plays, back to back, before he " +
             "picks up and the box appears.")]
    [SerializeField, Min(0)] private int ringCount = 2;

    [Tooltip("Silence between rings, in seconds.")]
    [SerializeField, Min(0f)] private float ringGap = 0.3f;

    [Tooltip("Played after the last ring — he picks up.")]
    [SerializeField] private AudioClip pickup;

    [Tooltip("Seconds after the pick-up before his box appears.")]
    [SerializeField, Min(0f)] private float afterPickupSeconds = 0.4f;
    [Tooltip("Played the moment the last outro line is dismissed — he hangs up.")]
    [SerializeField] private AudioClip hangup;

    [Tooltip("Seconds after the hang-up before the engine starts.")]
    [SerializeField] private float afterHangupSeconds = 0.5f;

    [Header("Scene")]
    [SerializeField] private CameraPan cameraPan;
    [SerializeField] private CharacterSelectUI characterSelect;

    [Tooltip("Optional. Faded out on Continue, before the outro, so the screen " +
             "is not just sitting there while he talks. Its own CanvasGroup on " +
             "the slid UI (Screen), not the Canvas one — CameraPan resets that " +
             "one's alpha whenever it pans.")]
    [SerializeField] private CanvasGroup screen;
    [SerializeField, Min(0f)] private float screenFadeSeconds = 0.4f;

    [Tooltip("Seconds of darkness after the scene loads, before the phone rings.")]
    [SerializeField] private float startDelay = 0.6f;

    [Tooltip("Leave the box up, showing the last intro line, while the player " +
             "customizes. Off: it closes so nothing covers the name field.")]
    [SerializeField] private bool keepBoxWhileCustomizing = false;

    private Phase phase = Phase.Intro;

    /// <summary>True while he is talking — the character screen ignores its keys then.</summary>
    public bool BlocksInput => phase == Phase.Intro || phase == Phase.Outro;

    /// <summary>True once the call has ended; a retried Continue skips straight to connecting.</summary>
    public bool OutroDone => phase == Phase.Done;

    private IEnumerator Start()
    {
        yield return new WaitForSeconds(startDelay);

        // Each ring plays in full before the next, so the count is exactly
        // what is heard.
        if (ringtone != null)
        {
            for (int i = 0; i < ringCount; i++)
            {
                PlayClip(ringtone);
                yield return new WaitForSeconds(ringtone.length);
                if (i < ringCount - 1 && ringGap > 0f) yield return new WaitForSeconds(ringGap);
            }
        }

        if (pickup != null)
        {
            PlayClip(pickup);
            if (afterPickupSeconds > 0f) yield return new WaitForSeconds(afterPickupSeconds);
        }

        if (dialogue != null && intro != null)
        {
            yield return dialogue.Play(intro);
            if (!keepBoxWhileCustomizing) yield return dialogue.Hide();
        }

        phase = Phase.Customizing;

        if (cameraPan != null)
        {
            cameraPan.PlayEntry();
            while (cameraPan.IsPanning) yield return null;
        }

        if (characterSelect != null) characterSelect.OnRevealed();
    }

    /// <summary>Called by Continue. Plays the rest of the call, then hands back.</summary>
    public void PlayOutro(Action onDone)
    {
        if (phase != Phase.Customizing)
        {
            onDone?.Invoke();
            return;
        }

        StartCoroutine(Outro(onDone));
    }

    private IEnumerator Outro(Action onDone)
    {
        phase = Phase.Outro;

        yield return FadeScreen(0f);

        if (dialogue != null && outro != null) yield return dialogue.Play(outro);

        PlayClip(hangup);
        if (dialogue != null) yield return dialogue.Hide();
        if (afterHangupSeconds > 0f) yield return new WaitForSeconds(afterHangupSeconds);

        phase = Phase.Done;
        onDone?.Invoke();
    }

    /// <summary>Brings the screen back — for a failed connection, which pans back down to it.</summary>
    public void ShowScreen()
    {
        if (screen == null) return;
        screen.alpha = 1f;
        screen.blocksRaycasts = true;
    }

    private IEnumerator FadeScreen(float target)
    {
        if (screen == null) yield break;

        screen.blocksRaycasts = false;

        float start = screen.alpha;
        for (float t = 0f; t < screenFadeSeconds; t += Time.deltaTime)
        {
            screen.alpha = Mathf.Lerp(start, target, t / screenFadeSeconds);
            yield return null;
        }

        screen.alpha = target;
    }

    private void PlayClip(AudioClip clip)
    {
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip);
    }
}
