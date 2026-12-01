using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.NavSystem;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>
/// An NPC that is shot at goes on alert: the shooter is flagged hostile, the task it was carrying out is stored,
/// and that task decides how it responds (aggressive: hunt and attack; defensive: fight only if close, otherwise leave).
/// </summary>
public class AlertTests
{
    /// <summary>A projectile that does no damage, so a test can trigger the alert without hurting the target.</summary>
    private static Projectile Shot(Ship owner, int damage = 0) => new() { Owner = owner, Damage = damage, Lifetime = 1f };

    private static (NavSim sim, Player attacker) Setup()
    {
        var sim = new NavSim();
        var attacker = sim.Universe.Player;
        attacker.Navigator.Clear(); // its opening spawn task would move it to the entry point
        attacker.CurrentHullStrength = 1000; // survives return fire
        attacker.CurrentShieldStrength = 0;
        attacker.Equipment.Clear(); // no generator, so the shield stays down instead of recharging
        return (sim, attacker);
    }

    private static AlertTask Alert(Ship ship) => ship.Navigator.ActiveTask as AlertTask;

    private static PatrolTask StartPatrol(NavSim sim)
    {
        var patrol = sim.Start(new PatrolTask(sim.Ship, new List<Vector2> { new(4000, 0), new(4000, 4000) }));
        sim.Ship.Navigator.Update(NavSim.Dt); // starts it
        return patrol;
    }

    // -- minimap color --------------------------------------------------------

    // -- trigger and bookkeeping --------------------------------------------

    [Fact]
    public void BeingShot_FlagsTheShooterHostile_AndStoresThePreviousTask()
    {
        var (sim, attacker) = Setup();
        using var _ = sim;
        var patrol = StartPatrol(sim);

        sim.Ship.ApplyDamage(Shot(attacker));

        Assert.True(sim.Ship.IsHostileTo(attacker));
        Assert.True(sim.Ship.Navigator.IsAlerting);
        Assert.Same(patrol, Alert(sim.Ship).Previous);
        Assert.Equal(TaskDisposition.Aggressive, Alert(sim.Ship).Response);
    }

    // -- ending and resuming ------------------------------------------------

    [Fact]
    public void WhenTheHostileIsGone_TheAlertEnds_AndThePreviousTaskResumesWhereItWas()
    {
        var (sim, attacker) = Setup();
        using var _ = sim;
        var patrol = StartPatrol(sim);
        sim.Run(5f);
        int waypoint = patrol.CurrentWaypointIndex;

        sim.Ship.ApplyDamage(Shot(attacker));
        attacker.CurrentHullStrength = 0; // the attacker is destroyed
        sim.Run(1f);

        Assert.False(sim.Ship.Navigator.IsAlerting);
        Assert.Same(patrol, sim.Ship.Navigator.ActiveTask);
        Assert.Equal(waypoint, patrol.CurrentWaypointIndex);
        Assert.False(sim.Ship.IsHostileTo(attacker)); // destroyed ships are forgotten
    }

    // -- aggressive response ------------------------------------------------

    [Fact]
    public void AggressiveTask_HuntsTheAttackerDownAndShootsIt()
    {
        var (sim, attacker) = Setup();
        using var _ = sim;
        attacker.Position = new Vector2(9000, 3000);
        attacker.Velocity = Vector2.Zero;
        sim.Place(new Vector2(4000, 0));
        StartPatrol(sim);
        int hullBefore = attacker.CurrentHullStrength.Value;

        sim.Ship.ApplyDamage(Shot(attacker));
        var phases = new HashSet<AlertTask.Phase>();
        sim.RunSystem(sim.TravelTime(6000f) + 30f, () => attacker.CurrentHullStrength < hullBefore, () =>
        {
            if (Alert(sim.Ship) is { } alert) phases.Add(alert.CurrentPhase);
        });

        Assert.True(attacker.CurrentHullStrength < hullBefore, "the aggressive NPC should have hit the attacker");
        Assert.Contains(AlertTask.Phase.Pursue, phases);   // it had to close the distance first
        Assert.DoesNotContain(AlertTask.Phase.Flee, phases);
    }

    // -- defensive response -------------------------------------------------

    [Fact]
    public void DefensiveTask_WithAHostileInRange_ShootsBack_InsteadOfFleeing()
    {
        var (sim, attacker) = Setup();
        using var _ = sim;
        var planet = sim.System.Planets[^1];
        sim.Place(planet.Position + new Vector2(2000, 0));
        attacker.Position = sim.Ship.Position + new Vector2(0, 700); // well inside weapon range
        attacker.Velocity = Vector2.Zero;
        sim.Start(new DockTask(sim.Ship, planet.Position, holdDuration: 600f));
        sim.Ship.Navigator.Update(NavSim.Dt);
        int hullBefore = attacker.CurrentHullStrength.Value;

        sim.Ship.ApplyDamage(Shot(attacker));
        var phases = new HashSet<AlertTask.Phase>();
        sim.RunSystem(60f, () => attacker.CurrentHullStrength < hullBefore, () =>
        {
            if (Alert(sim.Ship) is { } alert) phases.Add(alert.CurrentPhase);
        });

        Assert.True(attacker.CurrentHullStrength < hullBefore, "should have shot back");
        Assert.Contains(AlertTask.Phase.Engage, phases);
        Assert.DoesNotContain(AlertTask.Phase.Pursue, phases); // defensive ships do not chase
    }
}
