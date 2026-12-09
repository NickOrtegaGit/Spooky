using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The tree in the backyard that captured players hang from, and the rules
/// around it: where a capture sends a player, when a second capture kills,
/// and when the round is lost. One per scene. See Docs/Capture and Rescue.md.
///
/// Put it on the tree; its HangSpot children (up to four) are the places a
/// player can hang. A plain component — the hang spots carry the networking.
///
/// A capture first plays the caught player a jumpscare (JumpscarePanel),
/// then grows the root trail (CaptureTrail) from the monster to Trail
/// End; the player is put on the tree when it arrives. With no trail in the
/// scene, or no route, they go straight onto the tree.
/// </summary>
public class CaptureTree : MonoBehaviour
{
    public static CaptureTree Instance { get; private set; }

    [Tooltip("Seconds a hanging player has before they die.")]
    [SerializeField, Min(0f)] private float hangSeconds = 60f;

    [Tooltip("After a rescue, seconds the freed player cannot be caught. " +
             "The monster can still see and chase them.")]
    [SerializeField, Min(0f)] private float invincibleSeconds = 3f;

    [Tooltip("The grid cell by the tree where the root trail ends. Must be " +
             "walkable floor.")]
    [SerializeField] private Transform trailEnd;

    /// <summary>Server only. Every player is dead. Raised once per round.</summary>
    public static event Action RoundLost;

    private readonly List<HangSpot> spots = new List<HangSpot>();
    private bool roundLost;

    public float HangSeconds => hangSeconds;
    public float InvincibleSeconds => invincibleSeconds;
    public Transform TrailEnd => trailEnd;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"Two CaptureTrees: '{Instance.name}' and '{name}'. Using the first.", this);
            return;
        }
        Instance = this;

        GetComponentsInChildren(true, spots);
        if (spots.Count == 0) Debug.LogWarning($"CaptureTree '{name}' has no HangSpot children.", this);
    }

    private void Start()
    {
        if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    /// <summary>
    /// Server only. The monster has this player: the one call for a catch
    /// and a hiding-spot pull-out alike. The trail starts beside the
    /// monster's feet. False if they cannot be taken right now (already out
    /// of play, or just rescued).
    /// </summary>
    public static bool Capture(PlayerState player, Bounds monsterFeet)
    {
        if (player == null || !player.ServerCanBeCaptured) return false;

        player.ServerCapture();

        if (Instance == null)
        {
            // Nowhere to send them: they stay captured where they are, as a
            // catch used to be.
            Debug.LogWarning("Player captured, but the scene has no CaptureTree.");
            return true;
        }

        // The jumpscare first, on their screen only; the trail waits for it.
        JumpscarePanel panel = JumpscarePanel.Instance;
        int scare = panel != null ? panel.PickIndex() : -1;
        float pause = panel != null ? panel.SecondsOf(scare) : 0f;
        if (scare >= 0) player.ServerJumpscare(scare);

        if (pause <= 0f) Instance.ServerSendToTree(player, monsterFeet);
        else Instance.StartCoroutine(Instance.SendToTreeAfter(player, monsterFeet, pause));
        return true;
    }

    private IEnumerator SendToTreeAfter(PlayerState player, Bounds monsterFeet, float seconds)
    {
        yield return new WaitForSeconds(seconds);

        // They may have left the game during the scare.
        if (player == null || player.CurrentLife != PlayerState.Life.Captured) yield break;
        ServerSendToTree(player, monsterFeet);
    }

    private void ServerSendToTree(PlayerState player, Bounds monsterFeet)
    {
        HangSpot spot = spots.Find(candidate => candidate != null && candidate.IsFree);
        if (spot == null)
        {
            // More players than spots: cannot happen with four of each.
            Debug.LogWarning($"CaptureTree '{name}': no free HangSpot — the player dies.", this);
            ServerKill(player);
            return;
        }

        // Held for them now, so a second capture meanwhile picks another.
        spot.ServerReserve(player);

        Vector2 end = trailEnd != null ? (Vector2)trailEnd.position : spot.HangPosition;
        float travel = CaptureTrail.Instance != null
            ? CaptureTrail.Instance.ServerStart(monsterFeet, end, player.OwnerClientId)
            : -1f;

        if (travel < 0f) Arrive(player, spot);
        else StartCoroutine(ArriveAfter(player, spot, travel));
    }

    private IEnumerator ArriveAfter(PlayerState player, HangSpot spot, float seconds)
    {
        yield return new WaitForSeconds(seconds);

        // They may have left the game on the way.
        if (player == null || spot.OccupantClientId != player.OwnerClientId) yield break;
        Arrive(player, spot);
    }

    private void Arrive(PlayerState player, HangSpot spot)
    {
        spot.ServerHang(player, hangSeconds);

        // The second capture is death: hung, then gone at once.
        if (player.Captures >= 2) spot.ServerDie();
    }

    /// <summary>Server only. Out of the round; the round may be over.</summary>
    public void ServerKill(PlayerState player)
    {
        player.ServerKill();
        Debug.Log($"Player {player.OwnerClientId} died.");
        ServerCheckRoundLost(ulong.MaxValue);
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
        ServerCheckRoundLost(clientId);
    }

    /// <summary>Lost when everyone still connected is dead.</summary>
    private void ServerCheckRoundLost(ulong leaving)
    {
        if (roundLost) return;

        int connected = 0;
        foreach (NetworkClient client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.ClientId == leaving || client.PlayerObject == null) continue;

            var state = client.PlayerObject.GetComponent<PlayerState>();
            if (state == null) continue;

            connected++;
            if (!state.IsDead) return;
        }
        if (connected == 0) return;

        roundLost = true;
        Debug.Log("Round lost: every player is dead.");
        RoundLost?.Invoke();
    }

    private void OnDrawGizmos()
    {
        if (trailEnd == null) return;
        Gizmos.color = new Color(0.4f, 1f, 0.4f);
        Gizmos.DrawWireCube(trailEnd.position, Vector3.one * 0.9f);
    }
}
