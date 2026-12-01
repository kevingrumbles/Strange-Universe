using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.Components.PlanetComponents;
using Strange_Universe.Game.Entities;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>Which planets have a spaceport, and what its services do.</summary>
public class SpaceportTests
{
    private static Planet PlanetNumber(int i, string system = "sys") =>
        new($"{system}_Planet_{i}", 90f, 200f, 3000f, 9000f, 1 + i % 8, 8);

    [Fact]
    public void Refuel_FillsTheFuel_AndRepair_FillsTheHull()
    {
        var universe = new Universe("Port", "port-seed");
        var player = universe.Player;
        player.CurrentFuelLevel = 0;
        player.CurrentHullStrength = 1;

        new RefuelService().Perform(universe);
        Assert.Equal(player.MaxFuelLevel, player.CurrentFuelLevel);
        Assert.Equal(1, player.CurrentHullStrength); // refuelling does not repair

        new RepairService().Perform(universe);
        Assert.Equal(player.MaxHullStrength, player.CurrentHullStrength);
    }
}
