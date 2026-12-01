using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Game.NavSystem;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>Nav system review step 4: navigator control, task hooks, and manual input while the autopilot flies.</summary>
public class NavigatorTests
{
    /// <summary>A task whose state the test controls, counting the navigator's hook calls.</summary>
    private sealed class ProbeTask : NavTask
    {
        public int Updates, Completed, Failed;
        public ProbeTask(Ship owner, bool failed = false) : base(owner) { if (failed) Fail(); }
        public void Finish() => Complete();
        public void Break() => Fail();
        public override void Update(float deltaTime) => Updates++;
        public override void OnCompleted() => Completed++;
        public override void OnFailed() => Failed++;
    }

    private static Nonplayer Ship() => new("nav-test");

    /// <summary>One navigator update: starts the next task when none is active.</summary>
    private static void Step(Ship ship) => ship.Navigator.Update(0.016f);

    // -- queue control ------------------------------------------------------

    [Fact]
    public void Tasks_RunInOrder_OneAtATime()
    {
        var ship = Ship();
        ship.Navigator.Clear();
        var first = new ProbeTask(ship);
        var second = new ProbeTask(ship);
        ship.Navigator.Enqueue(first);
        ship.Navigator.Enqueue(second);

        Step(ship);                      // starts first
        Assert.Same(first, ship.Navigator.ActiveTask);
        Assert.Equal(1, ship.Navigator.QueuedCount);

        first.Finish();
        Step(ship);                      // first finishes, second starts
        Assert.Same(second, ship.Navigator.ActiveTask);
        Assert.Equal(0, ship.Navigator.QueuedCount);
    }

    // -- hooks --------------------------------------------------------------

    // -- player input while the autopilot flies -----------------------------

    // -- status and phases (step 5) ----------------------------------------
}
