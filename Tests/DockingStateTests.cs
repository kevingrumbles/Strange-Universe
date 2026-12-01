using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Tests.Fakes;
using Xunit;
using static Strange_Universe.Tests.Fakes.DockedWorld;

namespace Strange_Universe.Tests;

/// <summary>Docking at a spaceport: the L key, the docked state, undocking, and what is saved.</summary>
public class DockingStateTests
{
    private const float Dt = 1f / 60f;

    // -- the L key: the first press targets, the next one docks -----------------------

    [Fact]
    public void PressingDockAgain_NearlyStopped_InRange_Docks_AndClearsTheTarget()
    {
        var planet = PlanetWith(spaceport: true);
        var u = Started(planet);
        var docked = new List<PlayerDocked>();
        using var _ = u.Events.Subscribe<PlayerDocked>(docked.Add);

        u.Update(Dt, PressDock); // target
        u.Update(Dt, PressDock); // dock

        Assert.True(u.IsDocked);
        Assert.Same(planet, u.DockedAt);
        Assert.Single(docked);
        Assert.Same(planet, docked[0].Planet);
        Assert.Null(u.Player.DockTarget);
        u.Dispose();
    }

    // -- docked state ------------------------------------------------------------------

    // -- undocking ----------------------------------------------------------------------

    [Fact]
    public void Undocking_BringsBackTheSystem_AndPutsThePlayerWhereTheyDockedAtRest_WithFullShields()
    {
        var planet = PlanetWith(spaceport: true);
        var u = Started(planet);
        TestGear.Arm(u.Player, TestGear.Shield(30f), TestGear.Plating(10f));
        string systemId = u.ActiveStarSystem.SystemId;
        Vector2 where = u.Player.Position;
        u.Dock(planet);
        u.Player.CurrentShieldStrength = 0; // however it got that way, it comes back on entering the system
        var undocked = new List<PlayerUndocked>();
        using var _ = u.Events.Subscribe<PlayerUndocked>(undocked.Add);

        u.Undock();

        Assert.False(u.IsDocked);
        Assert.Equal(systemId, u.ActiveStarSystem.SystemId);
        Assert.Same(u.ActiveStarSystem, u.Player.StarSystem);
        Assert.Equal(where, u.Player.Position);
        Assert.Equal(Vector2.Zero, u.Player.Velocity);
        Assert.Equal(u.Player.MaxShieldStrength, u.Player.CurrentShieldStrength);
        Assert.Single(undocked);
        u.Dispose();
    }

    // -- saving ---------------------------------------------------------------------------

    private static string TempPath() => Path.Combine(Path.GetTempPath(), $"su-dock-{Guid.NewGuid():N}.json");

    [Fact]
    public void ADockedGame_IsSavedAtTheDockingPosition_AndLoadsFlyingNotDocked()
    {
        string path = TempPath();
        try
        {
            var planet = PlanetWith(spaceport: true);
            var u = Started(planet);
            string systemId = u.ActiveStarSystem.SystemId;
            Vector2 where = u.Player.Position;
            u.Dock(planet);
            new FileSaveService(path).Save(u);
            u.Dispose();

            var loaded = new FileSaveService(path).LoadAll().Single();
            loaded.Generate(null);

            Assert.False(loaded.IsDocked);                              // the player starts in the ship
            Assert.Equal(systemId, loaded.ActiveStarSystem.SystemId);   // in the system they docked in
            Assert.Equal(where.X, loaded.Player.Position.X, 2);         // at the place they docked
            Assert.Equal(where.Y, loaded.Player.Position.Y, 2);
            Assert.False(loaded.Player.HasActiveNavTask);               // placed already, so no spawn task moves them
            loaded.Dispose();
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    // -- shields ---------------------------------------------------------------------------

    // -- the HUD hint ------------------------------------------------------------------------
}
