using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.NavSystem;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>
/// Nav system review: behavior of the autopilot tasks in a simulated system.
/// Skipped tests document known defects from Docs/nav-system-review.md and are un-skipped by the step that fixes them.
/// Gravity is currently disabled (GravityWell.GravityThrustRatio == 0); these tests describe that mode.
/// </summary>
public class NavBehaviorTests
{
    // -- Dock ---------------------------------------------------------------

    [Fact]
    public void Dock_NeverTeleports_AndCompletesNearThePlanet()
    {
        using var sim = new NavSim();
        var planet = sim.System.Planets[^1];
        sim.Place(planet.Position + new Vector2(5000, 0));
        var task = sim.Start(new DockTask(sim.Ship, planet.Position, holdDuration: 20f));

        float largestStep = sim.RunAndMeasureLargestStep(sim.TravelTime(5000f) + 20f, () => task.Status == NavTaskStatus.Complete);

        Assert.Equal(NavTaskStatus.Complete, task.Status);
        // A ship moves at most its top speed times the step; a NaN reset to the origin moves thousands.
        Assert.True(largestStep < sim.MaxSpeed * NavSim.Dt * 3f + 1f, $"ship jumped {largestStep:F0} units in one step");
        Assert.True(Vector2.Distance(sim.Ship.Position, planet.Position) < 1500f,
            "docked ship should still be near the planet");
        Assert.True(float.IsFinite(sim.Ship.Velocity.X) && float.IsFinite(sim.Ship.Velocity.Y));
    }

    // -- Patrol -------------------------------------------------------------

    [Fact]
    public void Patrol_VisitsEveryWaypoint_InOrder()
    {
        using var sim = new NavSim();
        var points = new List<Vector2> { new(2000, 0), new(2000, 2500), new(-1500, 2500) };
        sim.Place(new Vector2(0, 0));
        sim.Start(new PatrolTask(sim.Ship, points));

        var visited = new List<int>();
        sim.Run(sim.TravelTime(2500f) * 6f, () => visited.Count >= 6, () =>
        {
            int next = visited.Count % points.Count;
            if (Vector2.Distance(sim.Ship.Position, points[next]) < 500f) visited.Add(next);
        });

        Assert.Equal(new[] { 0, 1, 2, 0, 1, 2 }, visited);
    }

    // -- Guard --------------------------------------------------------------

    // -- Jump (pre-jump phases) ---------------------------------------------

    private static readonly JumpTask.Phase[] PreJumpOrder =
        { JumpTask.Phase.MoveToClearSpace, JumpTask.Phase.Decelerate, JumpTask.Phase.AlignForJump, JumpTask.Phase.Jump };

    [Theory]
    // Velocities are multiples of the ship's top speed, so the cases keep their meaning when the ship is retuned.
    [InlineData(1000f, 0f, 0f, 0f)]          // at rest, inside Mandeville
    [InlineData(4000f, 0f, 0f, 1f)]          // flying sideways at full speed
    [InlineData(14000f, 0f, -1f, 0f)]        // flying inward at full speed
    [InlineData(0f, 0f, 0f, 0f)]             // exactly at the center
    public void Jump_RunsThePhasesInOrder_AndLeavesTheSystem(float x, float y, float vx, float vy)
    {
        using var sim = new NavSim();
        sim.Place(new Vector2(x, y), new Vector2(vx, vy) * sim.MaxSpeed);
        var task = sim.Start(new JumpTask(sim.Ship));

        var seen = new List<JumpTask.Phase>();
        float speedWhenJumpStarted = float.NaN;
        sim.Run(sim.TravelTime(sim.System.SystemRadius * 1.5f), () => sim.Ship.Remove, () =>
        {
            if (seen.Count == 0 || seen[^1] != task.CurrentPhase)
            {
                seen.Add(task.CurrentPhase);
                if (task.CurrentPhase == JumpTask.Phase.Jump) speedWhenJumpStarted = sim.Ship.Speed;
            }
        });

        Assert.True(sim.Ship.Remove, "ship never left the system");
        Assert.Equal(PreJumpOrder, seen);
        Assert.Equal(NavTaskStatus.Complete, task.Status);
        Assert.True(speedWhenJumpStarted <= PrepareJumpTask.SafeJumpSpeed + 1f, $"started the jump at speed {speedWhenJumpStarted:F0}");
    }
}
