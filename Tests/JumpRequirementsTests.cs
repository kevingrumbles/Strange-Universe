using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>A player can start a jump only with a route, fuel, outside the asteroid belt and clear of gravity wells.</summary>
public class JumpRequirementsTests
{
    private static Player ReadyPlayer(NavSim sim)
    {
        var player = sim.Universe.Player;
        player.CurrentFuelLevel = player.MaxFuelLevel;
        sim.Universe.JumpRoute.Clear();
        sim.Universe.JumpRoute.Add(sim.System.Node.SystemConnectionIds.First());
        player.Position = new Vector2(sim.System.SystemRadius * 0.95f, 0f); // beyond the belt and every well
        player.Velocity = Vector2.Zero;
        return player;
    }

    [Fact]
    public void WithARoute_Fuel_AndClearSpace_TheJumpCanStart()
    {
        using var sim = new NavSim();

        Assert.True(ReadyPlayer(sim).CanInitiateJump());
    }

    [Fact]
    public void WithoutARoute_TheJumpCannotStart()
    {
        using var sim = new NavSim();
        var player = ReadyPlayer(sim);

        sim.Universe.JumpRoute.Clear();

        Assert.False(player.CanInitiateJump());
    }

    [Fact]
    public void WithoutFuel_TheJumpCannotStart()
    {
        using var sim = new NavSim();
        var player = ReadyPlayer(sim);

        player.CurrentFuelLevel = 0;

        Assert.False(player.CanInitiateJump());
    }

    [Fact]
    public void InsideTheAsteroidBelt_TheJumpCannotStart()
    {
        using var sim = new NavSim();
        var player = ReadyPlayer(sim);

        player.Position = new Vector2((sim.System.AsteroidBeltInnerRadius + sim.System.AsteroidBeltOuterRadius) * 0.5f, 0f);

        Assert.True(player.IsInsideAsteroidBelt());
        Assert.False(player.CanInitiateJump());
    }

    [Fact]
    public void InsideAGravityWell_TheJumpCannotStart()
    {
        using var sim = new NavSim();
        var player = ReadyPlayer(sim);

        player.Position = sim.System.Planets[0].Position + new Vector2(50f, 0f);

        Assert.True(player.IsInsideGravityWell());
        Assert.False(player.CanInitiateJump());
    }
}
