using Strange_Universe.Game.Entities;

namespace Strange_Universe.Game.Components.EquipmentComponents;

/// <summary>
/// An item that is used up when it is bought instead of being installed, so it needs no slot and has no mass and cannot be sold back.
/// Each one says what it does in <see cref="Use"/>.
/// </summary>
public abstract class SingleUseComponent : EquipmentComponent
{
    private protected SingleUseComponent() : base(EquipmentType.SingleUse) { }

    /// <summary>Does what the item is for. Called once the price has been paid.</summary>
    public abstract void Use(Universe universe);
}
