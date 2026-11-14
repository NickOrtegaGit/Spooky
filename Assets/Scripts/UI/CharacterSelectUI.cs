using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Name and skin, then Continue — which is the moment anything connects.
/// Hosting starts the session and loads the van; joining connects, and NGO
/// pulls this client into the host's van on its own.
///
/// Local only. Connecting any earlier would let NGO's scene sync drag a
/// joining client straight into the van, past this screen.
///
/// The skin already showing is the chosen one; cycling is optional.
///
/// Continue pans the camera up into the dark while connecting, so the wait
/// for Relay happens off-screen; the van then pans up into view. A failed
/// connection pans back down to this screen.
/// </summary>
public class CharacterSelectUI : MonoBehaviour
{
    [SerializeField] private SkinCatalog catalog;

    [Header("Name")]
    [SerializeField] private TMP_InputField nameInput;

    [Header("Skin")]
    [Tooltip("UI preview. Use this or World Preview — the world one pans with the camera.")]
    [SerializeField] private Image preview;

    [Tooltip("World-space preview, e.g. standing in a spotlight sprite.")]
    [SerializeField] private SpriteRenderer worldPreview;

    [SerializeField] private TMP_Text skinNameText;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;

    [Header("Continue")]
    [SerializeField] private Button continueButton;

    [Tooltip("\"Starting the van...\", or why it did not.")]
    [SerializeField] private TMP_Text statusText;

    [Tooltip("Optional. The camera's pan; without one, scenes just cut.")]
    [SerializeField] private CameraPan cameraPan;

    [Tooltip("Played on Continue — the van's engine turning over as the camera " +
             "rises into the dark. Survives the scene change.")]
    [SerializeField] private AudioClip continueClip;

    [Tooltip("Optional. Mr. Magee's phone call. When set, it decides when the " +
             "screen appears and plays its outro before Continue connects.")]
    [SerializeField] private CharacterIntroDirector introDirector;

    private int skinIndex;
    private bool busy;

    private void Start()
    {
        if (PlayerProfile.PendingIntent == PlayerProfile.Intent.None)
        {
            // Played directly from this scene rather than through the menu.
            Debug.LogWarning("CharacterSelectUI: no host/join intent set; treating Continue as Host.");
            PlayerProfile.PendingIntent = PlayerProfile.Intent.Host;
        }

        nameInput.characterLimit = PlayerProfile.MaxNameLength;
        nameInput.text = PlayerProfile.Name;
        nameInput.onValueChanged.AddListener(_ => RefreshInteractable());
        // Enter does Continue's job, so it clicks like Continue.
        nameInput.onSubmit.AddListener(_ =>
        {
            UISounds.Click();
            OnContinue();
        });

        previousButton.onClick.AddListener(() => Cycle(-1));
        nextButton.onClick.AddListener(() => Cycle(+1));
        continueButton.onClick.AddListener(OnContinue);

        skinIndex = catalog != null ? catalog.Wrap(PlayerProfile.SkinIndex) : 0;

        // With a phone call first, focusing now would make every E pressed to
        // advance the dialogue type into the name. The call focuses it later.
        if (introDirector == null) OnRevealed();

        SetStatus(string.Empty);
        RefreshSkin();
        RefreshInteractable();
    }

    /// <summary>The screen is in view and the player may start. A returning player's saved name is already there; a new one starts typing.</summary>
    public void OnRevealed()
    {
        if (string.IsNullOrEmpty(nameInput.text)) nameInput.ActivateInputField();
    }

    private void Update()
    {
        if (busy) return;
        if (cameraPan != null && (cameraPan.IsPanning || cameraPan.IsWaitingForCue)) return;
        if (introDirector != null && introDirector.BlocksInput) return;

        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            BackToMenu();
            return;
        }

        // While typing a name, A and D are letters and the arrows move the
        // caret. Click off the field to cycle skins by key.
        if (nameInput.isFocused) return;

        // Keys do the arrow buttons' job, so they click like them.
        if (keyboard.aKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame)
        {
            UISounds.Click();
            Cycle(-1);
        }
        if (keyboard.dKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame)
        {
            UISounds.Click();
            Cycle(+1);
        }
    }

    private void Cycle(int direction)
    {
        if (busy || catalog == null || catalog.Count == 0) return;

        skinIndex = catalog.Wrap(skinIndex + direction);
        RefreshSkin();
    }

    private void RefreshSkin()
    {
        SkinCatalog.Skin skin = catalog != null ? catalog.Get(skinIndex) : null;

        if (preview != null)
        {
            preview.sprite = skin?.preview;
            preview.enabled = skin?.preview != null;
        }

        if (worldPreview != null) worldPreview.sprite = skin?.preview;

        if (skinNameText != null) skinNameText.text = skin?.displayName ?? string.Empty;
    }

    private void RefreshInteractable()
    {
        bool hasName = !string.IsNullOrEmpty(PlayerProfile.Sanitize(nameInput.text));

        nameInput.interactable = !busy;
        previousButton.interactable = !busy;
        nextButton.interactable = !busy;
        continueButton.interactable = !busy && hasName;
    }

    private async void OnContinue()
    {
        string name = PlayerProfile.Sanitize(nameInput.text);
        if (busy || string.IsNullOrEmpty(name)) return;

        var relay = RelayConnectionManager.Instance;
        if (relay == null)
        {
            SetStatus("No RelayConnectionManager — start from the MainMenu scene.");
            return;
        }

        PlayerProfile.Name = name;
        PlayerProfile.SkinIndex = skinIndex;

        busy = true;
        RefreshInteractable();

        // Sent with the connection request; the host's own goes through the
        // same approval, so both paths are seated the same way.
        NetworkManager.Singleton.NetworkConfig.ConnectionData = ConnectionPayload.Encode(name, skinIndex);

        // The rest of the phone call, then on with the drive. Skipped on a
        // retry after a failed connection — he has already hung up.
        if (introDirector != null && !introDirector.OutroDone)
        {
            bool callOver = false;
            introDirector.PlayOutro(() => callOver = true);
            while (this != null && !callOver) await Awaitable.NextFrameAsync();
            if (this == null) return;
        }

        bool hosting = PlayerProfile.PendingIntent == PlayerProfile.Intent.Host;
        SetStatus(hosting ? "Starting the van..." : "Catching up to the van...");

        PersistentSfx.Play(continueClip);

        // Up into the dark while connecting; the van continues up. The pan
        // and the connection run together and the van waits for both.
        bool dark = cameraPan == null;
        ScreenTransition.Next = ScreenTransition.Entry.FromBelow;
        if (cameraPan != null) cameraPan.PanOut(CameraPan.Direction.Up, () => dark = true);

        bool ok = hosting
            ? await relay.StartHostAsync()
            : await relay.JoinWithCodeAsync(PlayerProfile.PendingJoinCode);

        while (this != null && !dark) await Awaitable.NextFrameAsync();
        if (this == null) return;

        if (!ok)
        {
            ScreenTransition.Next = ScreenTransition.Entry.None;
            if (introDirector != null) introDirector.ShowScreen();
            if (cameraPan != null) cameraPan.PanIn();

            busy = false;
            SetStatus(hosting
                ? "Couldn't start the van. Check your connection and try again."
                : "Couldn't reach that van — the host may have left. Esc to go back.");
            RefreshInteractable();
            return;
        }

        // A joining client waits here: NGO loads the host's van for it once
        // the connection is approved, and a refusal sends it back to the menu.
        if (hosting) SessionManager.Instance.LoadVan();
    }

    private void BackToMenu()
    {
        busy = true;
        RefreshInteractable();

        // Up into the dark; the menu rises back into its sky.
        ScreenTransition.Next = ScreenTransition.Entry.FromBelow;

        if (cameraPan != null)
        {
            cameraPan.PanOut(CameraPan.Direction.Up, () => SceneManager.LoadScene(SceneNames.MainMenu));
        }
        else
        {
            SceneManager.LoadScene(SceneNames.MainMenu);
        }
    }

    private void SetStatus(string status)
    {
        if (statusText != null) statusText.text = status;
    }
}
