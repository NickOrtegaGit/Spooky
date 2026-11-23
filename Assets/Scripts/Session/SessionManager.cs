using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Owns the shape of a session: who is let in, when the house loads, and
/// where everyone goes when it ends.
///
/// Lives on the NetworkManager GameObject in MainMenu and persists with it.
/// Returning to MainMenu loads a second copy of that object; this is what
/// destroys it, so there is only ever one NetworkManager.
///
/// Players are not spawned on connect. The van shows seats, not characters,
/// and the house's SpawnManager does not exist until the house loads — so
/// the server spawns each player object itself once every client has the
/// house loaded, then tells the house's spawners to go.
///
/// Who sits where lives in SessionRoster, spawned when the van loads. Each
/// client's name and skin arrive in its connection request and wait here
/// until it can be seated.
/// </summary>
[RequireComponent(typeof(NetworkManager))]
public class SessionManager : MonoBehaviour
{
    public const int MaxPlayers = 4;

    public static SessionManager Instance { get; private set; }

    /// <summary>
    /// Server only. Fired once the house is loaded on every client and every
    /// player object exists. House spawners (monster, doors) listen for this
    /// instead of OnServerStarted, which now fires back in the menu.
    /// </summary>
    public static event Action HouseReady;

    /// <summary>Server only. True from Continue until the session ends; late joins are refused.</summary>
    public bool InHouse { get; private set; }

    // Server only. Between the van's Continue and the house loading, while
    // every screen pans into the dark. Joins are already closed.
    private bool leavingVan;

    [Tooltip("Prefab with a NetworkObject and SessionRoster. Must be in DefaultNetworkPrefabs.asset.")]
    [SerializeField] private GameObject rosterPrefab;

    private NetworkManager nm;

    // Server only. Filled at approval, which runs before a client is
    // connected — and before the roster exists, for the host.
    private readonly Dictionary<ulong, ConnectionPayload> payloads = new Dictionary<ulong, ConnectionPayload>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // The MainMenu copy of the NetworkManager object, loaded again on
            // the way back to the menu. The original is still alive.
            Destroy(gameObject);
            return;
        }

        Instance = this;
        nm = GetComponent<NetworkManager>();
    }

    private void Start()
    {
        if (Instance != this) return;

        // Set here rather than trusting the Inspector checkbox: without it
        // the callback never runs and every client gets a player on connect.
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = ApproveConnection;
        nm.OnServerStarted += OnServerStarted;
        nm.OnServerStopped += OnServerStopped;
        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnect;
        nm.OnTransportFailure += OnTransportFailure;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;

        if (nm == null) return;
        nm.ConnectionApprovalCallback = null;
        nm.OnServerStarted -= OnServerStarted;
        nm.OnServerStopped -= OnServerStopped;
        nm.OnClientConnectedCallback -= OnClientConnected;
        nm.OnClientDisconnectCallback -= OnClientDisconnect;
        nm.OnTransportFailure -= OnTransportFailure;
    }

    // ---- Connection ----------------------------------------------------

    private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
                                   NetworkManager.ConnectionApprovalResponse response)
    {
        // Player objects are spawned by hand when the house loads.
        response.CreatePlayerObject = false;

        // The host approves itself through this same callback.
        bool isHost = request.ClientNetworkId == NetworkManager.ServerClientId;

        if (!isHost && (InHouse || leavingVan))
        {
            response.Approved = false;
            response.Reason = "Too late — that job has already started.";
            return;
        }

        if (!isHost && nm.ConnectedClientsIds.Count >= MaxPlayers)
        {
            response.Approved = false;
            response.Reason = "The van is full.";
            return;
        }

        payloads[request.ClientNetworkId] = ConnectionPayload.Decode(request.Payload);
        response.Approved = true;
    }

    private void OnClientConnected(ulong clientId)
    {
        if (nm.IsServer) SeatClient(clientId);
    }

    private void OnClientDisconnect(ulong clientId)
    {
        if (nm.IsServer)
        {
            payloads.Remove(clientId);
            if (SessionRoster.Instance != null) SessionRoster.Instance.ServerRemove(clientId);
            return;
        }

        string reason = string.IsNullOrEmpty(nm.DisconnectReason)
            ? "Lost connection to the host."
            : nm.DisconnectReason;

        ReturnToMenu(reason);
    }

    /// <summary>
    /// The Relay connection itself died — usually the game was frozen too long
    /// to keep it alive (Run In Background off, or a long hitch). NGO shuts the
    /// session down on its own, but nothing took the player anywhere: they were
    /// left in a dead house with the cursor freed and no controls. The menu,
    /// with a reason, is the only sensible place to go.
    /// </summary>
    private void OnTransportFailure()
    {
        var relay = RelayConnectionManager.Instance;
        string detail = relay != null
            ? $" ({relay.Protocol}, {Time.realtimeSinceStartup - relay.ConnectedAt:0}s after connecting)"
            : "";
        Debug.LogWarning($"SessionManager: transport failure — the Relay connection was lost{detail}. Returning to the menu.");
        ReturnToMenu("Lost the connection — the job was called off.");
    }

    // ---- Scene flow ----------------------------------------------------

    /// <summary>Server only. Called once hosting succeeds; clients follow on connect.</summary>
    public void LoadVan()
    {
        if (!nm.IsServer) return;
        nm.SceneManager.LoadScene(SceneNames.Van, LoadSceneMode.Single);
    }

    /// <summary>
    /// Server only. The van's Continue. Closes joins and tells every client
    /// to pan into the dark; the van calls LoadHouse once the host's own pan
    /// is done, so the house appears on black instead of cutting in.
    /// </summary>
    public void LeaveVan()
    {
        if (!nm.IsServer || InHouse || leavingVan) return;

        if (SessionRoster.Instance == null)
        {
            LoadHouse();
            return;
        }

        leavingVan = true;
        SessionRoster.Instance.ServerLeaveVan();
    }

    /// <summary>Server only. Everyone connected goes; nobody else can come.</summary>
    public void LoadHouse()
    {
        if (!nm.IsServer || InHouse) return;

        InHouse = true;
        nm.SceneManager.LoadScene(SceneNames.House, LoadSceneMode.Single);
    }

    /// <summary>Leaves any session and goes back to the menu, optionally with a message for it to show.</summary>
    public void ReturnToMenu(string message = "")
    {
        PlayerProfile.MenuMessage = message;

        // A refused or dropped client is usually sitting in the dark
        // mid-transition; the menu rising out of it keeps the one-shot feel.
        ScreenTransition.Next = ScreenTransition.Entry.FromBelow;

        if (RelayConnectionManager.Instance != null) RelayConnectionManager.Instance.Disconnect();
        else if (nm.IsListening) nm.Shutdown();

        SceneManager.LoadScene(SceneNames.MainMenu);
    }

    private void OnServerStarted()
    {
        // SceneManager is created per session, so subscribe per session.
        nm.SceneManager.OnLoadEventCompleted += OnLoadEventCompleted;
    }

    private void OnServerStopped(bool wasHost)
    {
        InHouse = false;
        leavingVan = false;
        payloads.Clear();
        if (nm.SceneManager != null) nm.SceneManager.OnLoadEventCompleted -= OnLoadEventCompleted;
    }

    private void OnLoadEventCompleted(string sceneName, LoadSceneMode mode,
                                      List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        if (sceneName == SceneNames.Van) SpawnRoster();
        if (sceneName != SceneNames.House) return;

        // Anyone who never finished loading cannot be given a player in a
        // scene they do not have.
        foreach (ulong clientId in clientsTimedOut)
        {
            nm.DisconnectClient(clientId, "Took too long to load the house.");
        }

        foreach (ulong clientId in clientsCompleted)
        {
            SpawnPlayer(clientId);
        }

        HouseReady?.Invoke();
    }

    private void SpawnRoster()
    {
        if (SessionRoster.Instance != null) return;

        if (rosterPrefab == null)
        {
            Debug.LogError("SessionManager has no roster prefab; the van will have no seats.", this);
            return;
        }

        // DestroyWithScene off: NGO carries it out of the van into the house.
        GameObject roster = Instantiate(rosterPrefab);
        roster.GetComponent<NetworkObject>().Spawn(destroyWithScene: false);

        // Everyone who connected before it existed — at least the host.
        foreach (ulong clientId in nm.ConnectedClientsIds)
        {
            SeatClient(clientId);
        }
    }

    private void SeatClient(ulong clientId)
    {
        // Before the van has loaded there is no roster; SpawnRoster seats
        // everyone already connected when it arrives.
        if (SessionRoster.Instance == null) return;

        payloads.TryGetValue(clientId, out ConnectionPayload payload);
        if (string.IsNullOrEmpty(payload.name)) payload.name = ConnectionPayload.DefaultName;

        SessionRoster.Instance.ServerAdd(clientId, payload);
    }

    private void SpawnPlayer(ulong clientId)
    {
        if (!nm.ConnectedClients.TryGetValue(clientId, out NetworkClient client)) return;
        if (client.PlayerObject != null) return;

        GameObject prefab = nm.NetworkConfig.PlayerPrefab;
        if (prefab == null)
        {
            Debug.LogError("SessionManager: NetworkManager has no Player Prefab to spawn.", this);
            return;
        }

        // PlayerMovement asks SpawnManager for a position in OnNetworkSpawn,
        // which works now because the house is loaded.
        GameObject player = Instantiate(prefab);
        player.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, destroyWithScene: true);
    }
}
