/// <summary>
/// A piece of laundry lying somewhere in the house: picked up, carried and
/// dropped like any item, and loaded into the LaundryWasher. See
/// Docs/Tasks.md.
///
/// Holding a LaundryBasket, E puts it in the basket instead — and a full
/// basket shows no prompt at all, so it is never swapped for one sock.
/// </summary>
public class ClothingItem : CarryableItem
{
    private const string BasketPrompt = "Put in basket";

    public override bool IsAvailableTo(ulong clientId)
    {
        LaundryBasket basket = PlayerItemSlot.HeldBy<LaundryBasket>(clientId);
        return basket == null || !basket.IsFull;
    }

    public override string PromptFor(ulong clientId) =>
        PlayerItemSlot.HeldBy<LaundryBasket>(clientId) != null ? BasketPrompt : base.PromptFor(clientId);

    public override void Interact(ulong clientId)
    {
        if (!IsServer) return;

        LaundryBasket basket = PlayerItemSlot.HeldBy<LaundryBasket>(clientId);
        if (basket == null)
        {
            base.Interact(clientId);
            return;
        }

        // Into the basket: the piece is gone, the basket counts it. First
        // request wins, as with a pickup.
        if (IsHeld || !basket.ServerTryAdd()) return;
        NetworkObject.Despawn(true);
    }

    /// <summary>Nothing to do with a sock in your hand but carry it.</summary>
    public override void Use(ulong clientId) { }
}
