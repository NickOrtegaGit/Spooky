using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Eyes adjusted to the dark: a large, very dim light around the local player
/// that lifts nearby surroundings just out of pitch black, while everything
/// further away stays black.
///
/// Owner only. This is not light — it is how well *you* can see — so it
/// switches on for the player's own client and nowhere else. Every other copy
/// of the player has it off: a teammate's eyesight must not light the room on
/// your screen. The warm bubble (PlayerLightControl) is the real light,
/// visible to everyone.
///
/// Deliberately separate from that bubble. The two differ in who sees them,
/// in what the flashlight does to them (the flashlight suppresses the bubble
/// and leaves this alone), and in shape: a bright core and a long faint tail
/// need two lights stacked, which one light's single falloff cannot do.
/// </summary>
public class DarkVision : NetworkBehaviour
{
    [Tooltip("The dim vision light — a child of the player, separate from the " +
             "warm bubble. Large outer radius, very low intensity, cold color.")]
    [SerializeField] private Light2D visionLight;

    private void Awake()
    {
        // Off until we know whose copy this is, so a remote player's vision
        // never flashes on for a frame at spawn.
        if (visionLight != null) visionLight.enabled = false;
    }

    public override void OnNetworkSpawn()
    {
        if (visionLight != null) visionLight.enabled = IsOwner;
    }

    public override void OnNetworkDespawn()
    {
        if (visionLight != null) visionLight.enabled = false;
    }
}
