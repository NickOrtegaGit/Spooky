using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Cursor is visible in the menu and hidden during play. Relative flashlight
/// aim needs no pointer, and locking means the mouse never runs out of screen
/// to turn with.
///
/// Lives on the NetworkManager object, so it persists through every scene.
/// The session starts before the van, which needs a pointer for Continue —
/// so locking waits for the house as well as a running session.
/// </summary>
public class CursorControl : MonoBehaviour
{
    private bool sessionActive;
    private bool freedForMinigame;

    private static bool InHouse => SceneManager.GetActiveScene().name == SceneNames.House;

    private void Start()
    {
        Unlock();
        SceneManager.sceneLoaded += OnSceneLoaded;

        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        nm.OnClientStarted += OnSessionStarted;
        nm.OnServerStarted += OnSessionStarted;
        nm.OnClientStopped += OnSessionStopped;
        nm.OnServerStopped += OnSessionStopped;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        nm.OnClientStarted -= OnSessionStarted;
        nm.OnServerStarted -= OnSessionStarted;
        nm.OnClientStopped -= OnSessionStopped;
        nm.OnServerStopped -= OnSessionStopped;
    }

    private void Update()
    {
        if (!sessionActive || !InHouse) return;

        // A minigame played with the mouse frees the pointer while it is up,
        // and the house takes it back once the panel is gone. Its clicks are
        // play, not a request to re-lock.
        if (MinigameRunner.Instance != null && MinigameRunner.Instance.WantsPointer)
        {
            if (Cursor.lockState != CursorLockMode.None)
            {
                Unlock();
                freedForMinigame = true;
            }
            return;
        }

        if (freedForMinigame)
        {
            freedForMinigame = false;
            Lock();
            return;
        }

        // Escape frees the cursor mid-session; clicking back in re-locks it.
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Unlock();
        }
        else if (Cursor.lockState == CursorLockMode.None
                 && Mouse.current != null
                 && Mouse.current.leftButton.wasPressedThisFrame)
        {
            Lock();
        }
    }

    private void OnSessionStarted()
    {
        sessionActive = true;
        if (InHouse) Lock();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (sessionActive && InHouse) Lock();
        else Unlock();
    }

    private void OnSessionStopped(bool _)
    {
        sessionActive = false;
        Unlock();
    }

    private void Lock()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Unlock()
    {
        Cursor.lockState = CursorLockMode.None;

        // With the software cursor drawing the pointer, the system one stays
        // off. Turning it on here showed it for a frame on every scene load,
        // until SoftwareCursor's LateUpdate hid it again.
        Cursor.visible = SoftwareCursor.Instance == null;
    }

    private void OnDisable() => Unlock();
}
