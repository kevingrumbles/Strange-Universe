using Strange_Universe.Game.Entities;

namespace Strange_Universe.Game.Components.EquipmentComponents;

/// <summary>Discovers the nearest undiscovered star systems (see <see cref="Universe.ScanSystems"/>).</summary>
public sealed class SystemScannerComponent : SingleUseComponent
{
    /// <summary>How many systems one scan discovers.</summary>
    public const int SystemsDiscovered = 10;

    public override void Use(Universe universe) => universe.ScanSystems(SystemsDiscovered);
}
