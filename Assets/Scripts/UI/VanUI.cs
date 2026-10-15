using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The van's screen furniture: the join code on the van's side, the
/// "x/4 joined" count, and Continue. The count comes from the replicated
/// roster, so every screen shows the same number; Continue is host-only.
/// </summary>
public class VanUI : MonoBehaviour
{
    [Tooltip("The code painted on the van, as if it were a slogan.")]
    [SerializeField] private TMP_Text codeText;
    [SerializeField] private string codeFormat = "CODE: {0}";

    [SerializeField] private TMP_Text countText;

    [Tooltip("Host only; hidden on clients.")]
    [SerializeField] private Button continueButton;

    [Tooltip("Shown to clients in place of Continue.")]
    [SerializeField] private string waitingMessage = "Waiting for Mr. Magee...";

    private bool isHost;

    private void Start()
    {
        var nm = NetworkManager.Singleton;
        isHost = nm != null && nm.IsServer;

        continueButton.gameObject.SetActive(isHost);
        continueButton.onClick.AddListener(OnContinue);

        string code = RelayConnectionManager.Instance != null ? RelayConnectionManager.Instance.JoinCode : string.Empty;
        codeText.text = string.Format(codeFormat, code);

        SessionRoster.Changed += RefreshCount;
        RefreshCount();
    }

    private void OnDestroy()
    {
        SessionRoster.Changed -= RefreshCount;
    }

    private void OnContinue()
    {
        continueButton.interactable = false;
        SessionManager.Instance.LoadHouse();
    }

    private void RefreshCount()
    {
        int count = SessionRoster.Instance != null ? SessionRoster.Instance.Count : 0;
        string joined = $"{count}/{SessionManager.MaxPlayers} joined";

        countText.text = isHost ? joined : $"{joined}\n{waitingMessage}";
    }
}
