using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Strange_Universe.Game.Entities;
using Xunit;

namespace Strange_Universe.Tests;

public class FactionTests
{
    private static Universe NewUniverse()
    {
        var universe = new Universe("Test");
        universe.Generate(null);
        return universe;
    }

    private static string SolId(Universe universe) => universe.StarSystemNodes.Single(n => n.IsHome).SystemId;

    [Fact]
    public void Claim_LeavesExactlyOneOwner_AndMovesTheSystemBetweenFactions()
    {
        var universe = NewUniverse();
        var imperium = universe.Factions[0];
        var other = new Faction { FactionId = "other", Name = "Other" };
        var registry = universe.FactionRegistry;
        registry.AddFaction(other);

        registry.Claim(other, SolId(universe));

        Assert.Same(other, registry.OwnerOf(SolId(universe)));
        Assert.Equal("other", universe.Galaxy.FindById(SolId(universe)).FactionId);
        Assert.DoesNotContain(SolId(universe), registry.SystemsOf(imperium));
        Assert.Contains(SolId(universe), registry.SystemsOf(other));
        Assert.Null(registry.OwnerOf("nowhere"));
        Assert.Throws<ArgumentException>(() => registry.Claim(other, "nowhere"));
    }

    [Fact]
    public void FactionsWithAndWithoutAHome_AndEachSystemsFaction_SurviveASaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"su-factions-{Guid.NewGuid():N}.json");
        try
        {
            var universe = NewUniverse();
            string neighbour = universe.StarSystemNodes.Single(n => n.IsHome).SystemConnectionIds.First();
            var settled = new Faction { FactionId = "settled", Name = "Settled", Theme = FactionTheme.Corporate, HomeSystemId = neighbour, MapColor = new(1, 2, 3) };
            var young = new Faction { FactionId = "young", Name = "Young", Theme = FactionTheme.Pirate }; // no home yet
            universe.FactionRegistry.AddFaction(settled);
            universe.FactionRegistry.AddFaction(young);
            universe.FactionRegistry.Claim(settled, neighbour);
            string third = universe.StarSystemNodes.First(n => n.SystemId != neighbour && !n.IsHome).SystemId;
            universe.FactionRegistry.Claim(young, third);
            new FileSaveService(path).Save(universe);

            var loaded = new FileSaveService(path).LoadAll().Single();

            Assert.Equal(new[] { Faction.ImperiumId, Faction.PlayerId, "settled", "young" }, loaded.Factions.Select(f => f.FactionId));
            var loadedSettled = loaded.Factions.Single(f => f.FactionId == "settled");
            Assert.Equal("Settled", loadedSettled.Name);
            Assert.Equal(neighbour, loadedSettled.HomeSystemId);
            Assert.Equal(FactionTheme.Corporate, loadedSettled.Theme);
            Assert.Equal(new Strange_Universe.Game.Helpers.Rgba(1, 2, 3), loadedSettled.MapColor);
            Assert.Equal("Young", loaded.Factions.Single(f => f.FactionId == "young").Name);
            Assert.Null(loaded.Factions.Single(f => f.FactionId == "young").HomeSystemId);
            Assert.Equal(FactionTheme.Pirate, loaded.Factions.Single(f => f.FactionId == "young").Theme);
            Assert.Equal(universe.StarSystemNodes.Select(n => (n.SystemId, n.FactionId)), loaded.StarSystemNodes.Select(n => (n.SystemId, n.FactionId)));
            Assert.Equal("young", loaded.FactionRegistry.OwnerOf(third).FactionId);
            Assert.Equal(universe.FactionRegistry.SystemsOf(universe.Factions[0]).OrderBy(id => id), loaded.FactionRegistry.SystemsOf(loaded.Factions[0]).OrderBy(id => id));
        }
        finally { File.Delete(path); }
    }
}
