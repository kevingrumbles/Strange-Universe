using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.NavSystem;
using Strange_Universe.Game.Systems;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>
/// Factions keep a list of the factions (and the player) they are hostile to, and their ships treat the ships of those as enemies: a ship that seeks hostiles out
/// (an aggressive task) goes after them wherever they are, any other only fights one that is close, as when it is shot at.
/// </summary>
public class FactionHostilityTests
{
    private const string Ours = Faction.ImperiumId;
    private const string Theirs = "2";

    /// <summary>A sim whose ship serves the Imperium, with a second faction that the Imperium is hostile to, and one of its ships <paramref name="enemyDistance"/> away.</summary>
    private static (NavSim sim, Nonplayer enemy) Setup(float enemyDistance)
    {
        var sim = new NavSim();
        var registry = sim.Universe.FactionRegistry;
        var theirs = new Faction { FactionId = Theirs, Name = "Them" };
        registry.AddFaction(theirs);
        registry.MakeHostile(sim.Universe.Factions[0], Theirs);

        sim.Ship.Navigator.Clear();
        sim.Ship.FactionId = Ours;
        sim.Place(new Vector2(3000, 3000));

        var enemy = new Nonplayer("enemy") { FactionId = Theirs };
        enemy.Navigator.Clear();
        sim.System.AddNpc(enemy);
        enemy.Position = sim.Ship.Position + new Vector2(enemyDistance, 0);
        enemy.Velocity = Vector2.Zero;
        return (sim, enemy);
    }

    private static void StartPatrol(NavSim sim)
    {
        sim.Start(new PatrolTask(sim.Ship, new List<Vector2> { new(3000, 3000), new(3000, 3500) }));
        sim.Ship.Navigator.Update(NavSim.Dt); // starts it
    }

    // -- The list -----------------------------------------------------------

    [Fact]
    public void Hostility_GoesBothWays_NeverToItself_AndCanBeEnded()
    {
        var universe = new Universe("Test");
        universe.Generate(null);
        var registry = universe.FactionRegistry;
        var a = universe.Factions[0];
        var b = new Faction { FactionId = "b", Name = "B" };
        registry.AddFaction(b);

        Assert.True(registry.MakeHostile(a, "b"));
        Assert.False(registry.MakeHostile(a, "b")); // nothing new
        Assert.False(registry.MakeHostile(b, a.FactionId)); // already so, from the other side
        Assert.True(registry.IsHostile(a.FactionId, "b"));
        Assert.True(registry.IsHostile("b", a.FactionId));
        Assert.DoesNotContain(a.FactionId, b.HostileFactionIds); // listed on one side only
        Assert.False(registry.MakeHostile(a, a.FactionId));
        Assert.False(registry.IsHostile(a.FactionId, a.FactionId));

        registry.MakePeace(a, "b");
        Assert.False(registry.IsHostile(a.FactionId, "b"));
        Assert.False(registry.IsHostile("b", a.FactionId));
        Assert.True(registry.MakeHostile(a, Faction.PlayerId)); // the player can be on the list
        Assert.True(registry.IsHostile(a.FactionId, Faction.PlayerId));
        Assert.True(registry.IsHostile(Faction.PlayerId, a.FactionId));
    }

    [Fact]
    public void TheList_SurvivesASaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"su-hostile-{System.Guid.NewGuid():N}.json");
        try
        {
            var universe = new Universe("Test");
            universe.Generate(null);
            universe.FactionRegistry.MakeHostile(universe.Factions[0], Faction.PlayerId);
            universe.FactionRegistry.MakeHostile(universe.Factions[0], "elsewhere");
            new FileSaveService(path).Save(universe);

            var loaded = new FileSaveService(path).LoadAll().Single();

            Assert.Equal(new[] { Faction.PlayerId, "elsewhere" }.OrderBy(id => id), loaded.Factions[0].HostileFactionIds.OrderBy(id => id));
        }
        finally { File.Delete(path); }
    }

    // -- Who is an enemy ----------------------------------------------------

    [Fact]
    public void AShip_IsAnEnemyOf_ShipsOfAFactionItsOwnIsHostileTo_AndOnlyThat()
    {
        var (sim, enemy) = Setup(1000);
        using var _ = sim;
        var player = sim.Universe.Player;

        Assert.True(sim.Ship.IsEnemyOf(enemy));
        Assert.True(enemy.IsEnemyOf(sim.Ship)); // both ways
        Assert.False(sim.Ship.IsEnemyOf(player)); // the player is not on the list
        Assert.False(sim.Ship.IsEnemyOf(null));

        sim.Universe.FactionRegistry.MakeHostile(sim.Universe.Factions[0], Faction.PlayerId);
        Assert.True(sim.Ship.IsEnemyOf(player));
        Assert.True(player.IsEnemyOf(sim.Ship));

        var unaffiliated = new Nonplayer("free");
        sim.System.AddNpc(unaffiliated);
        Assert.False(sim.Ship.IsEnemyOf(unaffiliated));
        Assert.False(unaffiliated.IsEnemyOf(enemy));
    }

    [Fact]
    public void AnEnemyOfThePlayer_ShowsRedOnTheMinimap()
    {
        var (sim, _) = Setup(1000);
        using var _ = sim;
        var player = sim.Universe.Player;
        Assert.NotEqual(SpriteRenderer.HostileShipColor, SpriteRenderer.NpcMinimapColor(sim.Ship, player));

        sim.Universe.FactionRegistry.MakeHostile(sim.Universe.Factions[0], Faction.PlayerId);

        Assert.Equal(SpriteRenderer.HostileShipColor, SpriteRenderer.NpcMinimapColor(sim.Ship, player));
    }

    // -- What a ship does ---------------------------------------------------

    [Fact]
    public void ASeekingShip_GoesAfterAnEnemy_NoMatterHowFarAway()
    {
        var (sim, enemy) = Setup(enemyDistance: 8000); // far outside weapon range
        using var _ = sim;
        StartPatrol(sim); // a patrol is aggressive

        sim.Run(2f);

        var alert = Assert.IsType<AlertTask>(sim.Ship.Navigator.ActiveTask);
        Assert.Same(enemy, alert.Target);
        Assert.Equal(TaskDisposition.Aggressive, alert.Response);
    }

    [Fact]
    public void AnEnemyShip_IsTreatedExactlyAsOneThatShotTheShip()
    {
        var (sim, enemy) = Setup(enemyDistance: 8000);
        using var _ = sim;
        sim.Ship.EnqueueNavTask(new DockTask(sim.Ship, new Vector2(3000, 3100))); // defensive
        sim.Ship.Navigator.Update(NavSim.Dt);
        Assert.False(sim.Ship.IsHostileTo(enemy));

        sim.Run(1f);

        Assert.True(sim.Ship.IsHostileTo(enemy)); // flagged hostile, as when it is shot at
        var alert = Assert.IsType<AlertTask>(sim.Ship.Navigator.ActiveTask);
        Assert.Same(enemy, alert.Target);
        Assert.Equal(AlertTask.Phase.Flee, alert.CurrentPhase); // out of range, so a defensive ship flees

        enemy.Position = sim.Ship.Position + new Vector2(sim.Ship.WeaponRange * 0.5f, 0);
        sim.Run(1f);
        Assert.Equal(AlertTask.Phase.Engage, Assert.IsType<AlertTask>(sim.Ship.Navigator.ActiveTask).CurrentPhase);
    }

    [Fact]
    public void AShipOfNoFaction_AndAnAlliedShip_LeaveEveryoneAlone()
    {
        var (sim, enemy) = Setup(enemyDistance: 500);
        using var _ = sim;
        StartPatrol(sim);

        sim.Ship.FactionId = null;
        sim.Run(2f);
        Assert.False(sim.Ship.Navigator.IsAlerting);

        sim.Ship.FactionId = Ours;
        enemy.FactionId = Ours; // the same faction
        sim.Run(2f);
        Assert.False(sim.Ship.Navigator.IsAlerting);
    }

    [Fact]
    public void ShipsOfHostileFactions_FightEachOther()
    {
        var (sim, enemy) = Setup(enemyDistance: 900);
        using var _ = sim;
        TestGearArm(enemy);
        StartPatrol(sim);
        int hull = enemy.CurrentHullStrength ?? int.MaxValue;
        int ourHull = sim.Ship.CurrentHullStrength ?? int.MaxValue;
        bool Fought() => sim.Ship.IsDestroyed || enemy.IsDestroyed || (enemy.CurrentHullStrength ?? 0) < hull || (sim.Ship.CurrentHullStrength ?? 0) < ourHull;

        sim.RunSystem(20f, Fought);

        Assert.True(sim.Ship.IsHostileTo(enemy) && enemy.IsHostileTo(sim.Ship), "both sides count the other as a foe");
        Assert.True(Fought(), "the ships did not fight");
    }

    [Fact]
    public void EveryUniverse_HasAPlayerFaction_ThatOwnsNothing_AndStartsOutAtPeaceWithTheImperium()
    {
        var universe = new Universe("Test");
        universe.Generate(null);
        var registry = universe.FactionRegistry;
        var players = registry.Find(Faction.PlayerId);

        Assert.NotNull(players);
        Assert.Empty(registry.SystemsOf(players));
        Assert.False(registry.IsHostile(Faction.ImperiumId, Faction.PlayerId));
    }
    [Fact]
    public void APlayerInSeveralFactions_IsAnEnemyToThoseHostileToAnyOfThem()
    {
        var (sim, enemy) = Setup(1000); // the Imperium is hostile to "Them"; the player starts out only a Player
        using var _ = sim;
        var player = sim.Universe.Player;
        Assert.False(enemy.IsEnemyOf(player));

        player.FactionIds.Add(Ours); // joins the Imperium too

        Assert.True(enemy.IsEnemyOf(player));
        Assert.True(player.IsEnemyOf(enemy));
        Assert.Contains(Faction.PlayerId, player.FactionIds);
    }

    private static void TestGearArm(Nonplayer ship) => TestGear.Arm(ship, TestGear.Gun());
}
