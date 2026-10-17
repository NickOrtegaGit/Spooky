using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A run of dialogue lines played one after another in the dialogue box. Written
/// in the Inspector — one asset per conversation, or per part of one.
///
/// Assets rather than scene data so a conversation can later be referred to
/// by index across the network: a scripted multiplayer message would be the
/// host telling every client "play sequence N", never the text itself.
/// </summary>
[CreateAssetMenu(menuName = "Spooky/Dialogue Sequence", fileName = "Dialogue")]
public class DialogueSequence : ScriptableObject
{
    [Serializable]
    public class Line
    {
        public DialogueSpeaker speaker;

        [TextArea(2, 5)]
        public string text;
    }

    public List<Line> lines = new List<Line>();
}
