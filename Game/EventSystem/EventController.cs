using Strange_Universe.Game.Entities;
using System;
using System.Linq;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.NavSystem;

namespace Strange_Universe.Game.EventSystem;

/// <summary>
/// Makes things happen in the universe. There is one per universe (<see cref="Universe.EventController"/>); each public method runs a whole event and
/// does its own randomising: <see cref="ShipSpawnEvent"/> when a system is entered, <see cref="RandomSystemEvent"/> now and then while in it and
/// <see cref="StarSystemSpawnEvent"/> when a star system is created. Every roll is truly random: one generator, not seeded, so no two sessions play out alike.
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
    private readonly Random _random = new();

    public EventController(Universe universe) => _universe = universe;

    /// <summary>Spawns the ships of a system the player has just entered: an NPC test, a defended system or a scouted one.</summary>
    public void ShipSpawnEvent(StarSystem system)
    {
        // The NPC test event comes first, so it takes its share of the rolls before the others. In test mode that
        // share is everything: every system spawn is the test event.
        double npcTestProbability = _universe.Settings.TestMode ? 100 : NpcTestProbability;
        int roll = (int)(_random.NextDouble() * 100);
        if (roll < npcTestProbability)
        {
            SpawnNpcTest(system);
        }
        else if (roll < DefendedProbability)
        {
            _universe.Post($"A Defended System has been discovered! {roll}/{DefendedProbability}");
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

    /// <summary>
    /// Rolls for a random event in <paramref name="system"/> (a merchant arriving). The chance grows with <paramref name="secondsSinceLastEvent"/>; the
    /// caller keeps that time, calls this once a second and resets it when this returns true.
    /// </summary>
    public bool RandomSystemEvent(StarSystem system, float secondsSinceLastEvent)
    {
        if (_random.NextDouble() >= RandomEventChance(secondsSinceLastEvent))
            return false;

        SpawnMerchant(system);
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
        var registry = _universe.FactionRegistry;
        var neighbourOwners = node.SystemConnectionIds.Select(registry.OwnerOf).Where(faction => faction != null).ToList();
        if (neighbourOwners.Count == 0) return;

        var faction = neighbourOwners[_random.Next(neighbourOwners.Count)];
        if (_random.NextDouble() < FactionGrowthChanceFor(faction.OwnedSystemIds.Count))
            registry.Claim(faction, node.SystemId);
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

    /// <summary>A guard orbiting every planet, and five patrols.</summary>
    private void SpawnDefended(StarSystem system)
    {
        foreach (var planet in system.Planets)
        {
            var guard = new Nonplayer(npcId: $"Npc_defender_{system.Npcs.Count + 1}", shipType: new Frigate(), jumpSpawn: false, npcName: "Defending Frigate");
            guard.EnqueueNavTask(new GuardTask(guard, planet.Position, planet.Radius * 2));
            system.AddNpc(guard);
        }
        for (int i = 0; i < 5; i++)
            SpawnPatrol(system);
    }

    /// <summary>An interceptor arriving by jump that patrols three to five random points outside the asteroid belt.</summary>
    private void SpawnPatrol(StarSystem system)
    {
        var npc = new Nonplayer(npcId: $"Npc_patroler_{system.Npcs.Count + 1}", shipType: new Interceptor(), jumpSpawn: true, npcName: "Patrolling Interceptor");
        var patrolPoints = Enumerable.Range(0, _random.Next(3, 6)).Select(_ => system.Spatial.GetRandomSafeLocationOutsideAsteroidBelt(_random)).ToList();
        npc.EnqueueNavTask(new PatrolTask(npc, patrolPoints));
        system.AddNpc(npc);
    }

    /// <summary>A merchant that arrives, docks at a planet and leaves again. Does nothing in a system with no planets.</summary>
    private void SpawnMerchant(StarSystem system)
    {
        if (system.Planets.Count == 0) return;

        ShipStats cargoShip = _random.Next(3) switch { 0 => new Hauler(), 1 => new Courier(), _ => new Freighter() };
        var merchant = new Nonplayer(npcId: $"Npc_merchant_{system.Npcs.Count + 1}", shipType: cargoShip, jumpSpawn: true, npcName: $"Merchant {cargoShip.ShipTypeName}");
        merchant.EnqueueNavTask(new DockTask(merchant, system.Planets[_random.Next(system.Planets.Count)].Position));
        merchant.EnqueueNavTask(new JumpTask(merchant));
        system.AddNpc(merchant);
        _universe.Post("A merchant ship has arrived in the system. It is looking for a place to dock and trade.");
    }
}
