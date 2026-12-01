using System;
using System.IO;
using System.Linq;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Entities.ShipParts;
using Strange_Universe.Tests.Fakes;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>A destroyed player ends the session without saving; the menu then offers the last saved state.</summary>
public class PlayerDeathTests
{
    private static Universe Started(string seed = "death-seed")
    {
        var u = new Universe("Death", seed);
        u.Generate(null);
        u.Player.Equipment.Clear(); // no shield: an active shield would absorb even a huge hit, so one big shot is lethal
        u.Player.CurrentShieldStrength = 0;
        return u;
    }

    private static Projectile Lethal(Ship owner) => new() { Owner = owner, Damage = 100000, Lifetime = 1f };

    // -- knowing the player is destroyed ------------------------------------

    [Fact]
    public void ALethalHit_DestroysThePlayer_AndPublishesItOnce()
    {
        var u = Started();
        var npc = new Nonplayer("killer");
        u.ActiveStarSystem.AddNpc(npc);
        var destroyed = new System.Collections.Generic.List<ShipDestroyed>();
        u.Events.Subscribe<ShipDestroyed>(destroyed.Add);
        Assert.False(u.Player.IsDestroyed);

        u.Player.ApplyDamage(Lethal(npc));
        u.Player.ApplyDamage(Lethal(npc)); // a ship that is already destroyed is not destroyed again

        Assert.True(u.Player.IsDestroyed);
        Assert.Equal(u.Player, Assert.Single(destroyed).Ship);
        u.Dispose();
    }

    // -- discarding the session ---------------------------------------------
}
