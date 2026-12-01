using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Components.EquipmentComponents;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>Buying and selling at a spaceport: what is charged, what is refused, and what the player ends up with.</summary>
public class TradeTests
{
    private sealed class Docked
    {
        public Universe Universe { get; }
        public List<string> Messages { get; } = new();
        public Player Player => Universe.Player;

        public Docked(bool docked = true)
        {
            Universe = new Universe("Trader", "trade-seed");
            Universe.Generate(null);
            Universe.Events.Subscribe<MessageRequested>(m => Messages.Add(m.Message));
            Player.Navigator.Clear();

            var planet = DockedWorld.PlanetWith(spaceport: true);
            Universe.ActiveStarSystem.Planets.Clear();
            Universe.ActiveStarSystem.Planets.Add(planet);
            Player.Position = planet.Position + new Vector2(planet.Radius + 20f, 0f);
            if (docked) Universe.Dock(planet);
            Messages.Clear();
        }
    }

    /// <summary>A new gun, as a stocked item is: a fresh object nobody holds.</summary>
    private static WeaponComponent Gun(int price = 200, float mass = 10f)
    {
        var gun = TestGear.Gun();
        gun.Price = price;
        gun.Mass = mass;
        return gun;
    }

    /// <summary>Gives the player exactly this gear and these limits and credits, so the numbers do not depend on any ship type.</summary>
    private static void Prepare(Docked d, int credits, int weapons = 2, float maxMass = 1000f, params EquipmentComponent[] gear)
    {
        TestGear.Arm(d.Player, gear);
        d.Player.ShipType.Limits.MaxWeapons = weapons;
        d.Player.ShipType.Limits.MaxMass = maxMass;
        d.Player.Credits = credits;
    }

    // -- buying equipment -------------------------------------------------------------------

    [Fact]
    public void BuyingEquipment_SpendsThePrice_AndInstallsTheItem()
    {
        var d = new Docked();
        Prepare(d, credits: 500);
        var gun = Gun(price: 200);

        Assert.True(d.Universe.BuyEquipment(gun));

        Assert.Equal(300, d.Player.Credits);
        Assert.Same(gun, Assert.Single(d.Player.Equipment));
        Assert.Contains(d.Messages, m => m.Contains("Bought"));
        d.Universe.Dispose();
    }

    [Fact]
    public void TooFewCredits_RefusesAndChangesNothing()
    {
        var d = new Docked();
        Prepare(d, credits: 199);

        Assert.False(d.Universe.BuyEquipment(Gun(price: 200)));

        Assert.Equal(199, d.Player.Credits);
        Assert.Empty(d.Player.Equipment);
        Assert.Contains(d.Messages, m => m.Contains("Not enough credits"));
        d.Universe.Dispose();
    }

    // -- selling equipment -------------------------------------------------------------------

    [Fact]
    public void SellingEquipment_RemovesIt_AndPaysItsPrice()
    {
        var d = new Docked();
        var gun = Gun(price: 350);
        Prepare(d, credits: 100, gear: gun);

        Assert.True(d.Universe.SellEquipment(gun));

        Assert.Equal(450, d.Player.Credits);
        Assert.Empty(d.Player.Equipment);
        Assert.Contains(d.Messages, m => m.Contains("Sold"));
        d.Universe.Dispose();
    }

    // -- buying a ship -------------------------------------------------------------------------

    [Fact]
    public void ABoughtShip_ReplacesTheOldOne_WithItsDefaultLoadoutAndFullSystems()
    {
        var d = new Docked();
        d.Player.AssignShipType(new Shuttle());
        d.Player.CurrentHullStrength = 1;
        d.Player.Equipment.Add(new UtilityComponent { EquipmentName = "Old Extra" });
        string name = d.Player.Name;
        Vector2 where = d.Player.Position;
        d.Player.Credits = 100000;

        d.Universe.BuyShip(new Runner());

        Assert.Equal("Runner", d.Player.ShipType.ShipTypeName);
        Assert.Equal(d.Player.ShipType.DefaultLoadout, d.Player.Equipment);           // the new ship's own default loadout, nothing of the old
        Assert.DoesNotContain(d.Player.Equipment, item => item.EquipmentName == "Old Extra");
        Assert.Equal(d.Player.MaxHullStrength, d.Player.CurrentHullStrength);         // full again
        Assert.Equal(d.Player.MaxShieldStrength, d.Player.CurrentShieldStrength);
        Assert.Equal(d.Player.MaxFuelLevel, d.Player.CurrentFuelLevel);
        Assert.Equal(name, d.Player.Name);
        Assert.Equal(where, d.Player.Position);
        Assert.True(d.Universe.IsDocked);                                             // and the player is still docked
        d.Universe.Dispose();
    }

    // -- what is saved -------------------------------------------------------------------------

    [Fact]
    public void AfterBuyingAShipAndEquipment_TheCreditsShipAndEquipmentSurviveASaveAndLoad()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"su-trade-{System.Guid.NewGuid():N}.json");
        try
        {
            var d = new Docked();
            d.Player.Credits = 100000;
            Assert.True(d.Universe.BuyShip(ShipStats.BuiltIn().First(type => type.ShipTypeName == "Runner")));
            d.Player.Equipment.Clear();
            d.Player.ShipType.Limits.MaxMass = 100000f;
            d.Player.ShipType.Limits.MaxUtilities = 2;
            Assert.True(d.Universe.BuyEquipment(EquipmentCatalog.All.First(item => item is UtilityComponent)));
            var names = d.Player.Equipment.Select(item => item.EquipmentName).ToList();
            int credits = d.Player.Credits;
            new FileSaveService(path).Save(d.Universe); // docking saves, and so does quitting
            d.Universe.Dispose();

            var loaded = new FileSaveService(path).LoadAll().Single();

            Assert.Equal(credits, loaded.Player.Credits);
            Assert.Equal("Runner", loaded.Player.ShipType.ShipTypeName);
            Assert.Equal(names, loaded.Player.Equipment.Select(item => item.EquipmentName));
            Assert.DoesNotContain(loaded.Player.Equipment, item => item is UnknownComponent);
        }
        finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
    }
}
