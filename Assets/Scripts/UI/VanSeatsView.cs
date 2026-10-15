using System;
using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Draws the roster into the van's four seats. Not networked itself — it
/// only reads SessionRoster, which is, so every screen shows the same
/// seating. Your own seat gets a marker.
///
/// A seat that fills pops in; a seat that empties just clears.
/// </summary>
public class VanSeatsView : MonoBehaviour
{
    [Serializable]
    private class SeatSlot
    {
        [Tooltip("Shown while the seat is taken, hidden while empty.")]
        public GameObject root;

        public SpriteRenderer body;
        public TMP_Text nameLabel;

        [Tooltip("Optional. Shown only over your own seat.")]
        public GameObject youMarker;
    }

    [SerializeField] private SkinCatalog catalog;

    [Tooltip("Seat 1 (host) first. Four of them.")]
    [SerializeField] private SeatSlot[] seats = new SeatSlot[SessionManager.MaxPlayers];

    [Header("Pop in")]
    [SerializeField] private float popDuration = 0.3f;

    [Tooltip("How far past full size the pop overshoots before settling.")]
    [SerializeField] private float popOvershoot = 1.25f;

    // Who each seat showed last refresh, to tell a new arrival from a
    // refresh that changed nothing. Null for empty.
    private ulong?[] shown;
    private Vector3[] restScales;

    private void Awake()
    {
        shown = new ulong?[seats.Length];
        restScales = new Vector3[seats.Length];

        for (int i = 0; i < seats.Length; i++)
        {
            if (seats[i].root == null) continue;

            // Names are typed by players; "<color=red>" should read as typed.
            if (seats[i].nameLabel != null) seats[i].nameLabel.richText = false;

            restScales[i] = seats[i].root.transform.localScale;
            seats[i].root.SetActive(false);
        }
    }

    private void Start()
    {
        SessionRoster.Changed += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        SessionRoster.Changed -= Refresh;
    }

    private void Refresh()
    {
        SessionRoster roster = SessionRoster.Instance;
        ulong localId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;

        for (int i = 0; i < seats.Length; i++)
        {
            SeatSlot slot = seats[i];
            if (slot.root == null) continue;

            if (roster == null || !roster.TryGetSeat(i, out SeatEntry entry))
            {
                slot.root.SetActive(false);
                shown[i] = null;
                continue;
            }

            bool arrived = shown[i] != entry.ClientId;
            shown[i] = entry.ClientId;

            SkinCatalog.Skin skin = catalog != null ? catalog.Get(entry.Skin) : null;
            if (slot.body != null) slot.body.sprite = skin?.preview;
            if (slot.nameLabel != null) slot.nameLabel.text = entry.Name.ToString();
            if (slot.youMarker != null) slot.youMarker.SetActive(entry.ClientId == localId);

            slot.root.SetActive(true);
            if (arrived) StartCoroutine(Pop(i));
        }
    }

    private IEnumerator Pop(int index)
    {
        Transform t = seats[index].root.transform;
        Vector3 rest = restScales[index];

        // Up past full size, then settle back: reads as someone hopping in.
        float half = popDuration * 0.5f;
        for (float time = 0f; time < popDuration; time += Time.deltaTime)
        {
            float scale = time < half
                ? Mathf.Lerp(0f, popOvershoot, time / half)
                : Mathf.Lerp(popOvershoot, 1f, (time - half) / half);

            t.localScale = rest * scale;
            yield return null;
        }

        t.localScale = rest;
    }
}
