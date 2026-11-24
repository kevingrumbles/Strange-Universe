using Strange_Universe.Game.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.NavSystem;

namespace Strange_Universe.Game.EventSystem;

/// <summary>
/// Makes things happen in the universe. There is one per universe (<see cref="Universe.EventController"/>); each public method runs a whole event and
/// does its own randomising: <see cref="ShipSpawnEvent"/> when a system is entered, <see cref="RandomSystemEvent"/> now and then while in it and
/// <see cref="StarSystemSpawnEvent"/> when a star system is created. Every roll comes from a generator seeded by the system or node, so the same system
/// or node always plays out the same way. Each event gets its own generator drawn from that stream, which it passes on to the world for anything random.
/// </summary>
public class EventController
{
    // The chance, in percent, of each ship spawn. They are tried in order and each takes its share of the roll (0-99): the first one whose
    // number is above the roll happens, so a later chance is a cumulative one (scouted: 100 means "everything the earlier ones did not take").
    private const double NpcTestProbability = 0;      // normally never; always in test mode (GameSettings.TestMode)
    private const double DefendedProbability = 30;
    private const double ScoutedProbability = 100;

    /// <summary>The chance of a random system event, added for every second since the last one. It is rolled once a second, so an event comes about a minute after the last.</summary>
    public const double RandomEventChancePerSecond = 0.0005;

    /// <summary>The chance a new system joins a neighbouring faction: this much for a faction of no systems, falling as <see cref="FactionGrowthScale"/> systems are owned.</summary>
    public const double FactionGrowthChance = 0.8;
    public const double FactionGrowthScale = 10;

    private readonly Universe _universe;
    private readonly Dictionary<string, Random> _systemRandoms = new();

    public EventController(Universe universe)
    {
        _universe = universe ?? throw new ArgumentNullException(nameof(universe));
    }

    /// <summary>The generator for events in <paramref name="system"/>, seeded by the system.</summary>
    private Random RandomFor(StarSystem system)
    {
        if (!_systemRandoms.TryGetValue(system.SystemId, out var random))
            _systemRandoms[system.SystemId] = random = NewSystemRandom(system);
        return random;
    }

    private static Random NewSystemRandom(StarSystem system) => new(ProceduralHelpers.SeedHash($"{system.SystemId}:Events"));

    /// <summary>A generator for the next event in <paramref name="system"/>, drawn from the system's own seeded stream.</summary>
    private Random NextEventRandom(StarSystem system) => new(RandomFor(system).Next());

    /// <summary>Share of ship spawns (percent) taken by the NPC test event: always 100 in test mode, otherwise <c>NpcTestProbability</c> (0).</summary>
    private double CurrentNpcTestProbability => _universe.Settings.TestMode ? 100 : NpcTestProbability;

    /// <summary>
    /// Spawns the ships of a system the player has just entered: an NPC test, a defended system or a scouted one. Restarts the system's random stream,
    /// so a system always plays out the same way each time it is entered.
    /// </summary>
    public void ShipSpawnEvent(StarSystem system)
    {
        ArgumentNullException.ThrowIfNull(system);
        _systemRandoms[system.SystemId] = NewSystemRandom(system);

        // The NPC test event comes first, so it takes its share of the rolls before the others. In test mode that
        // share is everything: every system spawn is the test event.
        int roll = (int)(RandomFor(system).NextDouble() * 100);
        if (roll < CurrentNpcTestProbability)
        {
            SpawnNpcTest(system);
        }
        else if (roll < DefendedProbability)
        {
            _universe.Post($"A Defended System has been discovered! {roll}/{DefendedProbability}");
            SpawnDefended(system, NextEventRandom(system));
        }
        else if (roll < ScoutedProbability)
        {
            _universe.Post($"A Scouted System has been discovered! {roll}/{ScoutedProbability}");
            SpawnScouted(system, NextEventRandom(system));
        }
    }

    /// <summary>The chance of a random system event <paramref name="secondsSinceLastEvent"/> seconds after the last one: it grows until the event happens.</summary>
    public static double RandomEventChance(float secondsSinceLastEvent) => Math.Clamp(secondsSinceLastEvent * RandomEventChancePerSecond, 0, 1);

    /// <summary>
    /// Rolls for a random event in <paramref name="system"/> (a merchant arriving). The chance grows with <paramref name="secondsSinceLastEvent"/>; the
    /// caller keeps that time, calls this once a second and resets it when this returns true.
    /// </summary>
    public bool RandomSystemEvent(StarSystem system, float secondsSinceLastEvent)
    {
        ArgumentNullException.ThrowIfNull(system);
        if (RandomFor(system).NextDouble() >= RandomEventChance(secondsSinceLastEvent))
            return false;

        MerchantMission(system, NextEventRandom(system));
        return true;
    }

    /// <summary>The chance a new system joins a faction that already owns <paramref name="factionSize"/> systems.</summary>
    public static double FactionGrowthChanceFor(int factionSize) => FactionGrowthChance * FactionGrowthScale / (FactionGrowthScale + factionSize);

    /// <summary>
    /// Decides what a newly created star system is. It may join one of the factions that own its connected systems (one is picked at random, so a faction with
    /// more neighbours is more likely), with a chance that falls as that faction grows; otherwise it stays independent.
    /// </summary>
    public void StarSystemSpawnEvent(StarSystemNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var registry = _universe.FactionRegistry;
        var neighbourOwners = node.SystemConnectionIds.Select(registry.OwnerOf).Where(faction => faction != null).ToList();
        if (neighbourOwners.Count == 0) return;

        var random = new Random(ProceduralHelpers.SeedHash($"{node.SystemId}:StarSystemSpawn"));
        var faction = neighbourOwners[random.Next(neighbourOwners.Count)];
        if (random.NextDouble() < FactionGrowthChanceFor(faction.OwnedSystemIds.Count))
            registry.Claim(faction, node.SystemId);
    }

    // -- The events -----------------------------------------------------------------

    /// <summary>One of each kind of ship, each patrolling between all the planets, to try things on.</summary>
    public static void SpawnNpcTest(StarSystem world)
    {
        var patrolPoints = world.Planets.Select(planet => planet.Position).ToList();
        foreach (var shipType in ShipStats.BuiltIn())
        {
            var npc = new Nonplayer(npcId: $"Npc_test_{shipType.ShipTypeName}_{world.Npcs.Count + 1}", shipType: shipType, jumpSpawn: true, npcName: $"Testing {shipType.ShipTypeName}");
            npc.EnqueueNavTask(new PatrolTask(npc, patrolPoints));
            world.AddNpc(npc);
        }
    }

    /// <summary>A guard orbiting every planet, and five patrols.</summary>
    public static void SpawnDefended(StarSystem world, Random random)
    {
        foreach (var planet in world.Planets)
        {
            var guard = new Nonplayer(npcId: $"Npc_defender_{world.Npcs.Count + 1}", shipType: new Frigate(), jumpSpawn: false, npcName: "Defending Frigate");
            guard.EnqueueNavTask(new GuardTask(guard, planet.Position, planet.Radius * 2));
            world.AddNpc(guard);
        }
        for (int i = 0; i < 5; i++)
            SpawnPatrol(world, random);
    }

    /// <summary>One patrol.</summary>
    public static void SpawnScouted(StarSystem world, Random random) => SpawnPatrol(world, random);

    /// <summary>A merchant that arrives, docks at a planet and leaves again. Does nothing in a system with no planets.</summary>
    public static void MerchantMission(StarSystem world, Random random)
    {
        if (world.Planets.Count == 0)
            return;

        ShipStats cargoShip = random.Next(3) switch { 0 => new Hauler(), 1 => new Courier(), _ => new Freighter() };
        var merchant = new Nonplayer(npcId: $"Npc_merchant_{world.Npcs.Count + 1}", shipType: cargoShip, jumpSpawn: true, npcName: $"Merchant {cargoShip.ShipTypeName}");
        merchant.EnqueueNavTask(new DockTask(merchant, world.Planets[random.Next(0, world.Planets.Count)].Position));
        merchant.EnqueueNavTask(new JumpTask(merchant));
        world.AddNpc(merchant);
        world.Universe.Post("A merchant ship has arrived in the system. It is looking for a place to dock and trade.");
    }

    /// <summary>An interceptor arriving by jump that patrols three to five random points outside the asteroid belt. The count is rolled once, before the points.</summary>
    private static void SpawnPatrol(StarSystem world, Random random)
    {
        var npc = new Nonplayer(npcId: $"Npc_patroler_{world.Npcs.Count + 1}", shipType: new Interceptor(), jumpSpawn: true, npcName: "Patrolling Interceptor");
        int pointCount = random.Next(3, 6);
        var patrolPoints = Enumerable.Range(0, pointCount).Select(_ => world.Spatial.GetRandomSafeLocationOutsideAsteroidBelt(random)).ToList();
        npc.EnqueueNavTask(new PatrolTask(npc, patrolPoints));
        world.AddNpc(npc);
    }
}
