using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Components.EquipmentComponents;
using Strange_Universe.Game.Entities;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

public class SystemScannerTests
{
    private static StarSystemNode Node(string id, params string[] connections) =>
        new() { SystemId = id, Name = id, SystemConnectionIds = new HashSet<string>(connections) };

    /// <summary>A chain a - b - c - d - e - f, with a also linked to x, and a entered.</summary>
    private static GalaxyGraph Chain()
    {
        var nodes = new List<StarSystemNode>
        {
            Node("a", "b", "x"), Node("b", "a", "c"), Node("c", "b", "d"), Node("d", "c", "e"), Node("e", "d", "f"), Node("f", "e"), Node("x", "a"),
        };
        nodes[0].Discovered = true;
        return new GalaxyGraph(nodes);
    }

    [Fact]
    public void TheClosestUnknownSystems_ComeNearestFirst_ByConnectionsCrossed()
    {
        var found = Chain().ClosestUnknownSystems("a", 3);

        Assert.Equal(new[] { "b", "x", "c" }, found.Select(n => n.SystemId));
    }

    [Fact]
    public void KnownSystems_AreSkipped_AndAskingForMoreThanThereAreGivesWhatThereIs()
    {
        var galaxy = Chain();
        galaxy.FindById("b").Discovered = true;

        var found = galaxy.ClosestUnknownSystems("a", 100);

        Assert.DoesNotContain(found, n => n.SystemId == "a" || n.SystemId == "b");
        Assert.Equal(5, found.Count);
    }

    private static Universe DockedUniverse()
    {
        var universe = new Universe("Scanner", "scan-seed");
        universe.Generate(null);
        universe.Player.Navigator.Clear();
        var planet = DockedWorld.PlanetWith(spaceport: true);
        universe.ActiveStarSystem.Planets.Clear();
        universe.ActiveStarSystem.Planets.Add(planet);
        universe.Dock(planet);
        universe.Player.Credits = 10_000;
        return universe;
    }


    [Fact]
    public void BuyingAScanner_ChargesItsPrice_DiscoversTheNearestSystems_AndInstallsNothing()
    {
        using var universe = DockedUniverse();
        var scanner = EquipmentCatalog.SystemScanner;
        int equipment = universe.Player.Equipment.Count;
        var expected = universe.Galaxy.ClosestUnknownSystems(universe.Player.CurrentStarSystemID, 10).Select(n => n.SystemId).ToList();
        Assert.NotEmpty(expected);

        Assert.True(universe.BuyEquipment(scanner));

        Assert.Equal(10_000 - scanner.Price, universe.Player.Credits);
        Assert.Equal(equipment, universe.Player.Equipment.Count);
        Assert.All(expected, id => Assert.True(universe.Galaxy.FindById(id).Discovered));
        // as if visited: each now has its own connections
        Assert.All(expected, id => Assert.True(universe.Galaxy.FindById(id).SystemConnectionIds.Count > 0));
    }

    [Fact]
    public void AScan_DiscoversTenSystems_EachPickedAfterTheLastWasDiscovered()
    {
        using var universe = DockedUniverse();
        int before = universe.StarSystemNodes.Count(n => n.Discovered);

        universe.BuyEquipment(EquipmentCatalog.SystemScanner);

        // ten new ones, though only the systems next to the start were known: later ones are found through the connections of earlier ones
        Assert.Equal(before + SystemScannerComponent.SystemsDiscovered, universe.StarSystemNodes.Count(n => n.Discovered));
    }
}
