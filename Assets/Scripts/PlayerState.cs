using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Replicated per-player status: free, captured (on the way to the tree),
/// hanging on the tree, or dead; plus hiding. The capture rules live in
/// CaptureTree and HangSpot — see Docs/Capture and Rescue.md.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class PlayerState : NetworkBehaviour
{
    // Appended, not inserted: the state replicates as its number.
    public enum Life : byte { Free, Captured, Hanging, Dead }

    [Tooltip("Tint while hanging on the tree — a placeholder for a hanging pose.")]
    [SerializeField] private Color caughtTint = new Color(0.45f, 0.45f, 0.5f);

    private readonly NetworkVariable<Life> life = new NetworkVariable<Life>(Life.Free);

    // How many times the monster has taken this player. The second is death.
    private readonly NetworkVariable<byte> captures = new NetworkVariable<byte>(0);

    // Server only: freed players cannot be taken again until then.
    private float catchableAfter;

    // What HidingSpot asked for; concealment is that or being out of play.
    private bool spotConcealed;

    // In a HidingSpot, from pressing E to fully out again: no moving, no
    // items, no colliders, invisible to the monster and uncatchable.
    private readonly NetworkVariable<bool> isHiding = new NetworkVariable<bool>(false);

    // Whatever SetConcealed switched off, to switch back on — and only that.
    private readonly List<Renderer> concealedRenderers = new List<Renderer>();
    private readonly List<Light2D> concealedLights = new List<Light2D>();
    private readonly List<Collider2D> disabledColliders = new List<Collider2D>();

    // The "press E" bubble and stamina bar, and where they normally sit, so
    // a hiding spot can lift them above itself.
    private readonly List<Transform> hud = new List<Transform>();
    private readonly List<Vector3> hudRest = new List<Vector3>();
    private float hudRaise;

    // The player's own lights (light bubble, dark vision) and where they
    // normally sit, so they can follow the root trail's head.
    private readonly List<Light2D> ownLights = new List<Light2D>();
    private readonly List<Vector3> ownLightRest = new List<Vector3>();
    private Transform lightAnchor;

    private SpriteRenderer spriteRenderer;
    private Color normalColor;

    public Life CurrentLife => life.Value;

    /// <summary>Anything but free: captured, hanging or dead. Cannot move, use
    /// items or be seen by the monster.</summary>
    public bool IsCaught => life.Value != Life.Free;

    public bool IsDead => life.Value == Life.Dead;

    /// <summary>Times the monster has taken this player this round.</summary>
    public int Captures => captures.Value;

    /// <summary>Server only. Free, and not in the seconds after a rescue.</summary>
    public bool ServerCanBeCaptured => IsServer && life.Value == Life.Free && Time.time >= catchableAfter;

    private static readonly Dictionary<ulong, PlayerState> byClient = new Dictionary<ulong, PlayerState>();

    /// <summary>A client's player, on any machine — not only the server.</summary>
    public static PlayerState ForClient(ulong clientId) =>
        byClient.TryGetValue(clientId, out PlayerState player) ? player : null;

    /// <summary>In a hiding spot, including getting in and out.</summary>
    public bool IsHiding => isHiding.Value;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        normalColor = spriteRenderer.color;

        foreach (InteractPrompt prompt in GetComponentsInChildren<InteractPrompt>(true)) AddHud(prompt.transform);
        foreach (StaminaBar bar in GetComponentsInChildren<StaminaBar>(true)) AddHud(bar.transform);

        // Before any item is picked up, so these are only the player's own.
        foreach (Light2D own in GetComponentsInChildren<Light2D>(true))
        {
            ownLights.Add(own);
            ownLightRest.Add(own.transform.localPosition);
        }
    }

    public override void OnNetworkSpawn()
    {
        byClient[OwnerClientId] = this;
        life.OnValueChanged += OnLifeChanged;
        isHiding.OnValueChanged += OnHidingChanged;
        ApplyLife();
    }

    public override void OnNetworkDespawn()
    {
        if (ForClient(OwnerClientId) == this) byClient.Remove(OwnerClientId);
        life.OnValueChanged -= OnLifeChanged;
        isHiding.OnValueChanged -= OnHidingChanged;
    }

    /// <summary>
    /// Server only, called by HidingSpot. Going in, the player is stopped,
    /// placed at the spot's entry point and turned to face it; coming out
    /// they are placed there again, in case anything moved them.
    /// </summary>
    public void ServerSetHiding(bool hiding, Vector2 standAt, Vector2 face)
    {
        if (!IsServer) return;
        isHiding.Value = hiding;
        ServerPlace(standAt, teleport: false);
        GetComponent<PlayerAnimator>()?.ServerSetFacing(face);
    }

    /// <summary>
    /// Server only. Teleport skips NetworkTransform's interpolation, so a
    /// move across the map is a jump on every screen, not a fast slide.
    /// </summary>
    private void ServerPlace(Vector2 at, bool teleport)
    {
        var body = GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.position = at;
        }

        var networkTransform = GetComponent<NetworkTransform>();
        if (teleport && networkTransform != null)
        {
            networkTransform.Teleport(at, transform.rotation, transform.localScale);
        }
        else
        {
            transform.position = at;
        }
    }

    /// <summary>
    /// Server only, from CaptureTree: the monster has them. Drops their item,
    /// kicks them out of any task, and takes them out of play.
    /// </summary>
    public void ServerCapture()
    {
        if (!IsServer || life.Value != Life.Free) return;

        captures.Value = (byte)Mathf.Min(captures.Value + 1, byte.MaxValue);
        life.Value = Life.Captured;

        GetComponent<PlayerItemSlot>()?.ServerDropAll();
        ForceExitMinigameRpc(RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));

        var body = GetComponent<Rigidbody2D>();
        if (body != null) body.linearVelocity = Vector2.zero;
    }

    /// <summary>Server only, from HangSpot: on the tree at this point.</summary>
    public void ServerHang(Vector2 at)
    {
        if (!IsServer) return;
        ServerPlace(at, teleport: true);
        life.Value = Life.Hanging;
    }

    /// <summary>Server only, from HangSpot: rescued (or freed themselves).</summary>
    public void ServerFree(Vector2 standAt, float invincibleSeconds)
    {
        if (!IsServer) return;
        ServerPlace(standAt, teleport: true);
        catchableAfter = Time.time + invincibleSeconds;
        life.Value = Life.Free;
    }

    /// <summary>Server only: out of the round.</summary>
    public void ServerKill()
    {
        if (!IsServer) return;
        life.Value = Life.Dead;
    }

    private void OnHidingChanged(bool previous, bool current) => ApplyColliders();

    private void OnLifeChanged(Life previous, Life current) => ApplyLife();

    private void ApplyLife()
    {
        spriteRenderer.color = life.Value == Life.Hanging ? caughtTint : normalColor;
        ApplyColliders();
        ApplyConcealment();
    }

    /// <summary>
    /// No colliders while hiding or out of play: the monster cannot touch
    /// (catch) the player, and nobody bumps into an invisible body. Coming
    /// out of a spot on top of the monster catches them as the colliders
    /// return — at their own risk.
    /// </summary>
    private void ApplyColliders()
    {
        if (isHiding.Value || life.Value != Life.Free)
        {
            if (disabledColliders.Count > 0) return;
            foreach (Collider2D collider in GetComponents<Collider2D>())
            {
                if (!collider.enabled) continue;
                collider.enabled = false;
                disabledColliders.Add(collider);
            }
            return;
        }

        foreach (Collider2D collider in disabledColliders)
        {
            if (collider != null) collider.enabled = true;
        }
        disabledColliders.Clear();
    }

    /// <summary>
    /// Local presentation, called by HidingSpot on every client: the player
    /// and everything they hold disappear. The "press E" bubble stays — it
    /// is how the hider knows to get out. Their own light bubble stays on
    /// their own screen, so the view stays normal; on everyone else's, every
    /// light goes, or a glow would give the closet away.
    ///
    /// Also on while captured (travelling to the tree) and dead, so a spot
    /// letting go of a player who was just pulled out does not show them.
    /// </summary>
    public void SetConcealed(bool concealed)
    {
        spotConcealed = concealed;
        ApplyConcealment();
    }

    private void ApplyConcealment()
    {
        bool concealed = spotConcealed || life.Value == Life.Captured || life.Value == Life.Dead;
        if (!concealed)
        {
            foreach (Renderer hidden in concealedRenderers)
            {
                if (hidden != null) hidden.enabled = true;
            }
            foreach (Light2D hidden in concealedLights)
            {
                if (hidden != null) hidden.enabled = true;
            }
            concealedRenderers.Clear();
            concealedLights.Clear();
            return;
        }

        if (concealedRenderers.Count > 0 || concealedLights.Count > 0) return;

        foreach (Renderer candidate in GetComponentsInChildren<Renderer>())
        {
            if (!candidate.enabled || candidate.GetComponent<InteractPrompt>() != null) continue;
            candidate.enabled = false;
            concealedRenderers.Add(candidate);
        }

        // A held item's lights (the flashlight beam) go everywhere.
        var slot = GetComponent<PlayerItemSlot>();
        Transform held = slot != null && slot.Held != null ? slot.Held.transform : null;

        foreach (Light2D candidate in GetComponentsInChildren<Light2D>())
        {
            if (!candidate.enabled) continue;

            bool itemLight = held != null && candidate.transform.IsChildOf(held);
            if (IsOwner && !itemLight) continue;

            candidate.enabled = false;
            concealedLights.Add(candidate);
        }
    }

    /// <summary>Runs on the caught player's own client.</summary>
    [Rpc(SendTo.SpecifiedInParams)]
    private void ForceExitMinigameRpc(RpcParams rpcParams)
    {
        if (MinigameRunner.Instance != null && MinigameRunner.Instance.IsBusy)
        {
            MinigameRunner.Instance.ForceExit();
        }
    }

    /// <summary>Server only, from CaptureTree: show this player a scare.</summary>
    public void ServerJumpscare(int index)
    {
        if (!IsServer) return;
        JumpscareRpc(index, RpcTarget.Single(OwnerClientId, RpcTargetUse.Temp));
    }

    /// <summary>Runs on the caught player's own client.</summary>
    [Rpc(SendTo.SpecifiedInParams)]
    private void JumpscareRpc(int index, RpcParams rpcParams)
    {
        if (JumpscarePanel.Instance != null) JumpscarePanel.Instance.Play(index);
    }

    private void AddHud(Transform part)
    {
        hud.Add(part);
        hudRest.Add(part.localPosition);
    }

    /// <summary>
    /// Local, called by HidingSpot: lifts the "press E" bubble and stamina
    /// bar this far above where they normally sit, so they clear the spot
    /// the player is hiding in. 0 puts them back.
    /// </summary>
    public void SetHudRaise(float raise) => hudRaise = raise;

    /// <summary>
    /// Local, called by CaptureTrail on the captured player's own screen:
    /// their light goes with the trail's head while they travel it. Null
    /// puts it back on the player.
    /// </summary>
    public void SetLightAnchor(Transform anchor)
    {
        lightAnchor = anchor;
        if (anchor != null) return;

        for (int i = 0; i < ownLights.Count; i++)
        {
            if (ownLights[i] != null) ownLights[i].transform.localPosition = ownLightRest[i];
        }
    }

    // Late, so it wins over anything animating them.
    private void LateUpdate()
    {
        for (int i = 0; i < hud.Count; i++)
        {
            if (hud[i] != null) hud[i].localPosition = hudRest[i] + Vector3.up * hudRaise;
        }

        if (lightAnchor != null)
        {
            for (int i = 0; i < ownLights.Count; i++)
            {
                if (ownLights[i] == null) continue;
                Vector3 offset = transform.TransformVector(ownLightRest[i]);
                ownLights[i].transform.position = lightAnchor.position + offset;
            }
        }
    }
}
