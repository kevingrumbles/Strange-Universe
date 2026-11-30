using Strange_Universe.Game.Entities;

namespace Strange_Universe.Game.Components.EquipmentComponents;

/// <summary>A test item: moves the universe on a number of steps at once (see <see cref="Universe.AdvanceUniverse"/>), to see factions spread and fight. Only for sale in test mode.</summary>
public sealed class UniverseTickerComponent : SingleUseComponent
{
    /// <summary>How many universe steps one use makes.</summary>
    public const int Ticks = 20;

    public override void Use(Universe universe)
    {
        for (int i = 0; i < Ticks; i++)
            universe.AdvanceUniverse();
    }
}
