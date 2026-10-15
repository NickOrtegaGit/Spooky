/// <summary>
/// A note from the scene being left to the scene being loaded: which way the
/// camera should enter from. The cut between scenes happens while the screen
/// is fully dark, so a pan out of one scene and a pan into the next read as
/// one continuous camera move.
/// </summary>
public static class ScreenTransition
{
    public enum Entry
    {
        /// <summary>Appear at rest, no pan — first launch, or no transition.</summary>
        None,

        /// <summary>Start above the scene in darkness and pan down into it.</summary>
        FromAbove,

        /// <summary>Start below the scene in darkness and pan up into it.</summary>
        FromBelow,
    }

    public static Entry Next { get; set; } = Entry.None;

    public static Entry Take()
    {
        Entry entry = Next;
        Next = Entry.None;
        return entry;
    }
}
