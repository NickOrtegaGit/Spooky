/// <summary>
/// A piece of laundry lying somewhere in the house: picked up, carried and
/// dropped like any item, and loaded into the LaundryWasher. Only marks the
/// item as clothing — everything else is CarryableItem. See Docs/Tasks.md.
/// </summary>
public class ClothingItem : CarryableItem
{
    /// <summary>Nothing to do with a sock in your hand but carry it.</summary>
    public override void Use(ulong clientId) { }
}
