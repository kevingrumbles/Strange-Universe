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

    [Fact]
    public void TheChanceOfARandomSystemEvent_StartsAtZero_AndGrowsUntilItIsCertain()
    {
        Assert.Equal(0d, EventController.RandomEventChance(0f));
        Assert.True(EventController.RandomEventChance(30f) < EventController.RandomEventChance(60f));
        Assert.Equal(1d, EventController.RandomEventChance(1_000_000f));
    }

    [Fact]
    public void RandomSystemEvent_NeverHappensAtOnce_AndAlwaysHappensEventually()
    {
        using var sim = new NavSim();
        var events = sim.Universe.EventController;

        for (int i = 0; i < 50; i++)
            Assert.False(events.RandomSystemEvent(sim.System, 0f));

        Assert.True(events.RandomSystemEvent(sim.System, 1_000_000f));
    }

    // -- ShipSpawnEvent ----------------------------------------------------

    [Fact]
    public void ShipSpawnEvent_SpawnsTheSameShips_EachTimeASystemIsEntered()
    {
        using var sim = new NavSim();
        var events = sim.Universe.EventController;
        int before = sim.System.Npcs.Count;

        events.ShipSpawnEvent(sim.System);
        var first = sim.System.Npcs.Skip(before).Select(npc => npc.Name).ToList();
        sim.System.Npcs.RemoveRange(before, sim.System.Npcs.Count - before);

        events.ShipSpawnEvent(sim.System);
        var second = sim.System.Npcs.Skip(before).Select(npc => npc.Name).ToList();

        Assert.NotEmpty(first);
        Assert.Equal(first, second);
    }

    // -- StarSystemSpawnEvent ----------------------------------------------

    [Fact]
    public void TheChanceToJoinAFaction_FallsAsTheFactionGrows_ButNeverReachesZero()
    {
        Assert.Equal(EventController.FactionGrowthChance, EventController.FactionGrowthChanceFor(0), 6);
        Assert.True(EventController.FactionGrowthChanceFor(1) > EventController.FactionGrowthChanceFor(10));
        Assert.True(EventController.FactionGrowthChanceFor(10) > EventController.FactionGrowthChanceFor(100));
        Assert.True(EventController.FactionGrowthChanceFor(10_000) > 0d);
    }

    private static int Claims(int factionSize, int trials)
    {
        var universe = NewUniverse();
        int claims = 0;
        for (int i = 0; i < trials; i++)
        {
            var faction = new Faction { FactionId = "f", Name = "F", HomeSystemId = "home", OwnedSystemIds = new HashSet<string>(Enumerable.Range(0, factionSize).Select(n => $"owned_{n}")) { "home" } };
            universe.Factions = new List<Faction> { faction };
            var node = new StarSystemNode { SystemId = $"new_{i}", SystemConnectionIds = { "home" } };

            universe.EventController.StarSystemSpawnEvent(node);
            if (faction.OwnedSystemIds.Contains(node.SystemId)) claims++;
        }
        return claims;
    }

    [Fact]
    public void ASmallFaction_UsuallyGrowsIntoANewNeighbour_AndALargeOneRarely()
    {
        Assert.InRange(Claims(factionSize: 0, trials: 400), 260, 380); // about 75%
        Assert.InRange(Claims(factionSize: 1000, trials: 400), 0, 20); // under 1%
    }

    [Fact]
    public void ANewSystem_NextToNoOwnedSystem_StaysIndependent()
    {
        var universe = NewUniverse();
        var node = new StarSystemNode { SystemId = "new", SystemConnectionIds = { "nowhere" } };

        universe.EventController.StarSystemSpawnEvent(node);

        Assert.Null(universe.FactionRegistry.OwnerOf("new"));
    }

    [Fact]
    public void ANewSystemsOutcome_IsTheSameForTheSameNode()
    {
        bool Joins()
        {
            var universe = NewUniverse();
            var sol = universe.StarSystemNodes.Single(n => n.IsHome);
            var node = new StarSystemNode { SystemId = "the-new-system", SystemConnectionIds = { sol.SystemId } };
            universe.Factions[0].OwnedSystemIds.RemoveWhere(id => id != sol.SystemId); // the same starting size every time
            universe.Factions = universe.Factions;

            universe.EventController.StarSystemSpawnEvent(node);
            return universe.FactionRegistry.OwnerOf("the-new-system") != null;
        }

        Assert.Equal(Joins(), Joins());
    }

    [Fact]
    public void EnteringASystemAgain_CreatesNoNewSystems_SoNothingNewIsClaimed()
    {
        var universe = NewUniverse();
        var owned = universe.Factions[0].OwnedSystemIds.ToList();
        int nodes = universe.StarSystemNodes.Count;

        universe.Generate(null); // Sol is already discovered

        Assert.Equal(nodes, universe.StarSystemNodes.Count);
        Assert.Equal(owned.OrderBy(id => id), universe.Factions[0].OwnedSystemIds.OrderBy(id => id));
    }
}
