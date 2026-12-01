using Strange_Universe.Game.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.Helpers;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.NavSystem;

namespace Strange_Universe.Game.EventSystem;

/// <summary>
/// Makes things happen in the universe. There is one per universe (<see cref="Universe.EventController"/>); each public method runs a whole event and
/// does its own randomising: <see cref="ShipSpawnEvent"/> when a system is entered, <see cref="RandomSystemEvent"/> now and then while in it and
/// <see cref="StarSystemSpawnEvent"/> when a star system is created. Every roll is truly random: one generator, not seeded, so no two sessions play out alike.
/// </summary>
public partial class EventController
{
    // The chance, in percent, of each ship spawn. They are tried in order and each takes its share of the roll (0-99): the first one whose
    // number is above the roll happens, so a later chance is a cumulative one (scouted: 100 means "everything the earlier ones did not take").
    private const double NpcTestProbability = 0;      // normally never; always in test mode (GameSettings.TestMode)
    private static double DefendedProbabilityFor(SystemControl control) => control switch
    {
        SystemControl.Secure => 45,      // a held system is guarded
        SystemControl.Unclaimed => 10,   // nobody guards it
        SystemControl.Pressured => 35,
        SystemControl.Contested => 25,
        _ => 15,                         // about to fall: the guard has been spent
    };
    private const double ScoutedProbability = 100;

    /// <summary>The share of the ships in a system held by a faction that are not of it (independents passing through).</summary>
    public const double UnaffiliatedShare = 0.1;

    /// <summary>The chance of a random system event, added for every second since the last one. It is rolled once a second, so an event comes about a minute after the last.</summary>
    public const double RandomEventChancePerSecond = 0.0005;

    /// <summary>The chance a new system joins a neighbouring faction: this much for a faction of no systems, falling as <see cref="FactionGrowthScale"/> systems are owned.</summary>
    public const double FactionGrowthChance = 0.9;
    public const double FactionGrowthScale = 40;

    private readonly Universe _universe;
    private readonly Random _random = new();

    public EventController(Universe universe)
    {
        _universe = universe;
        _systemSpawns = new[]
        {
            new SystemSpawn(SystemType.Standard, 70),
            new SystemSpawn(SystemType.Core, 10, IsNearSol),
            new SystemSpawn(SystemType.Empty, 2, IsNearSol),    // where it could be a core system, empty is rare
            new SystemSpawn(SystemType.Empty, 20, node => !IsNearSol(node)),
        };
    }

    /// <summary>Whether <paramref name="node"/> is within <see cref="CoreMaxJumpsFromSol"/> jumps of Sol.</summary>
    private bool IsNearSol(StarSystemNode node)
    {
        var sol = _universe.StarSystemNodes.FirstOrDefault(n => n.IsHome);
        return sol != null && _universe.Galaxy.JumpsToNearest(node, other => other == sol, CoreMaxJumpsFromSol) != null;
    }

    /// <summary>Spawns the ships of a system the player has just entered: an NPC test, a defended system or a scouted one.</summary>
    public void ShipSpawnEvent(StarSystem system)
    {
        // The NPC test event comes first, so it takes its share of the rolls before the others. In test mode that
        // share is everything: every system spawn is the test event.
        double npcTestProbability = _universe.Settings.TestMode ? 100 : NpcTestProbability;
        int roll = (int)(_random.NextDouble() * 100);
        double defendedProbability = DefendedProbabilityFor(system.Node.Control);
        if (roll < npcTestProbability)
        {
            SpawnNpcTest(system);
        }
        else if (roll < defendedProbability)
        {
            _universe.Post($"A Defended System has been discovered! {roll}/{defendedProbability}");
            SpawnDefended(system);
        }
        else if (roll < ScoutedProbability)
        {
            _universe.Post($"A Scouted System has been discovered! {roll}/{ScoutedProbability}");
            SpawnPatrol(system);
        }
    }

    /// <summary>The chance of a random system event <paramref name="secondsSinceLastEvent"/> seconds after the last one: it grows until the event happens.</summary>
    public static double RandomEventChance(float secondsSinceLastEvent) => Math.Clamp(secondsSinceLastEvent * RandomEventChancePerSecond, 0, 1);

    /// <summary>What can happen in a system now and then: a merchant arrives, a neighbouring faction scouts an unclaimed system, or a highly aggressive faction raids.</summary>
    private enum SystemEvent { Merchant, Scout, Raid }

    /// <summary>
    /// Rolls for a random event in <paramref name="system"/> (a merchant arriving, a scout of a neighbouring faction or a raiding party). The chance grows with
    /// <paramref name="secondsSinceLastEvent"/>; the caller keeps that time, calls this once a second and resets it when this returns true.
    /// </summary>
    public bool RandomSystemEvent(StarSystem system, float secondsSinceLastEvent)
    {
        if (_random.NextDouble() >= RandomEventChance(secondsSinceLastEvent))
            return false;

        var options = new List<(SystemEvent, double)>();
        if (system.Planets.Count > 0) options.Add((SystemEvent.Merchant, 3));
        if (CanBeScouted(system.Node)) options.Add((SystemEvent.Scout, 2));
        var raider = RaidingFaction(system.Node);
        if (raider != null) options.Add((SystemEvent.Raid, raider.Aggression - RaidMinAggression + 1));

        if (options.Count == 0)
            return true;

        switch (Pick(options))
        {
            case SystemEvent.Merchant: SpawnMerchant(system); break;
            case SystemEvent.Scout: SpawnScout(system); break;
            case SystemEvent.Raid: SpawnRaid(system, raider); break;
        }
        return true;
    }

    /// <summary>A faction needs at least this aggression to raid; the more aggressive it is, the likelier a raid.</summary>
    public const int RaidMinAggression = 2;

    /// <summary>A highly aggressive faction that owns a system next to <paramref name="node"/>, which may send a raiding party into it. Raiders never come to the faction's own systems: only to unclaimed ones or another faction's. If several qualify, either.</summary>
    private Faction RaidingFaction(StarSystemNode node) =>
        NeighbourOwners(node).Where(faction => faction.Aggression >= RaidMinAggression && faction.FactionId != node.FactionId).Distinct().ToList() is { Count: > 0 } candidates
            ? candidates[_random.Next(candidates.Count)] : null;

    /// <summary>An unclaimed system with a faction next to it, which that faction may send a scout to.</summary>
    private bool CanBeScouted(StarSystemNode node) => node.FactionId == null && NeighbourOwners(node).Count > 0;

    /// <summary>
    /// Whose a new ship in <paramref name="node"/> is (null for no faction). In a system being fought over it is the challenger's with a chance that grows with
    /// the stage of the challenge, the incumbent's otherwise. The incumbent's ships are mostly its own, with <see cref="UnaffiliatedShare"/> of them unaffiliated;
    /// a system that is unclaimed, or only being expanded into, has no incumbent, so those are unaffiliated.
    /// </summary>
    private string FactionFor(StarSystemNode node)
    {
        if (node.ChallengerId != null && _random.NextDouble() < (double)node.ChallengeStage / (FactionRegistry.MaxChallengeStage + 1))
            return node.ChallengerId;
        return node.FactionId != null && _random.NextDouble() >= UnaffiliatedShare ? node.FactionId : null;
    }

    // -- Star system spawns -----------------------------------------------------------
    // StarSystemSpawnEvent rolls what kind of system a new one is: each kind has a weight (so some are more common) and may have a qualifier, a condition
    // the new system must meet for that kind to be possible at all. Each kind has its own method. A kind that can be claimed rolls a sub event
    // (DecideAllegiance) for who it belongs to, with chances of its own. To add a kind: a SystemType value, a row in SystemSpawns, a method and a case below.

    /// <summary>One kind of new system: how common it is (a weight, not a percentage) and, if it has one, the condition the new system must meet for it to be possible.</summary>
    private readonly record struct SystemSpawn(SystemType Type, double Weight, Func<StarSystemNode, bool> Qualifier = null);

    /// <summary>A core system must be this near Sol, in jumps.</summary>
    public const int CoreMaxJumpsFromSol = 10;

    private readonly SystemSpawn[] _systemSpawns;

    /// <summary>What can become of a new system's allegiance.</summary>
    private enum Allegiance { JoinNeighbour, Unclaimed, NewFaction }

    /// <summary>How common each theme is among the factions that appear (weights, not percentages).</summary>
    private static readonly (FactionTheme Theme, double Weight)[] FactionThemes =
    {
        (FactionTheme.Human, 40), (FactionTheme.Corporate, 20), (FactionTheme.Republic, 15), (FactionTheme.Pirate, 10), (FactionTheme.Ancient, 8), (FactionTheme.Alien, 7),
    };

    /// <summary>
    /// How much a faction with no home yet weighs "no home yet" against its candidates when it picks one (see <see cref="SettleFactionHome"/>): the more
    /// depth its zone has, the likelier it settles.
    /// </summary>
    public const double HomeWaitWeight = 3;

    /// <summary>The chance a new system joins a faction that already owns <paramref name="factionSize"/> systems, <paramref name="baseChance"/> for a faction of none.</summary>
    public static double FactionGrowthChanceFor(int factionSize, double baseChance = FactionGrowthChance) => baseChance * FactionGrowthScale / (FactionGrowthScale + factionSize);

    /// <summary>
    /// Decides what a newly created star system is, and what becomes of its allegiance. Called once for each system created, after it is connected.
    /// Whatever its kind, a system next to a faction that has no home yet joins that faction, so such a faction keeps growing until it can settle.
    /// </summary>
    public void StarSystemSpawnEvent(StarSystemNode node)
    {
        var options = _systemSpawns.Where(spawn => spawn.Qualifier == null || spawn.Qualifier(node)).Select(spawn => (spawn.Type, spawn.Weight));
        switch (Pick(options))
        {
            case SystemType.Core: CoreSystemSpawn(node); break;
            case SystemType.Empty: EmptySystemSpawn(node); break;
            default: StandardSystemSpawn(node); break;
        }
    }

    /// <summary>An ordinary system. Usually joins a neighbouring faction, rarely founds one.</summary>
    public void StandardSystemSpawn(StarSystemNode node)
    {
        node.SystemType = SystemType.Standard;
        DecideAllegiance(node, joinChance: FactionGrowthChance, newFactionChance: 0.03);
    }

    /// <summary>A rich, well connected system (see <see cref="StarSystemGenerator"/>). Almost always claimed, and the likeliest place for a new faction to begin.</summary>
    public void CoreSystemSpawn(StarSystemNode node)
    {
        node.SystemType = SystemType.Core;
        DecideAllegiance(node, joinChance: 0.98, newFactionChance: 0.25);
    }

    /// <summary>A system with no planets. It is claimed only by a faction that has no home yet and needs to grow.</summary>
    public void EmptySystemSpawn(StarSystemNode node)
    {
        node.SystemType = SystemType.Empty;
        JoinHomelessNeighbour(node);
    }

    /// <summary>
    /// The sub event of a claimable system. A faction with no home yet next to it takes it. Otherwise, next to a faction (one of its neighbours' owners is
    /// picked at random, so a faction with more neighbours is more likely) the system joins it or stays unclaimed, the chance of joining falling as that
    /// faction grows (<see cref="FactionGrowthChanceFor"/>). With no owned neighbour it may instead found a faction of its own.
    /// </summary>
    private void DecideAllegiance(StarSystemNode node, double joinChance, double newFactionChance)
    {
        if (JoinHomelessNeighbour(node))
            return;

        var neighbourOwners = NeighbourOwners(node);
        var neighbour = neighbourOwners.Count > 0 ? neighbourOwners[_random.Next(neighbourOwners.Count)] : null;

        double join = neighbour == null ? 0 : FactionGrowthChanceFor(_universe.FactionRegistry.SystemsOf(neighbour).Count, joinChance);
        double found = neighbour == null ? newFactionChance : 0;

        switch (Pick(new[] { (Allegiance.JoinNeighbour, join), (Allegiance.NewFaction, found), (Allegiance.Unclaimed, 1 - join - found) }))
        {
            case Allegiance.JoinNeighbour: Claim(neighbour, node); break;
            case Allegiance.NewFaction: FoundFaction(node); break;
        }
    }

    private List<Faction> NeighbourOwners(StarSystemNode node) =>
        node.SystemConnectionIds.Select(_universe.FactionRegistry.OwnerOf).Where(faction => faction != null).ToList();

    /// <summary>Gives <paramref name="node"/> to a neighbouring faction that has no home yet, if there is one. True when it did.</summary>
    private bool JoinHomelessNeighbour(StarSystemNode node)
    {
        var homeless = NeighbourOwners(node).Where(faction => faction.HomeSystemId == null).Distinct().ToList();
        if (homeless.Count == 0)
            return false;

        Claim(homeless[_random.Next(homeless.Count)], node);
        return true;
    }

    /// <summary>Gives <paramref name="node"/> to <paramref name="faction"/>; a faction with no home yet then gets a chance to settle one.</summary>
    private void Claim(Faction faction, StarSystemNode node)
    {
        _universe.FactionRegistry.Claim(faction, node.SystemId);
        _universe.Log($"{node.Name} has joined {faction.Name}.");
        SettleFactionHome(faction);
    }

    /// <summary>Makes a new faction with <paramref name="node"/> as its first system. It has no home yet: that is settled as it grows.</summary>
    private void FoundFaction(StarSystemNode node)
    {
        var theme = Pick(FactionThemes);
        var (minAggression, maxAggression) = Faction.AggressionRange(theme);
        var faction = new Faction
        {
            FactionId = _universe.FactionRegistry.NextFactionId(),
            Theme = theme,
            Aggression = _random.Next(minAggression, maxAggression + 1),
            Name = NameGenerator.GenerateFactionName(theme, random: _random),
            MapColor = FactionColors.Next(_universe.Factions.Select(other => other.MapColor), _random),
            HostileFactionIds = theme == FactionTheme.Pirate ? new HashSet<string> { Faction.PlayerId } : new(), // pirates prey on players
        };
        _universe.FactionRegistry.AddFaction(faction);
        _universe.FactionRegistry.Claim(faction, node.SystemId);
        _universe.Log($"{faction.Name} has been founded at {node.Name}.");
    }

    /// <summary>
    /// Gives a faction with no home one, perhaps. Its home should be towards the middle of its zone, not on the edge, so each system it owns that has a planet
    /// is a candidate weighted by its depth: the jumps to the nearest edge (a system not its own, or one not explored yet, whose neighbours are not all
    /// known), less one, so a system on the edge has no chance. "No home yet" is another option, so a deeper zone is likelier to settle. Does nothing for
    /// a faction that has a home.
    /// </summary>
    public void SettleFactionHome(Faction faction)
    {
        if (faction.HomeSystemId != null)
            return;

        var galaxy = _universe.Galaxy;
        var registry = _universe.FactionRegistry;
        bool IsEdge(StarSystemNode other) => !other.Discovered || registry.OwnerOf(other.SystemId) != faction;

        var options = registry.SystemsOf(faction).Select(galaxy.FindById)
            .Where(node => node != null && node.SystemType != SystemType.Empty)
            .Select(node => (Home: node.SystemId, Weight: (double)Math.Max((galaxy.JumpsToNearest(node, IsEdge) ?? 10) - 1, 0)))
            .Append((Home: (string)null, Weight: HomeWaitWeight));

        faction.HomeSystemId = Pick(options);
    }

    /// <summary>One of <paramref name="options"/>, each as likely as its weight is large a share of all the weights.</summary>
    private T Pick<T>(IEnumerable<(T Item, double Weight)> options)
    {
        var list = options.ToList();
        double roll = _random.NextDouble() * list.Sum(option => option.Weight);
        foreach (var (item, weight) in list)
        {
            roll -= weight;
            if (roll < 0) return item;
        }
        return list.Last(option => option.Weight > 0).Item;
    }

    // -- The ships ------------------------------------------------------------------

    /// <summary>One of each kind of ship, each patrolling between all the planets, to try things on.</summary>
    private static void SpawnNpcTest(StarSystem system)
    {
        var patrolPoints = system.Planets.Select(planet => planet.Position).ToList();
        foreach (var shipType in ShipStats.BuiltIn())
        {
            var npc = new Nonplayer(npcId: $"Npc_test_{shipType.ShipTypeName}_{system.Npcs.Count + 1}", shipType: shipType, jumpSpawn: true, npcName: $"Testing {shipType.ShipTypeName}");
            npc.EnqueueNavTask(new PatrolTask(npc, patrolPoints));
            system.AddNpc(npc);
        }
    }

    /// <summary>A guard orbiting every planet, and five patrols. Each is of a faction as <see cref="FactionFor"/> decides.</summary>
    private void SpawnDefended(StarSystem system)
    {
        foreach (var planet in system.Planets)
        {
            var guard = new Nonplayer(npcId: $"Npc_defender_{system.Npcs.Count + 1}", shipType: new Frigate(), jumpSpawn: false, npcName: "Defending Frigate");
            guard.FactionId = FactionFor(system.Node);
            guard.EnqueueNavTask(new GuardTask(guard, planet.Position, planet.Radius * 2));
            system.AddNpc(guard);
        }
        for (int i = 0; i < 5; i++)
            SpawnPatrol(system);
    }

    /// <summary>An interceptor (of a faction as <see cref="FactionFor"/> decides) arriving by jump that patrols three to five random points outside the asteroid belt.</summary>
    private void SpawnPatrol(StarSystem system)
    {
        var npc = new Nonplayer(npcId: $"Npc_patroler_{system.Npcs.Count + 1}", shipType: new Interceptor(), jumpSpawn: true, npcName: "Patrolling Interceptor");
        npc.FactionId = FactionFor(system.Node);
        npc.EnqueueNavTask(RandomPatrol(system, npc));
        system.AddNpc(npc);
    }

    private PatrolTask RandomPatrol(StarSystem system, Nonplayer npc) =>
        new(npc, Enumerable.Range(0, _random.Next(3, 6)).Select(_ => system.Spatial.GetRandomSafeLocationOutsideAsteroidBelt(_random)).ToList());

    /// <summary>Two to four frigates of <paramref name="faction"/> arrive by jump and patrol, hostile to every ship in the system that is not of the faction.</summary>
    private void SpawnRaid(StarSystem system, Faction faction)
    {
        for (int i = _random.Next(2, 5); i > 0; i--)
        {
            var raider = new Nonplayer(npcId: $"Npc_raider_{system.Npcs.Count + 1}", shipType: new Frigate(), jumpSpawn: true, npcName: "Raiding Frigate") { FactionId = faction.FactionId, IsRaider = true };
            raider.EnqueueNavTask(RandomPatrol(system, raider));
            system.AddNpc(raider);
        }
        _universe.Post($"A raiding party of {faction.Name} has arrived in the system!");
    }

    /// <summary>A merchant that arrives, docks at a planet and leaves again. Does nothing in a system with no planets.</summary>
    private void SpawnMerchant(StarSystem system)
    {
        if (system.Planets.Count == 0) return;

        ShipStats cargoShip = _random.Next(3) switch { 0 => new Hauler(), 1 => new Courier(), _ => new Freighter() };
        var merchant = new Nonplayer(npcId: $"Npc_merchant_{system.Npcs.Count + 1}", shipType: cargoShip, jumpSpawn: true, npcName: $"Merchant {cargoShip.ShipTypeName}");
        merchant.FactionId = FactionFor(system.Node);
        merchant.EnqueueNavTask(new DockTask(merchant, system.Planets[_random.Next(system.Planets.Count)].Position));
        merchant.EnqueueNavTask(new JumpTask(merchant));
        system.AddNpc(merchant);
        _universe.Post("A merchant ship has arrived in the system. It is looking for a place to dock and trade.");
    }

    /// <summary>A courier of a faction next to the unclaimed system arrives, looks over a planet (if there is one) and leaves again.</summary>
    private void SpawnScout(StarSystem system)
    {
        var neighbours = NeighbourOwners(system.Node);
        var faction = neighbours[_random.Next(neighbours.Count)];
        var scout = new Nonplayer(npcId: $"Npc_scout_{system.Npcs.Count + 1}", shipType: new Courier(), jumpSpawn: true, npcName: "Scouting Courier") { FactionId = faction.FactionId };
        if (system.Planets.Count > 0)
            scout.EnqueueNavTask(new DockTask(scout, system.Planets[_random.Next(system.Planets.Count)].Position));
        scout.EnqueueNavTask(new JumpTask(scout));
        system.AddNpc(scout);
        _universe.Post($"A scout of {faction.Name} has arrived in the system.");
    }
}
