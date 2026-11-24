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
    public void ShipSpawnEvent_SpawnsShips()
    {
        using var sim = new NavSim();
        int before = sim.System.Npcs.Count;

        sim.Universe.EventController.ShipSpawnEvent(sim.System);

        Assert.True(sim.System.Npcs.Count > before);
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
    public void TwoUniversesWithTheSameSeed_MakeTheSameRollsInTheSameOrder()
    {
        List<bool> Outcomes()
        {
            var universe = new Universe("Test", "a-fixed-seed");
            universe.Generate(null);
            var imperium = universe.Factions[0];
            var outcomes = new List<bool>();
            for (int i = 0; i < 20; i++)
            {
                var node = new StarSystemNode { SystemId = $"new_{i}", SystemConnectionIds = { imperium.HomeSystemId } };
                universe.EventController.StarSystemSpawnEvent(node);
                outcomes.Add(universe.FactionRegistry.OwnerOf(node.SystemId) != null);
            }
            return outcomes;
        }

        Assert.Equal(Outcomes(), Outcomes());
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
