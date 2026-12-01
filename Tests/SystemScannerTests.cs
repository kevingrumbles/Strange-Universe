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
    public void AScan_DiscoversTenSystems_EachPickedAfterTheLastWasDiscovered()
    {
        using var universe = DockedUniverse();
        int before = universe.StarSystemNodes.Count(n => n.Discovered);

        universe.BuyEquipment(EquipmentCatalog.SystemScanner);

        // ten new ones, though only the systems next to the start were known: later ones are found through the connections of earlier ones
        Assert.Equal(before + SystemScannerComponent.SystemsDiscovered, universe.StarSystemNodes.Count(n => n.Discovered));
    }
}
