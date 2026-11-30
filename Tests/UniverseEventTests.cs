using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Components.PlanetComponents;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.EventSystem;
using Strange_Universe.Game.Entities;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>The universe's own events: factions spreading into unclaimed systems and taking systems from each other, in stages.</summary>
public class UniverseEventTests
{
    private static Universe NewUniverse()
    {
        var universe = new Universe("Test");
        universe.Generate(null);
        return universe;
    }

    private static StarSystemNode AddNode(Universe universe, string id, params string[] connections)
    {
        var node = new StarSystemNode { SystemId = id, Name = id, Discovered = true, SystemConnectionIds = new HashSet<string>(connections) };
        universe.StarSystemNodes.Add(node);
        foreach (var other in connections.Select(universe.Galaxy.FindById).Where(other => other != null))
            other.SystemConnectionIds.Add(id);
        return node;
    }

    private static Faction AddFaction(Universe universe, string id, string home, int aggression, FactionTheme theme = FactionTheme.Human, params StarSystemNode[] owned)
    {
        var faction = new Faction { FactionId = id, Name = id, HomeSystemId = home, Aggression = aggression, Theme = theme };
        universe.FactionRegistry.AddFaction(faction);
        foreach (var node in owned)
            universe.FactionRegistry.Claim(faction, node.SystemId);
        return faction;
    }

    /// <summary>A defender of <paramref name="size"/> systems in a line (d0 is its home), with an attacker's system a0 next to its last one.</summary>
    private static (Universe universe, Faction defender, Faction attacker, List<StarSystemNode> defended, StarSystemNode a0) Border(int defenderAggression, int attackerAggression, int size = 3)
    {
        var universe = NewUniverse();
        var defended = new List<StarSystemNode>();
        for (int i = 0; i < size; i++)
            defended.Add(AddNode(universe, $"d{i}", i == 0 ? Array.Empty<string>() : new[] { $"d{i - 1}" }));
        var a0 = AddNode(universe, "a0", defended[^1].SystemId);
        var defender = AddFaction(universe, "d", "d0", defenderAggression, owned: defended.ToArray());
        var attacker = AddFaction(universe, "a", "a0", attackerAggression, owned: a0);
        return (universe, defender, attacker, defended, a0);
    }

    // -- Stages -------------------------------------------------------------

    [Fact]
    public void ASystemIsTaken_OnlyAfterTheLastStage_AndTheChallengeEndsWithIt()
    {
        var (universe, defender, attacker, defended, _) = Border(0, 0);
        var registry = universe.FactionRegistry;
        var target = defended[^1];

        for (int stage = 1; stage <= FactionRegistry.MaxChallengeStage; stage++)
        {
            Assert.False(registry.Challenge(attacker, target.SystemId));
            Assert.Equal(stage, target.ChallengeStage);
            Assert.Same(defender, registry.OwnerOf(target.SystemId));
        }

        Assert.True(registry.Challenge(attacker, target.SystemId));
        Assert.Same(attacker, registry.OwnerOf(target.SystemId));
        Assert.Null(target.ChallengerId);
        Assert.Equal(0, target.ChallengeStage);
    }

    [Fact]
    public void TheStageDecidesTheControlOfASystem()
    {
        var node = new StarSystemNode();
        Assert.Equal(SystemControl.Unclaimed, node.Control);
        node.FactionId = "x";
        Assert.Equal(SystemControl.Secure, node.Control);
        node.ChallengerId = "y";
        node.ChallengeStage = 1;
        Assert.Equal(SystemControl.Pressured, node.Control);
        node.ChallengeStage = 2;
        Assert.Equal(SystemControl.Contested, node.Control);
        node.ChallengeStage = 3;
        Assert.Equal(SystemControl.Falling, node.Control);
    }

    [Fact]
    public void AnotherChallenger_PushesTheFirstBack_BeforeItGainsAnything()
    {
        var (universe, _, first, defended, a0) = Border(0, 0);
        var second = AddFaction(universe, "s", "s0", 0, owned: AddNode(universe, "s0", defended[^1].SystemId));
        var registry = universe.FactionRegistry;
        var target = defended[^1];
        registry.Challenge(first, target.SystemId, 2);

        registry.Challenge(second, target.SystemId);
        Assert.Equal(first.FactionId, target.ChallengerId);
        Assert.Equal(1, target.ChallengeStage);

        registry.Challenge(second, target.SystemId);
        Assert.Null(target.ChallengerId); // the first is gone, and the second has not begun
        Assert.Equal(0, target.ChallengeStage);
        Assert.NotNull(a0);
    }

    [Fact]
    public void Retreat_NeverGoesBelowNothing_AndEndsTheChallenge()
    {
        var (universe, _, attacker, defended, _) = Border(0, 0);
        var target = defended[^1];
        universe.FactionRegistry.Challenge(attacker, target.SystemId);

        universe.FactionRegistry.Retreat(target, 5);

        Assert.Equal(0, target.ChallengeStage);
        Assert.Null(target.ChallengerId);
    }

    [Fact]
    public void ACapital_IsProtectedWhileTheFactionHasOtherSystems_AndOpenToSiegeWhenItIsTheLast()
    {
        var (universe, defender, _, defended, a0) = Border(0, 0);
        var registry = universe.FactionRegistry;

        Assert.True(registry.IsProtected(defended[0]));
        Assert.False(registry.IsProtected(defended[1])); // not the capital
        Assert.False(registry.IsProtected(a0)); // the attacker has only its capital

        foreach (var node in defended.Skip(1))
            registry.Claim(universe.FactionRegistry.OwnerOf("a0"), node.SystemId);

        Assert.Equal(new[] { "d0" }, registry.SystemsOf(defender));
        Assert.False(registry.IsProtected(defended[0]));
    }

    [Fact]
    public void ALostLastSystem_EndsTheFaction_WhichThenNeverActs()
    {
        var (universe, defender, attacker, defended, _) = Border(3, 3, size: 1); // d0 is the capital and the only system
        var posts = new List<string>();
        universe.Events.Subscribe<MessageRequested>(m => posts.Add(m.Message));
        var target = defended[0];
        universe.FactionRegistry.Challenge(attacker, target.SystemId, FactionRegistry.MaxChallengeStage);

        universe.EventController.FallBack(target);

        Assert.Same(attacker, universe.FactionRegistry.OwnerOf(target.SystemId));
        Assert.Empty(universe.FactionRegistry.SystemsOf(defender));
        Assert.Contains(posts, post => post.Contains("has fallen"));
        for (int i = 0; i < 100; i++)
            universe.EventController.UniverseEvent();
        Assert.Empty(universe.FactionRegistry.SystemsOf(defender));
    }

    // -- Power and resolution ----------------------------------------------

    [Fact]
    public void Power_GrowsWithSystems_AndDependsOnTheKindOfFaction()
    {
        var universe = NewUniverse();
        var nodes = Enumerable.Range(0, 3).Select(i => AddNode(universe, $"p{i}")).ToList();
        var small = AddFaction(universe, "s", null, 0, owned: nodes[0]);
        var big = AddFaction(universe, "b", null, 0, owned: new[] { nodes[1], nodes[2] });
        var registry = universe.FactionRegistry;

        Assert.True(registry.PowerOf(big) > registry.PowerOf(small));

        big.Theme = small.Theme = FactionTheme.Corporate;
        double corporate = registry.PowerOf(big);
        big.Theme = FactionTheme.Human;
        double human = registry.PowerOf(big);
        big.Theme = FactionTheme.Pirate;
        Assert.True(corporate > human && human > registry.PowerOf(big));
    }

    [Fact]
    public void ResolutionWeights_FollowThePowerRatio_WithinALimit()
    {
        var (success, stalemate, backfire) = EventController.ResolutionWeights(5, 5);
        Assert.Equal((40d, 30d, 30d), (success, stalemate, backfire));

        var strong = EventController.ResolutionWeights(1000, 1);
        Assert.Equal((160d, 30d, 7.5), strong);

        var weak = EventController.ResolutionWeights(1, 1000);
        Assert.Equal((10d, 30d, 120d), weak);
    }

    [Fact]
    public void AStrongerFaction_SucceedsMoreOften()
    {
        var (universe, strong, weak, _, _) = Border(0, 0, size: 12);
        var controller = universe.EventController;

        int strongWins = Enumerable.Range(0, 400).Count(_ => controller.Resolve(strong, weak) == EventController.Resolution.Success);
        int weakWins = Enumerable.Range(0, 400).Count(_ => controller.Resolve(weak, strong) == EventController.Resolution.Success);

        Assert.InRange(strongWins, 280, 370); // about 81%
        Assert.InRange(weakWins, 5, 60);     // about 6%
    }

    // -- Challenge ----------------------------------------------------------

    [Fact]
    public void APeacefulFaction_NeverStartsAChallenge()
    {
        var (universe, _, _, defended, a0) = Border(0, 0);

        for (int i = 0; i < 300; i++)
            foreach (var faction in universe.Factions.ToList()) universe.EventController.ChallengeEvent(faction);

        Assert.All(universe.StarSystemNodes, node => Assert.Null(node.ChallengerId));
        Assert.Equal("d", universe.FactionRegistry.OwnerOf(defended[^1].SystemId).FactionId);
        Assert.Equal("a", universe.FactionRegistry.OwnerOf(a0.SystemId).FactionId);
    }

    [Fact]
    public void AWarlikeFaction_PressesItsNeighbour()
    {
        var (universe, _, attacker, defended, _) = Border(0, 3);

        bool pressed = false; // it can be pushed back again, so look along the way, not only at the end
        for (int i = 0; i < 100 && !pressed; i++)
        {
            foreach (var faction in universe.Factions.ToList()) universe.EventController.ChallengeEvent(faction);
            pressed = defended.Any(node => node.ChallengerId == attacker.FactionId) || universe.StarSystemNodes.Any(node => node.FactionId == attacker.FactionId && node.SystemId != "a0");
        }

        Assert.True(pressed);
    }

    [Fact]
    public void ACautiousFaction_OnlyGoesForASystemAlreadyUnderPressure()
    {
        var (universe, _, _, defended, _) = Border(0, 1);

        for (int i = 0; i < 300; i++)
            foreach (var faction in universe.Factions.ToList()) universe.EventController.ChallengeEvent(faction); // it can only posture: nothing is under pressure

        Assert.All(defended, node => Assert.Null(node.ChallengerId));
    }

    [Fact]
    public void AnOffensive_MovesTwoStages_AndASkirmishOne_OrNothingAtAll()
    {
        var (universe, _, attacker, defended, _) = Border(0, 3, size: 1 + 8);
        var target = defended[^1];
        var offensive = new HashSet<int>();
        var skirmish = new HashSet<int>();

        for (int i = 0; i < 300; i++)
        {
            target.ChallengerId = null; target.ChallengeStage = 0;
            universe.EventController.Offensive(attacker, target);
            offensive.Add(target.ChallengeStage);

            target.ChallengerId = null; target.ChallengeStage = 0;
            universe.EventController.Skirmish(attacker, target);
            skirmish.Add(target.ChallengeStage);
        }

        Assert.Equal(new[] { 0, 2 }, offensive.OrderBy(stage => stage));
        Assert.Equal(new[] { 0, 1 }, skirmish.OrderBy(stage => stage));
    }

    [Fact]
    public void AFailedAttack_SetsTheAttackerBack()
    {
        var (universe, _, attacker, defended, _) = Border(0, 3, size: 12); // far weaker than the defender, so it often fails
        var target = defended[^1];

        int backfires = 0;
        for (int i = 0; i < 300; i++)
        {
            target.ChallengerId = attacker.FactionId; target.ChallengeStage = 1;
            universe.EventController.Skirmish(attacker, target);
            if (target.ChallengeStage == 0) backfires++; // success would have made it 2
            Assert.InRange(target.ChallengeStage, 0, 2);
        }
        Assert.True(backfires > 100);
    }

    // -- Expand -------------------------------------------------------------

    [Fact]
    public void Settle_AdvancesOnAnUnclaimedNeighbour_AndTakesItAfterTheLastStage()
    {
        var universe = NewUniverse();
        var home = AddNode(universe, "home");
        var faction = AddFaction(universe, "f", "home", 0, owned: home);
        var free = AddNode(universe, "free", "home");

        for (int i = 0; i <= FactionRegistry.MaxChallengeStage; i++)
        {
            Assert.Null(universe.FactionRegistry.OwnerOf("free"));
            universe.EventController.Settle(faction);
        }

        Assert.Same(faction, universe.FactionRegistry.OwnerOf("free"));
        Assert.Null(free.ChallengerId);
    }

    [Fact]
    public void ACarefulFaction_WillNotExpandIntoASystemARivalBorders_ButAWarlikeOneWill()
    {
        foreach (var (aggression, expands) in new[] { (0, false), (3, true) })
        {
            var universe = NewUniverse();
            var home = AddNode(universe, "home");
            var rival = AddNode(universe, "rival");
            var contested = AddNode(universe, "free", "home", "rival");
            AddFaction(universe, "f", "home", aggression, owned: home);
            AddFaction(universe, "r", "rival", 0, owned: rival);

            for (int i = 0; i < 200; i++)
                foreach (var faction in universe.Factions.ToList()) universe.EventController.ExpandEvent(faction);

            Assert.Equal(expands, contested.ChallengerId != null || contested.FactionId != null);
        }
    }

    // -- Reinforce ----------------------------------------------------------

    [Fact]
    public void Hold_PushesTheChallengerBack_OrLetsItGain_NeverBeyondOneStep()
    {
        var (universe, defender, attacker, defended, _) = Border(0, 0, size: 12);
        var target = defended[^1];
        var results = new List<int>();

        for (int i = 0; i < 300; i++)
        {
            target.FactionId = defender.FactionId;
            target.ChallengerId = attacker.FactionId; target.ChallengeStage = 2;
            universe.EventController.Hold(defender, target);
            results.Add(target.ChallengeStage);
        }

        Assert.All(results, stage => Assert.InRange(stage, 1, 3));
        Assert.True(results.Count(stage => stage == 1) > 180); // a far stronger defender mostly pushes it back
    }

    [Fact]
    public void ACounterattack_HitsBack_WhereTheAttackerIsBeside_OrFails()
    {
        var universe = NewUniverse();
        var d0 = AddNode(universe, "d0");
        var d1 = AddNode(universe, "d1", "d0");
        var c0 = AddNode(universe, "c0", "d1");
        var c1 = AddNode(universe, "c1", "c0");
        var defender = AddFaction(universe, "d", "d0", 3, owned: new[] { d0, d1 });
        var challenger = AddFaction(universe, "c", "c0", 3, owned: new[] { c0, c1 });
        var seen = new HashSet<(int Here, string Strike)>();

        for (int i = 0; i < 300; i++)
        {
            d1.ChallengerId = challenger.FactionId; d1.ChallengeStage = 2;
            c1.ChallengerId = null; c1.ChallengeStage = 0;
            universe.EventController.Counterattack(defender, d1, c1);
            seen.Add((d1.ChallengeStage, c1.ChallengerId));
        }

        Assert.Contains((1, "d"), seen);   // it worked
        Assert.Contains((2, null), seen);  // a stalemate
        Assert.Contains((3, null), seen);  // it backfired
        Assert.Equal(3, seen.Count);
    }

    [Fact]
    public void WithNothingContested_ReinforcingDoesNothing()
    {
        var (universe, _, _, _, _) = Border(3, 3);

        foreach (var faction in universe.Factions.ToList()) universe.EventController.ReinforceEvent(faction);

        Assert.All(universe.StarSystemNodes, node => Assert.Null(node.ChallengerId));
    }

    // -- The universe moves -------------------------------------------------

    [Fact]
    public void WhateverHappens_TheMapStaysConsistent()
    {
        var universe = NewUniverse();
        var registry = universe.FactionRegistry;
        // a few rival factions around the Imperium, each aggressive enough to get things moving
        var free = universe.StarSystemNodes.Where(node => node.FactionId == null).Take(4).ToList();
        for (int i = 0; i < free.Count; i++)
            AddFaction(universe, $"x{i}", free[i].SystemId, i % 4, (FactionTheme)(i % 6), free[i]);

        for (int turn = 0; turn < 600; turn++)
        {
            universe.AdvanceUniverse();
            foreach (var node in universe.StarSystemNodes)
            {
                Assert.InRange(node.ChallengeStage, 0, FactionRegistry.MaxChallengeStage);
                Assert.Equal(node.ChallengerId == null, node.ChallengeStage == 0);
                Assert.NotEqual(node.FactionId, node.ChallengerId ?? "none");
                if (node.FactionId != null) Assert.NotNull(registry.OwnerOf(node.SystemId));
                if (node.ChallengerId != null) Assert.NotNull(registry.Find(node.ChallengerId));
            }
        }

        Assert.Equal(600, universe.Turn);
    }

    [Fact]
    public void LandingAtAPlanet_MovesTheUniverseOn()
    {
        using var universe = DockedWorld.Docked(out _);

        Assert.Equal(1, universe.Turn);
    }

    [Fact]
    public void FactionsFoundedInPlay_GetAnAggressionFittingTheirKind()
    {
        var universe = NewUniverse();
        for (int i = 0; i < 300; i++)
            universe.EventController.CoreSystemSpawn(AddNode(universe, $"far_{i}")); // no neighbours: it may found a faction

        var founded = universe.Factions.Where(f => f.FactionId is not (Faction.ImperiumId or Faction.PlayerId)).ToList();
        Assert.NotEmpty(founded);
        Assert.All(founded, faction =>
        {
            var (min, max) = Faction.AggressionRange(faction.Theme);
            Assert.InRange(faction.Aggression, min, max);
        });
    }

    [Fact]
    public void EveryKindOfFaction_HasAValidAggressionRange()
    {
        foreach (var theme in Enum.GetValues<FactionTheme>())
        {
            var (min, max) = Faction.AggressionRange(theme);
            Assert.InRange(min, 0, max);
            Assert.InRange(max, min, Faction.MaxAggression);
            Assert.True(Faction.PowerFactor(theme) > 0);
        }
    }

    // -- Saving -------------------------------------------------------------

    [Fact]
    public void AChallenge_TheAggression_AndTheTurn_SurviveASaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"su-challenge-{Guid.NewGuid():N}.json");
        try
        {
            var (universe, defender, attacker, defended, _) = Border(2, 3);
            universe.Turn = 41;
            universe.FactionRegistry.Challenge(attacker, defended[^1].SystemId, 2);
            new FileSaveService(path).Save(universe);

            var loaded = new FileSaveService(path).LoadAll().Single();

            var node = loaded.Galaxy.FindById(defended[^1].SystemId);
            Assert.Equal(attacker.FactionId, node.ChallengerId);
            Assert.Equal(2, node.ChallengeStage);
            Assert.Equal(41, loaded.Turn);
            Assert.Equal(3, loaded.Factions.Single(f => f.FactionId == "a").Aggression);
            Assert.Equal(2, loaded.Factions.Single(f => f.FactionId == defender.FactionId).Aggression);
        }
        finally { File.Delete(path); }
    }

    // -- Ships of a faction ----------------------------------------------------

    private static List<Nonplayer> Spawned(Func<NavSim, StarSystemNode> setup, int events = 60)
    {
        using var sim = new NavSim();
        setup(sim);
        var before = sim.System.Npcs.ToList();
        for (int i = 0; i < events; i++)
            sim.Universe.EventController.ShipSpawnEvent(sim.System);
        return sim.System.Npcs.Except(before).OfType<Nonplayer>().ToList();
    }

    [Fact]
    public void ShipsInAnOwnedSystem_ServeItsFaction()
    {
        var ships = Spawned(sim => { var node = sim.System.Node; node.FactionId = "7"; return node; });

        Assert.NotEmpty(ships);
        Assert.All(ships, ship => Assert.Contains(ship.FactionId, new[] { "7", null }));
        Assert.True(ships.Count(ship => ship.FactionId == "7") > ships.Count * 0.75, "mostly the owner's");
        Assert.Contains(ships, ship => ship.FactionId == null); // and a few independents
    }

    [Fact]
    public void ShipsInAnUnclaimedSystem_ServeNoFaction()
    {
        var ships = Spawned(sim => { var node = sim.System.Node; node.FactionId = null; return node; });

        Assert.NotEmpty(ships);
        Assert.All(ships, ship => Assert.Null(ship.FactionId));
    }

    [Fact]
    public void InAContestedSystem_ShipsServeEitherFaction_TheChallengerMoreAsItAdvances()
    {
        double ChallengerShare(int stage)
        {
            var ships = Spawned(sim =>
            {
                var node = sim.System.Node;
                node.FactionId = "7"; node.ChallengerId = "8"; node.ChallengeStage = stage;
                return node;
            }, events: 150);
            Assert.All(ships, ship => Assert.Contains(ship.FactionId, new[] { "7", "8", null }));
            return (double)ships.Count(ship => ship.FactionId == "8") / ships.Count;
        }

        double early = ChallengerShare(1), late = ChallengerShare(3);

        Assert.True(early > 0.1 && early < 0.4, $"{early}");
        Assert.True(late > 0.6 && late < 0.9, $"{late}");
    }

    [Fact]
    public void InASystemBeingExpandedInto_ShipsAreTheExpandersOrUnaffiliated()
    {
        var ships = Spawned(sim =>
        {
            var node = sim.System.Node;
            node.FactionId = null; node.ChallengerId = "8"; node.ChallengeStage = 2;
            return node;
        }, events: 100);

        Assert.All(ships, ship => Assert.Contains(ship.FactionId, new[] { "8", null }));
        Assert.Contains(ships, ship => ship.FactionId == "8");
        Assert.Contains(ships, ship => ship.FactionId == null);
    }

    // -- Scouts --------------------------------------------------------------

    private static List<Nonplayer> Scouts(NavSim sim, int events = 100)
    {
        var before = sim.System.Npcs.ToList();
        for (int i = 0; i < events; i++)
            sim.Universe.EventController.RandomSystemEvent(sim.System, 1_000_000f);
        return sim.System.Npcs.Except(before).OfType<Nonplayer>().Where(ship => ship.Name.StartsWith("Scouting")).ToList();
    }

    [Fact]
    public void AnUnclaimedSystemNextToAFaction_GetsScoutsOfThatFaction()
    {
        using var sim = new NavSim();
        var universe = sim.Universe;
        var node = sim.System.Node;
        var owner = universe.FactionRegistry.Find(Faction.ImperiumId);
        var neighbour = universe.Galaxy.FindById(node.SystemConnectionIds.First());
        node.FactionId = null;
        universe.FactionRegistry.Claim(owner, neighbour.SystemId);

        var scouts = Scouts(sim);

        Assert.NotEmpty(scouts);
        Assert.All(scouts, scout => Assert.Equal(owner.FactionId, scout.FactionId));
    }

    [Fact]
    public void ASystemThatIsClaimed_OrHasNoFactionNextToIt_GetsNoScouts()
    {
        using var sim = new NavSim();
        var node = sim.System.Node;

        node.FactionId = Faction.ImperiumId;
        Assert.Empty(Scouts(sim));

        node.FactionId = null;
        foreach (var other in sim.Universe.StarSystemNodes.Where(n => n != node)) other.FactionId = null; // nobody borders it
        Assert.Empty(Scouts(sim));
    }

    // -- Raids ---------------------------------------------------------------

    private static List<Nonplayer> Raiders(NavSim sim, int events = 60)
    {
        var before = sim.System.Npcs.ToList();
        for (int i = 0; i < events; i++)
            sim.Universe.EventController.RandomSystemEvent(sim.System, 1_000_000f);
        return sim.System.Npcs.Except(before).OfType<Nonplayer>().Where(ship => ship.IsRaider).ToList();
    }

    private static Faction Warlike(NavSim sim, int aggression)
    {
        var faction = new Faction { FactionId = "9", Name = "Warlike", Aggression = aggression };
        sim.Universe.FactionRegistry.AddFaction(faction);
        return faction;
    }

    [Fact]
    public void AHighlyAggressiveFaction_RaidsTheSystemsAroundIt_ACautiousOneNever()
    {
        using var sim = new NavSim();
        var node = sim.System.Node;
        var warlike = Warlike(sim, 3);
        foreach (var other in sim.Universe.StarSystemNodes.Where(n => n != node)) other.FactionId = null;
        sim.Universe.FactionRegistry.Claim(warlike, node.SystemConnectionIds.First());

        node.FactionId = null; // an unclaimed system next to the warlike faction's
        var raiders = Raiders(sim);
        Assert.True(raiders.Count >= 2);
        Assert.All(raiders, ship => Assert.Equal(warlike.FactionId, ship.FactionId));

        node.FactionId = Faction.ImperiumId; // another faction's system is raided too
        Assert.NotEmpty(Raiders(sim));

        warlike.Aggression = 1;
        Assert.Empty(Raiders(sim));
    }

    [Fact]
    public void ARaidingFaction_NeverRaidsItsOwnSystems()
    {
        using var sim = new NavSim();
        var node = sim.System.Node;
        var warlike = Warlike(sim, 3);
        foreach (var other in sim.Universe.StarSystemNodes.Where(n => n != node)) other.FactionId = null;
        sim.Universe.FactionRegistry.Claim(warlike, node.SystemConnectionIds.First());
        sim.Universe.FactionRegistry.Claim(warlike, node.SystemId); // it holds this system, and the one next to it

        Assert.Empty(Raiders(sim));
    }

    [Fact]
    public void ARaider_IsHostileToEveryShipThatIsNotOfItsFaction_AndThoseShipsRespond()
    {
        using var sim = new NavSim();
        var warlike = Warlike(sim, 3);
        var raider = new Nonplayer("raider") { FactionId = warlike.FactionId, IsRaider = true };
        var kin = new Nonplayer("kin") { FactionId = warlike.FactionId };
        var other = new Nonplayer("other") { FactionId = Faction.ImperiumId };
        var independent = new Nonplayer("free");
        foreach (var ship in new[] { raider, kin, other, independent }) sim.System.AddNpc(ship);

        Assert.False(raider.IsEnemyOf(kin));
        Assert.True(raider.IsEnemyOf(other));
        Assert.True(raider.IsEnemyOf(independent));
        Assert.True(raider.IsEnemyOf(sim.Universe.Player));
        Assert.False(other.IsEnemyOf(independent)); // an ordinary ship is not a raider

        sim.RunSystem(1f);

        Assert.True(raider.IsHostileTo(other));
        Assert.True(raider.Navigator.IsAlerting);
        Assert.False(raider.IsHostileTo(kin));
        Assert.True(independent.Navigator.IsAlerting); // it has been flagged, so it reacts as when shot
    }
    // -- The test item ------------------------------------------------------

    private static (Universe universe, EquipmentBayService bay) DockedWithBay(bool testMode)
    {
        var universe = DockedWorld.Docked(out var planet);
        universe.Settings.TestMode = testMode;
        universe.Player.Credits = 1000;
        return (universe, planet.Spaceport.Services.OfType<EquipmentBayService>().Single());
    }

    [Fact]
    public void TheUniverseTicker_IsOnlyForSaleInTestMode()
    {
        var (normal, normalBay) = DockedWithBay(testMode: false);
        var (testing, testingBay) = DockedWithBay(testMode: true);

        Assert.DoesNotContain(normalBay.Rows(normal), row => row.StartsWith("Universe Ticker"));
        Assert.Single(testingBay.Rows(testing), row => row.StartsWith("Universe Ticker"));
        normal.Dispose();
        testing.Dispose();
    }

    [Fact]
    public void BuyingTheUniverseTicker_MovesTheUniverseOnTwentySteps_AndIsUsedUp()
    {
        var (universe, bay) = DockedWithBay(testMode: true);
        int row = bay.Rows(universe).ToList().FindIndex(r => r.StartsWith("Universe Ticker"));
        int turn = universe.Turn;
        int credits = universe.Player.Credits;
        int equipment = universe.Player.Equipment.Count;

        bay.Choose(universe, row);

        Assert.Equal(turn + 20, universe.Turn);
        Assert.Equal(credits, universe.Player.Credits); // it is free
        Assert.Equal(equipment, universe.Player.Equipment.Count);
        universe.Dispose();
    }

    // -- War -----------------------------------------------------------------

    [Fact]
    public void AnAttackOnAnotherFaction_MakesTheTwoHostileToEachOther()
    {
        var (universe, defender, attacker, defended, _) = Border(0, 3);
        Assert.False(universe.FactionRegistry.IsHostile(attacker.FactionId, defender.FactionId));

        universe.EventController.Skirmish(attacker, defended[^1]); // whether it works or not

        Assert.True(universe.FactionRegistry.IsHostile(attacker.FactionId, defender.FactionId));
        Assert.True(universe.FactionRegistry.IsHostile(defender.FactionId, attacker.FactionId));
    }

    [Fact]
    public void PiratesFoundedInPlay_AreHostileToThePlayer_OthersAreNot()
    {
        var universe = NewUniverse();
        for (int i = 0; i < 400; i++)
            universe.EventController.CoreSystemSpawn(AddNode(universe, $"far_{i}"));

        var founded = universe.Factions.Where(f => f.FactionId is not (Faction.ImperiumId or Faction.PlayerId)).ToList();
        Assert.Contains(founded, faction => faction.Theme == FactionTheme.Pirate);
        Assert.Contains(founded, faction => faction.Theme != FactionTheme.Pirate);
        Assert.All(founded, faction => Assert.Equal(faction.Theme == FactionTheme.Pirate, faction.HostileFactionIds.Contains(Faction.PlayerId)));
    }
}
