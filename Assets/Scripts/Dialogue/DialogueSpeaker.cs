using UnityEngine;

/// <summary>
/// Someone who can talk in a dialogue box: Mr. Magee, a player, anyone later.
/// One asset per character, shared by every line they speak.
/// </summary>
[CreateAssetMenu(menuName = "Spooky/Dialogue Speaker", fileName = "Speaker")]
public class DialogueSpeaker : ScriptableObject
{
    public string displayName = "Mr. Magee";

    [Tooltip("Shown in the box's portrait slot.")]
    public Sprite portrait;

    [Tooltip("Optional. Alternates with the portrait while text is typing, so " +
             "the mouth moves. Leave empty for a still portrait.")]
    public Sprite portraitTalking;

    [Tooltip("Optional. A short blip played as letters appear — a voice without " +
             "voice acting.")]
    public AudioClip voiceBlip;

    [Range(0.5f, 2f)] public float voicePitch = 1f;

    public Color nameColor = Color.white;
}
