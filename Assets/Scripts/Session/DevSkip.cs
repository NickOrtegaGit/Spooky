using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Playtest shortcut: Q jumps ahead a stage, skipping pans and cutscenes.
///
///   MainMenu / Character -> host at once with the saved name and skin -> Van
///   Van (host)           -> House
///
/// So Q, Q from launch is the house. Not in the house itself, where Q drops
/// the held item. Ignored while typing in a text field.
///
/// Lives on the persistent NetworkManager object. Compiled only in the
/// Editor and development builds, so it cannot ship.
/// </summary>
public class DevSkip : MonoBehaviour
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private bool busy;

    private void Update()
    {
        if (busy) return;

        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.qKey.wasPressedThisFrame) return;
        if (IsTyping()) return;

        string scene = SceneManager.GetActiveScene().name;

        if (scene == SceneNames.MainMenu || scene == SceneNames.Character)
        {
            HostToVan();
        }
        else if (scene == SceneNames.Van)
        {
            // Clients cannot start the house; LoadHouse ignores them.
            if (SessionManager.Instance != null) SessionManager.Instance.LoadHouse();
        }
    }

    private async void HostToVan()
    {
        var nm = NetworkManager.Singleton;
        var relay = RelayConnectionManager.Instance;
        if (nm == null || relay == null) return;

        busy = true;
        Debug.Log("DevSkip: hosting and loading the van.");

        PlayerProfile.PendingIntent = PlayerProfile.Intent.Host;
        string name = PlayerProfile.Sanitize(PlayerProfile.Name);
        if (string.IsNullOrEmpty(name)) name = ConnectionPayload.DefaultName;

        // The van appears at rest rather than panning in from the dark.
        ScreenTransition.Next = ScreenTransition.Entry.None;

        bool ok = nm.IsListening;
        if (!ok)
        {
            nm.NetworkConfig.ConnectionData = ConnectionPayload.Encode(name, PlayerProfile.SkinIndex);
            ok = await relay.StartHostAsync();
        }

        busy = false;
        if (this == null) return;

        if (!ok)
        {
            Debug.LogWarning("DevSkip: couldn't start hosting.");
            return;
        }

        SessionManager.Instance.LoadVan();
    }

    private static bool IsTyping()
    {
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (selected == null) return false;

        var field = selected.GetComponent<TMP_InputField>();
        return field != null && field.isFocused;
    }
#endif
}
