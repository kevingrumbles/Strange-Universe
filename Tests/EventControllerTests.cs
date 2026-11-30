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

    [Fact]
    public void TheChanceToJoinAFaction_FallsAsTheFactionGrows_ButNeverReachesZero()
    {
        Assert.Equal(EventController.FactionGrowthChance, EventController.FactionGrowthChanceFor(0), 6);
        Assert.True(EventController.FactionGrowthChanceFor(1) > EventController.FactionGrowthChanceFor(10));
        Assert.True(EventController.FactionGrowthChanceFor(10) > EventController.FactionGrowthChanceFor(100));
        Assert.True(EventController.FactionGrowthChanceFor(10_000) > 0d);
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
    public void ACoreSystem_JoinsANeighbouringFactionMoreOftenThanAStandardOne()
    {
        Assert.InRange(Claims(0, 400, (events, node) => events.CoreSystemSpawn(node)), 362, 400);       // about 96% (the faction counts its home), against about 88%
    }

    [Fact]
    public void AnEmptySystem_IsNeverClaimed_AndNeverFoundsAFaction()
    {
        Assert.Equal(0, Claims(0, 200, (events, node) => events.EmptySystemSpawn(node)));

        var universe = NewUniverse();
        var node = AddNode(universe, "void", "nowhere");
        for (int i = 0; i < 200; i++)
            universe.EventController.EmptySystemSpawn(node);

        Assert.Equal(2, universe.Factions.Count); // the Imperium and the Players
        Assert.Null(node.FactionId);
        Assert.Equal(SystemType.Empty, node.SystemType);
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

    [Fact]
    public void StarSystemSpawnEvent_PicksEachKindOfSystem_StandardBeingTheMostCommon()
    {
        var universe = NewUniverse();
        string sol = universe.StarSystemNodes.First(n => n.IsHome).SystemId;
        var kinds = Enumerable.Range(0, 600).Select(i =>
        {
            var node = AddNode(universe, $"n_{i}", sol); // next to Sol, so a core system is possible
            universe.EventController.StarSystemSpawnEvent(node);
            return node.SystemType;
        }).ToList();

        int standard = kinds.Count(k => k == SystemType.Standard), core = kinds.Count(k => k == SystemType.Core), empty = kinds.Count(k => k == SystemType.Empty);
        Assert.True(core > 0 && empty > 0);
        Assert.True(standard > core && core > empty, $"{standard} standard, {core} core, {empty} empty"); // empty is rare where a core system is possible
    }

    [Fact]
    public void TheKindOfSystem_ShapesWhatIsGenerated()
    {
        for (int i = 0; i < 20; i++)
        {
            StarSystemNode Node(SystemType type) => new() { SystemId = $"seed_{i}", Name = $"S{i}", SystemType = type };
            var standard = StarSystemGenerator.Generate(Node(SystemType.Standard), Universe.NebulaPoolSize);
            var core = StarSystemGenerator.Generate(Node(SystemType.Core), Universe.NebulaPoolSize);
            var empty = StarSystemGenerator.Generate(Node(SystemType.Empty), Universe.NebulaPoolSize);

            Assert.True(core.PlanetCount >= 5 && core.SystemConnectionCount >= 3);
            Assert.True(core.PlanetCount >= standard.PlanetCount);
            Assert.Equal(0, empty.PlanetCount);
            Assert.Equal(0, empty.AsteroidCount);
            Assert.Equal(standard.StarCount, empty.StarCount); // only what the kind changes differs
            Assert.Equal(standard.SystemRadius, core.SystemRadius);
        }
    }

    // -- qualifiers and faction homes ---------------------------------------

    /// <summary>Adds systems c1..c<paramref name="length"/> to the galaxy in a line away from Sol, each connected both ways. System ci is i jumps from Sol.</summary>
    private static List<StarSystemNode> Chain(Universe universe, int length)
    {
        var line = new List<StarSystemNode> { universe.StarSystemNodes.First(n => n.IsHome) };
        for (int i = 1; i <= length; i++)
        {
            var node = AddNode(universe, $"c{i}", line[^1].SystemId);
            line[^1].SystemConnectionIds.Add(node.SystemId);
            line.Add(node);
        }
        return line;
    }

    private static bool CoreAppears(Universe universe, StarSystemNode neighbour, int trials)
    {
        for (int i = 0; i < trials; i++)
        {
            var node = AddNode(universe, $"spawn_{neighbour.SystemId}_{i}", neighbour.SystemId);
            universe.EventController.StarSystemSpawnEvent(node);
            if (node.SystemType == SystemType.Core) return true;
        }
        return false;
    }

    [Fact]
    public void ACoreSystem_CanOnlyBeWithinTenJumpsOfSol()
    {
        var universe = NewUniverse();
        var line = Chain(universe, 11);

        Assert.True(CoreAppears(universe, line[9], 400));   // the new system is 10 jumps from Sol
        Assert.False(CoreAppears(universe, line[10], 400)); // 11 jumps
    }

    [Fact]
    public void ANewSystem_NextToAFactionWithNoHome_AlwaysJoinsIt_WhateverItsKind()
    {
        var universe = NewUniverse();
        var g1 = AddNode(universe, "g1");
        var o = AddNode(universe, "o");
        var homed = AddFaction(universe, "g", "g1", g1);
        var homeless = AddFaction(universe, "h", null, o);

        for (int i = 0; i < 300; i++)
        {
            var node = AddNode(universe, $"new_{i}", "g1", "o");
            universe.EventController.StarSystemSpawnEvent(node);

            Assert.Same(homeless, universe.FactionRegistry.OwnerOf(node.SystemId)); // not the faction with a home, not left unclaimed
        }
        foreach (var spawn in new System.Action<StarSystemNode>[] { universe.EventController.StandardSystemSpawn, universe.EventController.CoreSystemSpawn, universe.EventController.EmptySystemSpawn })
        {
            var node = AddNode(universe, $"kind_{spawn.Method.Name}", "o");
            spawn(node);
            Assert.Same(homeless, universe.FactionRegistry.OwnerOf(node.SystemId));
        }
        Assert.Equal(new[] { "g1" }, universe.FactionRegistry.SystemsOf(homed));
    }

    [Fact]
    public void AFoundedFaction_HasNoHomeYet()
    {
        var universe = NewUniverse();
        var node = AddNode(universe, "far", "nowhere");
        for (int i = 0; i < 100 && node.FactionId == null; i++)
            universe.EventController.CoreSystemSpawn(node);

        var faction = universe.FactionRegistry.OwnerOf(node.SystemId);
        Assert.NotNull(faction);
        Assert.Null(faction.HomeSystemId);
    }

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

    [Fact]
    public void AFactionsHome_IsNeverOnTheEdge_AndLikelierTheDeeperItIs()
    {
        var (universe, faction, _) = ZoneOfSeven();
        var homes = new Dictionary<string, int>();
        int settled = 0;

        for (int i = 0; i < 600; i++)
        {
            faction.HomeSystemId = null;
            universe.EventController.SettleFactionHome(faction);
            if (faction.HomeSystemId == null) continue;
            settled++;
            homes[faction.HomeSystemId] = homes.GetValueOrDefault(faction.HomeSystemId) + 1;
        }

        Assert.Subset(new HashSet<string> { "n2", "n3", "n4" }, homes.Keys.ToHashSet()); // never n0, n1, n5, n6
        Assert.True(homes["n3"] > homes["n2"] && homes["n3"] > homes["n4"]);              // the centre is the likeliest
        Assert.InRange(settled, 300, 390);                                                // 4 of 7 in the weights: about 57%
    }

    [Fact]
    public void AFaction_WithNothingBeyondItsEdge_DoesNotSettle_AndAnEmptySystemIsNeverTheHome()
    {
        var (universe, faction, line) = ZoneOfSeven();
        for (int i = 0; i < 100; i++)
            universe.EventController.SettleFactionHome(faction);
        Assert.NotNull(faction.HomeSystemId); // there is depth: it settles eventually

        line[3].SystemType = SystemType.Empty;
        for (int i = 0; i < 300; i++)
        {
            faction.HomeSystemId = null;
            universe.EventController.SettleFactionHome(faction);
            Assert.NotEqual("n3", faction.HomeSystemId);
        }

        var shallow = AddFaction(universe, "s", null, line[0]); // takes n0, the edge, from the first faction
        for (int i = 0; i < 100; i++)
            universe.EventController.SettleFactionHome(shallow);
        Assert.Null(shallow.HomeSystemId);
    }

    [Fact]
    public void AFactionWithAHome_KeepsIt()
    {
        var (universe, faction, _) = ZoneOfSeven();
        faction.HomeSystemId = "n2";

        for (int i = 0; i < 50; i++)
            universe.EventController.SettleFactionHome(faction);

        Assert.Equal("n2", faction.HomeSystemId);
    }

    [Fact]
    public void EnteringASystemAgain_CreatesNoNewSystems_SoNothingNewIsClaimed()
    {
        var universe = NewUniverse();
        var owned = universe.FactionRegistry.SystemsOf(universe.Factions[0]).ToList();
        int nodes = universe.StarSystemNodes.Count;

        universe.Generate(null); // Sol is already discovered

        Assert.Equal(nodes, universe.StarSystemNodes.Count);
        Assert.Equal(owned.OrderBy(id => id), universe.FactionRegistry.SystemsOf(universe.Factions[0]).OrderBy(id => id));
    }

    [Fact]
    public void AFoundedFaction_HasAThemedName_AndFactionsOfSeveralThemesAppear()
    {
        var universe = NewUniverse();
        for (int i = 0; i < 400; i++)
            universe.EventController.CoreSystemSpawn(AddNode(universe, $"far_{i}", "nowhere"));

        var founded = universe.Factions.Where(f => f.FactionId is not (Faction.ImperiumId or Faction.PlayerId)).ToList();
        Assert.All(founded, faction => Assert.False(string.IsNullOrWhiteSpace(faction.Name)));
        Assert.True(founded.Select(f => f.Theme).Distinct().Count() >= 4);
        Assert.True(founded.Count(f => f.Theme == FactionTheme.Human) > founded.Count(f => f.Theme == FactionTheme.Alien));
    }

    [Fact]
    public void EmptySystems_AreRareWhereACoreSystemIsPossible_AndCommonerBeyondIt()
    {
        var universe = NewUniverse();
        var line = Chain(universe, 12);

        double EmptyShare(StarSystemNode neighbour)
        {
            int empty = 0;
            for (int i = 0; i < 800; i++)
            {
                var node = AddNode(universe, $"e_{neighbour.SystemId}_{i}", neighbour.SystemId);
                universe.EventController.StarSystemSpawnEvent(node);
                if (node.SystemType == SystemType.Empty) empty++;
            }
            return empty / 800.0;
        }

        Assert.True(EmptyShare(line[3]) < 0.06);   // about 2%
        Assert.True(EmptyShare(line[12]) > 0.14);  // about 22%
    }
}
