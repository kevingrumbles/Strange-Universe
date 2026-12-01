using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.EventSystem;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

public class EventControllerTests
{
    private static Universe NewUniverse()
    {
        var universe = new Universe("Test");
        universe.Generate(null);
        return universe;
    }

    // -- RandomSystemEvent -------------------------------------------------

    // -- ShipSpawnEvent ----------------------------------------------------

    // -- StarSystemSpawnEvent ----------------------------------------------

    /// <summary>Adds a system to the galaxy, connected to <paramref name="connections"/> (new systems are always in the galaxy when they are spawned).</summary>
    private static StarSystemNode AddNode(Universe universe, string id, params string[] connections)
    {
        var node = new StarSystemNode { SystemId = id, Name = id, SystemConnectionIds = new HashSet<string>(connections) };
        universe.StarSystemNodes.Add(node);
        return node;
    }

    /// <summary>Adds a faction that owns <paramref name="owned"/>.</summary>
    private static Faction AddFaction(Universe universe, string id, string home, params StarSystemNode[] owned)
    {
        var faction = new Faction { FactionId = id, Name = id, HomeSystemId = home };
        universe.FactionRegistry.AddFaction(faction);
        foreach (var node in owned)
            universe.FactionRegistry.Claim(faction, node.SystemId);
        return faction;
    }

    /// <summary>Runs <paramref name="spawn"/> for new systems next to a faction that owns <paramref name="factionSize"/> other systems besides its home; how many of them it claimed.</summary>
    private static int Claims(int factionSize, int trials, System.Action<EventController, StarSystemNode> spawn)
    {
        var universe = NewUniverse();
        var home = AddNode(universe, "home");
        var owned = Enumerable.Range(0, factionSize).Select(n => AddNode(universe, $"owned_{n}")).Prepend(home).ToArray();
        var faction = AddFaction(universe, "f", "home", owned);

        int claims = 0;
        for (int i = 0; i < trials; i++)
        {
            var node = AddNode(universe, $"new_{i}", "home");
            spawn(universe.EventController, node);
            if (node.FactionId == "f") claims++;

            node.FactionId = null; // so the faction stays the same size for the next one
            universe.Factions = universe.Factions;
        }
        return claims;
    }

    [Fact]
    public void AStandardSystem_UsuallyJoinsASmallNeighbouringFaction_AndRarelyALargeOne()
    {
        Assert.InRange(Claims(0, 400, (events, node) => events.StandardSystemSpawn(node)), 320, 380);   // about 88% (the faction counts its home)
        Assert.InRange(Claims(1000, 400, (events, node) => events.StandardSystemSpawn(node)), 0, 35);   // about 3%
    }

    [Fact]
    public void ASystemNextToNoOwnedSystem_MayFoundAFactionOfItsOwn_OtherwiseStaysUnclaimed()
    {
        var universe = NewUniverse();
        int founded = 0;
        for (int i = 0; i < 400; i++)
        {
            var node = AddNode(universe, $"far_{i}", "nowhere");
            universe.EventController.CoreSystemSpawn(node); // about 25%

            var owner = universe.FactionRegistry.OwnerOf(node.SystemId);
            if (owner == null) continue;
            founded++;
            Assert.Null(owner.HomeSystemId); // it settles one as it grows
            Assert.Equal(new[] { node.SystemId }, universe.FactionRegistry.SystemsOf(owner));
            Assert.Equal(owner.FactionId, node.FactionId);
            Assert.Contains(owner, universe.Factions);
        }

        Assert.InRange(founded, 60, 140);
        Assert.Equal(founded + 2, universe.Factions.Count); // and the Imperium and the Players
        Assert.Equal(universe.Factions.Count, universe.Factions.Select(f => f.FactionId).Distinct().Count());
    }

    // -- qualifiers and faction homes ---------------------------------------

    /// <summary>A faction owning a line of systems n0..n6 where only n1..n5 are explored: n0 and n6 are its edge.</summary>
    private static (Universe universe, Faction faction, List<StarSystemNode> line) ZoneOfSeven()
    {
        var universe = NewUniverse();
        var line = Enumerable.Range(0, 7).Select(i => AddNode(universe, $"n{i}")).ToList();
        for (int i = 0; i < 7; i++)
        {
            line[i].Discovered = i is > 0 and < 6;
            if (i > 0) line[i].SystemConnectionIds.Add(line[i - 1].SystemId);
            if (i < 6) line[i].SystemConnectionIds.Add(line[i + 1].SystemId);
        }
        return (universe, AddFaction(universe, "z", null, line.ToArray()), line);
    }
}
