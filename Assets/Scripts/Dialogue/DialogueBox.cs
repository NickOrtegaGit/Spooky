using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The one dialogue box everything uses: portrait, speaker name, and text that
/// types itself out. The advance key finishes a line still typing, then moves
/// to the next one.
///
/// Local presentation only. Something else decides what to say and when —
/// for now the character screen's phone call; later, perhaps the host sending
/// a scripted message to everyone.
/// </summary>
public class DialogueBox : MonoBehaviour
{
    [Header("Parts")]
    [Tooltip("CanvasGroup on the box itself — faded and slid in and out.")]
    [SerializeField] private CanvasGroup box;
    [SerializeField] private Image portrait;
    [SerializeField] private TMP_Text speakerName;
    [SerializeField] private TMP_Text body;

    [Tooltip("Optional. Shown, blinking, once a line has finished typing — " +
             "'press E'.")]
    [SerializeField] private GameObject advanceIndicator;

    [Header("Input")]
    [SerializeField] private Key advanceKey = Key.E;

    [Header("Typing")]
    [SerializeField] private float charactersPerSecond = 40f;

    [Tooltip("Extra pause after , ; :")]
    [SerializeField] private float shortPause = 0.08f;

    [Tooltip("Extra pause after . ! ?")]
    [SerializeField] private float longPause = 0.25f;

    [Tooltip("A voice blip every this many letters. Spaces never blip.")]
    [SerializeField] private int blipEvery = 2;
    [SerializeField, Range(0f, 0.3f)] private float blipPitchVariation = 0.06f;
    [SerializeField] private AudioSource voiceSource;

    [Tooltip("Seconds the portrait holds each mouth frame while talking.")]
    [SerializeField] private float mouthFrameSeconds = 0.12f;

    [Header("Showing")]
    [SerializeField] private float showSeconds = 0.25f;

    [Tooltip("How far below its resting place the box starts, in canvas units.")]
    [SerializeField] private float slideDistance = 40f;

    private RectTransform boxRect;
    private Vector2 restPosition;

    public bool IsShowing { get; private set; }

    /// <summary>True while a sequence is playing — callers block other input on this.</summary>
    public bool IsTalking { get; private set; }

    private void Awake()
    {
        boxRect = box != null ? (RectTransform)box.transform : null;
        if (boxRect != null) restPosition = boxRect.anchoredPosition;

        if (body != null) body.richText = true;
        SetShown(0f);
        if (advanceIndicator != null) advanceIndicator.SetActive(false);
    }

    /// <summary>Pops the box in, if it is not already showing.</summary>
    public IEnumerator Show()
    {
        if (IsShowing) yield break;
        IsShowing = true;

        // Start empty, so the last conversation's words do not flash up.
        if (body != null) body.text = string.Empty;
        yield return Animate(0f, 1f);
    }

    /// <summary>Pops the box out.</summary>
    public IEnumerator Hide()
    {
        if (!IsShowing) yield break;
        IsShowing = false;

        if (advanceIndicator != null) advanceIndicator.SetActive(false);
        yield return Animate(1f, 0f);
    }

    /// <summary>
    /// Plays every line of a sequence, waiting on the advance key between them.
    /// Shows the box first if it is hidden; leaves it showing at the end, so a
    /// caller can follow up (a hang-up sound) before hiding it.
    /// </summary>
    public IEnumerator Play(DialogueSequence sequence)
    {
        if (sequence == null || sequence.lines.Count == 0) yield break;

        IsTalking = true;
        yield return Show();

        foreach (DialogueSequence.Line line in sequence.lines)
        {
            yield return PlayLine(line);
        }

        IsTalking = false;
    }

    private IEnumerator PlayLine(DialogueSequence.Line line)
    {
        DialogueSpeaker speaker = line.speaker;

        if (speakerName != null)
        {
            speakerName.text = speaker != null ? speaker.displayName : string.Empty;
            if (speaker != null) speakerName.color = speaker.nameColor;
        }

        if (portrait != null)
        {
            portrait.sprite = speaker != null ? speaker.portrait : null;
            portrait.enabled = portrait.sprite != null;
        }

        if (advanceIndicator != null) advanceIndicator.SetActive(false);

        // Typing reveals characters of the full text rather than adding them,
        // so the words never reflow as a line grows.
        body.text = line.text;
        body.maxVisibleCharacters = 0;
        body.ForceMeshUpdate();
        int total = body.textInfo.characterCount;

        // A frame's grace: the key press that started this line must not also
        // skip it.
        yield return null;

        float mouthTimer = 0f;
        bool mouthOpen = false;
        int sinceBlip = 0;

        for (int shown = 0; shown < total; shown++)
        {
            if (AdvancePressed())
            {
                body.maxVisibleCharacters = total;
                break;
            }

            body.maxVisibleCharacters = shown + 1;
            char character = body.textInfo.characterInfo[shown].character;

            if (!char.IsWhiteSpace(character) && ++sinceBlip >= Mathf.Max(1, blipEvery))
            {
                sinceBlip = 0;
                Blip(speaker);
            }

            float wait = charactersPerSecond > 0f ? 1f / charactersPerSecond : 0f;
            if (character == ',' || character == ';' || character == ':') wait += shortPause;
            else if (character == '.' || character == '!' || character == '?') wait += longPause;

            for (float t = 0f; t < wait; t += Time.deltaTime)
            {
                mouthTimer += Time.deltaTime;
                if (mouthTimer >= mouthFrameSeconds)
                {
                    mouthTimer = 0f;
                    mouthOpen = !mouthOpen;
                    SetMouth(speaker, mouthOpen);
                }

                if (AdvancePressed())
                {
                    shown = total;
                    body.maxVisibleCharacters = total;
                    break;
                }

                yield return null;
            }
        }

        body.maxVisibleCharacters = total;
        SetMouth(speaker, false);

        // Done typing: wait for the go-ahead, with the indicator blinking.
        yield return null;
        float blink = 0f;
        while (!AdvancePressed())
        {
            if (advanceIndicator != null)
            {
                blink += Time.deltaTime;
                advanceIndicator.SetActive(Mathf.Repeat(blink, 1f) < 0.6f);
            }
            yield return null;
        }

        if (advanceIndicator != null) advanceIndicator.SetActive(false);
        UISounds.Click();
    }

    private bool AdvancePressed() =>
        Keyboard.current != null && Keyboard.current[advanceKey].wasPressedThisFrame;

    private void Blip(DialogueSpeaker speaker)
    {
        if (voiceSource == null || speaker == null || speaker.voiceBlip == null) return;

        voiceSource.pitch = speaker.voicePitch * (1f + Random.Range(-blipPitchVariation, blipPitchVariation));
        voiceSource.PlayOneShot(speaker.voiceBlip);
    }

    private void SetMouth(DialogueSpeaker speaker, bool open)
    {
        if (portrait == null || speaker == null || speaker.portraitTalking == null) return;
        portrait.sprite = open ? speaker.portraitTalking : speaker.portrait;
    }

    private IEnumerator Animate(float from, float to)
    {
        for (float t = 0f; t < showSeconds; t += Time.deltaTime)
        {
            SetShown(Mathf.SmoothStep(from, to, t / showSeconds));
            yield return null;
        }

        SetShown(to);
    }

    private void SetShown(float amount)
    {
        if (box == null) return;

        box.alpha = amount;
        box.blocksRaycasts = amount > 0.99f;

        if (boxRect != null) boxRect.anchoredPosition = restPosition + Vector2.down * (slideDistance * (1f - amount));
    }
}
