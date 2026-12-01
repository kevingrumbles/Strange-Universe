using System.Linq;
using Strange_Universe.Game.Components.EquipmentComponents;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>What equipment is worth, which kind of slot it takes, and the limits a ship type puts on what a ship can carry.</summary>
public class LoadoutLimitsTests
{
    /// <summary>A ship with exactly the given limits and no equipment, so a test does not depend on any ship type's numbers.</summary>
    private static Nonplayer ShipWithLimits(int weapons = 1, int shields = 1, int plating = 1, int engines = 1, int utilities = 1, float maxMass = 1000f)
    {
        var ship = TestGear.Arm(new Nonplayer("limits"));
        var limits = ship.ShipType.Limits;
        limits.MaxWeapons = weapons;
        limits.MaxShields = shields;
        limits.MaxPlating = plating;
        limits.MaxEngines = engines;
        limits.MaxUtilities = utilities;
        limits.MaxMass = maxMass;
        return ship;
    }

    private static WeaponComponent Gun(float mass = 10f, int price = 100) { var gun = TestGear.Gun(); gun.Mass = mass; gun.Price = price; return gun; }
    private static ShieldComponent Shield(float mass = 10f, int price = 100) { var shield = TestGear.Shield(); shield.Mass = mass; shield.Price = price; return shield; }

    // -- which limit applies to which kind of equipment ----------------------------------------

    // -- counting, mass and value -----------------------------------------------------------

    // -- the limits ----------------------------------------------------------------------------

    [Fact]
    public void AFreeSlotOfTheKind_LetsItemsIn_UpToExactlyTheLimit()
    {
        var ship = ShipWithLimits(weapons: 2);

        Assert.Equal(InstallCheck.Ok, ship.Install(Gun()));
        Assert.Equal(InstallCheck.Ok, ship.Install(Gun()));   // exactly at the limit is allowed
        Assert.Equal(InstallCheck.NoSlot, ship.Install(Gun()));

        Assert.Equal(2, ship.Equipment.OfType<WeaponComponent>().Count());       // the refused one was not added
    }

    [Fact]
    public void TheMassLimit_IsEnforced_ExactlyAtTheLimitIsAllowed()
    {
        var ship = ShipWithLimits(weapons: 5, maxMass: 100f);
        Assert.Equal(InstallCheck.Ok, ship.Install(Gun(mass: 60f)));

        Assert.Equal(InstallCheck.Ok, ship.CheckInstall(Gun(mass: 40f)));         // 100 of 100
        Assert.Equal(InstallCheck.TooHeavy, ship.CheckInstall(Gun(mass: 40.5f)));  // just over
        Assert.Equal(InstallCheck.TooHeavy, ship.Install(Gun(mass: 41f)));
        Assert.Equal(60f, ship.EquipmentMass);                                    // nothing was added
    }

    // -- the built-in ship types ----------------------------------------------------------------------
}
