using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Components.EquipmentComponents;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

public class ShipComponentTests
{
    private static FlightStats Flight => new()
    {
        ThrustForce   = 100f,
        RotationSpeed = 2f,
        MaxSpeed      = 500f,
        SoftCapStart  = 0.75f,
        Mass          = 1f,
    };

    private static DurabilityStats Durable => new() { MaxHull = 100, MaxFuel = 10 };

    // -- ShipPhysics ---------------------------------------------------------

    // -- ShipDurability ------------------------------------------------------

    [Fact]
    public void Durability_ShieldsAbsorbFirst()
    {
        var d = Fitted(Generator(strength: 50f));
        d.Shield = 50;

        d.ApplyDamage(30);

        Assert.Equal(20, d.Shield);
        Assert.Equal(100, d.Hull);
    }

    // -- Equipment adds to the ship's base strength ---------------------------

    // -- Shield recharge: each generator holds and recharges its own strength ---

    private static ShieldComponent Generator(float strength = 20f, float rate = 10f, float delay = 2f) => new()
    {
        EquipmentName = "Test Generator", ShieldStrength = strength, RechargeRate = rate, RechargeDelay = delay,
    };

    private static ShipDurability Fitted(params ShieldComponent[] generators)
    {
        var gear = new List<EquipmentComponent>(generators);
        return new ShipDurability(() => Durable, () => gear) { Hull = 100 };
    }

    private static void Run(ShipDurability d, float seconds)
    {
        for (int i = 0; i < (int)(seconds * 60f + 0.5f); i++)
            d.Update(1f / 60f);
    }

    [Fact]
    public void AHit_OnlyDamagesTheFirstActiveGenerator_ButRestartsEveryGeneratorsDelay()
    {
        var first  = Generator(strength: 10f, rate: 5f, delay: 3f);
        var second = Generator(strength: 10f, rate: 5f, delay: 6f);
        var d = Fitted(first, second);
        d.Shield = 15; // the first is full, the second is at 5

        d.ApplyDamage(4);

        Assert.Equal(6f, first.Strength);
        Assert.Equal(5f, second.Strength); // untouched
        Assert.Equal(3f, first.RechargeDelayRemaining);
        Assert.Equal(6f, second.RechargeDelayRemaining); // but its recharge was put off too

        Run(d, 2f);
        Assert.Equal(5f, second.Strength); // still waiting
        Assert.Equal(6f, first.Strength);
    }

    // -- WeaponSystem --------------------------------------------------------

    // -- Ship facade --------------------------------------------------------

    [Fact]
    public void Ship_ShipTypeIsSavedByName_AndRestoredAsTheFullType()
    {
        var ship = new Nonplayer("n");
        string json = System.Text.Json.JsonSerializer.Serialize(ship.ShipType, new System.Text.Json.JsonSerializerOptions { Converters = { new ShipStatsConverter() } });
        Assert.Equal("{\"ShipTypeName\":\"Shuttle\"}", json);

        var restored = System.Text.Json.JsonSerializer.Deserialize<ShipStats>(json, new System.Text.Json.JsonSerializerOptions { Converters = { new ShipStatsConverter() } });
        Assert.Equal(new Shuttle().Flight.MaxSpeed, restored.Flight.MaxSpeed);
        Assert.Equal("Shuttle", restored.ShipTypeName);
    }

    // -- Ship types and default loadouts ----------------------------------------
}
