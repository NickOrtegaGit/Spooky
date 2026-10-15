using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Fish the rubber ducky out of the sink drain with a hook on a string,
/// without touching anything.
///
/// The string's top moves left and right on A/D: holding accelerates it,
/// releasing brakes it. The hook hangs below on a joint and swings as a real
/// pendulum, so a tap barely sways it and stopping from a long hold throws a
/// wide swing. Meanwhile the rig descends at a fixed pace, pauses at the
/// duck until the hook touches it, then climbs back up the same course.
/// Any wall or obstacle contact knocks the hook off the string. See
/// Docs/Tasks.md.
///
/// The hook really moves down through a still course, with the stage camera
/// following — identical on screen to the pipe scrolling past, but static
/// colliders give reliable contacts.
/// </summary>
public class SinkDuckyMinigame : PanelMinigame
{
    private enum Phase { Descending, AtDucky, Ascending, Over }

    [Header("String")]
    [Tooltip("Length of string between the anchor and the hook, in world units.")]
    [SerializeField] private float ropeLength = 2f;

    [Tooltip("String length on the way up. Longer hangs the hook lower in the " +
             "window, so more of the pipe above — where obstacles now come " +
             "from — is in view.")]
    [SerializeField] private float ascentRopeLength = 3f;

    [Tooltip("How fast the extra string pays out after the pickup. The " +
             "string's top climbs faster by the same amount, so the hook itself " +
             "rises at full Ascent Speed the whole time — only the framing shifts.")]
    [SerializeField] private float reelOutSpeed = 0.5f;

    [Header("Steering (A / D)")]
    [Tooltip("How fast the string's top gains speed while a key is held.")]
    [SerializeField] private float acceleration = 6f;

    [SerializeField] private float topSpeed = 3f;

    [Tooltip("How fast it stops once released, or when reversing. Harder " +
             "braking throws a bigger swing when you stop.")]
    [SerializeField] private float braking = 12f;

    [Header("Descent")]
    [SerializeField] private float descentSpeed = 1f;
    [SerializeField] private float ascentSpeed = 1f;

    [Header("Swing")]
    [Tooltip("Hook damping on the way down. Higher settles the swing sooner.")]
    [SerializeField] private float damping = 0.8f;

    [Tooltip("Damping while carrying the duck. Lower, so the swing carries on " +
             "longer — that is what 'heavier' means here.")]
    [SerializeField] private float carryingDamping = 0.4f;

    [Header("Camera")]
    [Tooltip("Round the stage camera to whole art pixels as it follows, so the " +
             "pipe steps rather than shimmers.")]
    [SerializeField] private float pixelsPerUnit = 16f;

    [Header("Failure")]
    [SerializeField] private AudioClip clang;

    [Tooltip("Seconds to watch the hook fall before the panel slides away.")]
    [SerializeField] private float fallSeconds = 0.8f;

    [Header("Leaving")]
    [Tooltip("Abandons the task. The next attempt starts from the top.")]
    [SerializeField] private Key quitKey = Key.X;

    [Header("UI")]
    [Tooltip("The hint text on the panel, as written in the prefab. Shown when " +
             "the panel opens, then faded out after the hold time.")]
    [SerializeField] private TMP_Text hintLabel;

    [Tooltip("Seconds the hint stays fully visible before it starts to fade. " +
             "0 keeps it up for good.")]
    [SerializeField] private float hintHoldSeconds = 2.5f;

    [Tooltip("Seconds the fade-out takes.")]
    [SerializeField] private float hintFadeSeconds = 0.6f;

    private SinkDuckyStage stage;
    private Coroutine hintRoutine;
    private Rigidbody2D anchor;
    private SinkHook hook;
    private DistanceJoint2D joint;

    private Phase phase = Phase.Over;
    private float anchorX;
    private float anchorVelocity;
    private float steer;
    private float stopY;
    private float finishY;
    private float cameraOffsetY;

    private void Awake()
    {
        // OnPanelReady only runs once the panel is up; hide the hint for the slide.
        if (hintLabel != null) hintLabel.alpha = 0f;
    }

    protected override void OnPanelReady()
    {
        stage = SinkDuckyStage.Instance;

        if (stage == null || stage.Anchor == null || stage.Hook == null)
        {
            Debug.LogError("SinkDuckyMinigame found no complete SinkDuckyStage in the scene; " +
                           "completing so the player is not stuck in an empty panel.", this);
            EndWithSuccess();
            return;
        }

        anchor = stage.Anchor;
        hook = stage.Hook;
        joint = hook.GetComponent<DistanceJoint2D>();

        if (joint == null)
        {
            Debug.LogError("SinkDuckyMinigame: the hook needs a DistanceJoint2D.", hook);
            EndWithSuccess();
            return;
        }

        hook.DuckyTouched += OnDuckyTouched;
        hook.HazardHit += OnHazardHit;

        ResetRig();

        ShowHint();

        phase = Phase.Descending;
    }

    /// <summary>Hook at the top, bare, duck back in place. The stage is shared and reused.</summary>
    private void ResetRig()
    {
        Vector2 start = stage.StartPoint != null ? (Vector2)stage.StartPoint.position : anchor.position;

        stopY = stage.DuckyLevel != null ? stage.DuckyLevel.position.y + ropeLength : start.y;

        // Judged by the hook, not the string's top: the string is longer on
        // the way up, so the top reaching its start leaves the hook short.
        finishY = stage.FinishLine != null ? stage.FinishLine.position.y : start.y - ropeLength;
        anchorX = start.x;
        anchorVelocity = 0f;

        anchor.bodyType = RigidbodyType2D.Kinematic;
        anchor.interpolation = RigidbodyInterpolation2D.Interpolate;
        anchor.position = start;
        anchor.transform.position = start;

        if (stage.Ducky != null) stage.Ducky.gameObject.SetActive(true);

        // Bare hook first: the attach point read below depends on which
        // sprite is showing, and a failed climb leaves the ducky one up.
        hook.ResetHook(stage.Ducky);

        Rigidbody2D body = hook.Body;
        body.bodyType = RigidbodyType2D.Dynamic;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.linearDamping = damping;
        body.linearVelocity = Vector2.zero;

        // Hang straight down from the anchor, with the string's attach point
        // exactly a rope length below it.
        Vector2 hookPosition = start - new Vector2(0f, ropeLength) - hook.RopeAttachLocal;
        body.position = hookPosition;
        hook.transform.position = hookPosition;

        joint.connectedBody = anchor;
        joint.autoConfigureConnectedAnchor = false;
        joint.connectedAnchor = Vector2.zero;
        joint.anchor = hook.RopeAttachLocal;
        joint.autoConfigureDistance = false;
        joint.distance = ropeLength;
        joint.maxDistanceOnly = false;
        joint.enabled = true;


        if (stage.StageCamera != null)
        {
            // The layout's camera-to-start distance, measured once by the
            // stage — the camera itself is wherever the last run left it.
            cameraOffsetY = stage.CameraOffsetY;
            FollowCamera();
        }

        if (stage.Rope != null) stage.Rope.enabled = true;
        DrawRope();
    }

    protected override void OnEnd()
    {
        if (hook != null)
        {
            hook.DuckyTouched -= OnDuckyTouched;
            hook.HazardHit -= OnHazardHit;
        }

        phase = Phase.Over;

        // Leave the stage tidy for the next attempt, which resets it anyway.
        if (stage != null && hook != null && joint != null) ResetRig();
    }

    private void Update()
    {
        if (!InputReady || phase == Phase.Over) return;

        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard[quitKey].wasPressedThisFrame)
        {
            phase = Phase.Over;
            EndWithFailure();
            return;
        }

        steer = 0f;
        if (keyboard.aKey.isPressed) steer -= 1f;
        if (keyboard.dKey.isPressed) steer += 1f;
    }

    private void FixedUpdate()
    {
        if (phase == Phase.Over || anchor == null) return;

        float dt = Time.fixedDeltaTime;

        Steer(dt);

        float y = anchor.position.y;

        switch (phase)
        {
            case Phase.Descending:
                y = Mathf.Max(stopY, y - descentSpeed * dt);
                if (y <= stopY) phase = Phase.AtDucky;
                break;

            case Phase.Ascending:
                // Whatever string pays out this step, the top climbs that much
                // extra — so the hook's own climb never slows.
                y += ascentSpeed * dt + PayOutString(dt);
                if (hook.Body.position.y >= finishY)
                {
                    phase = Phase.Over;
                    anchor.MovePosition(new Vector2(anchorX, y));
                    EndWithSuccess();
                    return;
                }
                break;
        }

        anchor.MovePosition(new Vector2(anchorX, y));
    }

    /// <summary>
    /// Lets the string out toward its longer ascent length, so the hook sits
    /// lower in the window on the climb. Returns how much was let out this
    /// step, which the string's top adds to its climb.
    /// </summary>
    private float PayOutString(float dt)
    {
        if (joint == null || joint.distance >= ascentRopeLength) return 0f;

        float before = joint.distance;
        joint.distance = Mathf.MoveTowards(before, ascentRopeLength, reelOutSpeed * dt);
        return joint.distance - before;
    }

    /// <summary>
    /// The string's top has its own speed. Holding builds it toward top speed;
    /// letting go — or pushing the other way — brakes it. The swing is not
    /// scripted: changing the pivot's speed is what swings a pendulum.
    /// </summary>
    private void Steer(float dt)
    {
        float target = steer * topSpeed;

        bool slowing = steer == 0f || (anchorVelocity != 0f && Mathf.Sign(steer) != Mathf.Sign(anchorVelocity));
        float rate = slowing ? braking : acceleration;

        anchorVelocity = Mathf.MoveTowards(anchorVelocity, target, rate * dt);
        anchorX += anchorVelocity * dt;

        // The pipe's walls stop the string's top dead.
        float clamped = Mathf.Clamp(anchorX, stage.LeftX, stage.RightX);
        if (!Mathf.Approximately(clamped, anchorX)) anchorVelocity = 0f;
        anchorX = clamped;
    }

    private void LateUpdate()
    {
        if (stage == null) return;

        FollowCamera();
        DrawRope();
    }

    /// <summary>Vertical only: the camera stays centered on the pipe.</summary>
    private void FollowCamera()
    {
        if (stage.StageCamera == null || anchor == null) return;

        Vector3 position = stage.StageCamera.position;
        position.y = anchor.transform.position.y + cameraOffsetY;

        if (pixelsPerUnit > 0f) position.y = Mathf.Round(position.y * pixelsPerUnit) / pixelsPerUnit;

        stage.StageCamera.position = position;
    }

    private void DrawRope()
    {
        LineRenderer rope = stage.Rope;
        if (rope == null || anchor == null || hook == null || !rope.enabled) return;

        rope.positionCount = 2;
        rope.SetPosition(0, anchor.transform.position);
        rope.SetPosition(1, hook.RopeAttachPosition);
    }

    private void OnDuckyTouched()
    {
        if (phase != Phase.AtDucky && phase != Phase.Descending) return;

        // Hide the duck first: the larger with-duck collider comes on next,
        // overlapping where the duck was.
        if (stage.Ducky != null) stage.Ducky.gameObject.SetActive(false);

        joint.anchor = hook.PickUpDucky();
        hook.Body.linearDamping = carryingDamping;


        phase = Phase.Ascending;
    }

    private void OnHazardHit(Collider2D struck)
    {
        if (phase == Phase.Over) return;

        phase = Phase.Over;

        // The hook comes off the string, clangs off what it hit, and falls
        // down the pipe — solid now, so it rattles off the walls on the way.
        joint.enabled = false;
        hook.KnockOff(struck);
        if (stage.Rope != null) stage.Rope.enabled = false;

        if (clang != null && stage.AudioSource != null) stage.AudioSource.PlayOneShot(clang);

        // TODO: the clang should be a loud noise event once the noise system
        // exists. See Docs/Noise.md.

        EndWithFailure();
    }

    /// <summary>On failure, hold a moment so the hook is seen falling.</summary>
    protected override IEnumerator EndSequence(bool success)
    {
        if (!success && joint != null && !joint.enabled && fallSeconds > 0f)
        {
            yield return new WaitForSeconds(fallSeconds);
        }

        HideHint();
    }

    /// <summary>Shows the hint at full strength, then fades it after the hold time.</summary>
    private void ShowHint()
    {
        if (hintLabel == null) return;

        if (hintRoutine != null) StopCoroutine(hintRoutine);

        hintLabel.alpha = 1f;
        hintRoutine = hintHoldSeconds > 0f ? StartCoroutine(FadeHint()) : null;
    }

    private IEnumerator FadeHint()
    {
        yield return new WaitForSeconds(hintHoldSeconds);

        for (float t = 0f; t < hintFadeSeconds; t += Time.deltaTime)
        {
            hintLabel.alpha = 1f - t / hintFadeSeconds;
            yield return null;
        }

        hintLabel.alpha = 0f;
        hintRoutine = null;
    }

    private void HideHint()
    {
        if (hintRoutine != null) StopCoroutine(hintRoutine);
        hintRoutine = null;

        if (hintLabel != null) hintLabel.alpha = 0f;
    }
}
