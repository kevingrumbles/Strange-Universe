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
    public void ANewUniverse_HasOnlyTheImperium_WhichOwnsSolAndMayHaveGrownIntoItsNeighbours()
    {
        var universe = NewUniverse();

        var imperium = Assert.Single(universe.Factions);
        Assert.Equal("The Imperium of Man", imperium.Name);
        Assert.Equal(SolId(universe), imperium.HomeSystemId);
        Assert.Contains(SolId(universe), imperium.OwnedSystemIds);
        var neighbours = universe.StarSystemNodes.Single(n => n.IsHome).SystemConnectionIds;
        Assert.All(imperium.OwnedSystemIds.Where(id => id != SolId(universe)), id => Assert.Contains(id, neighbours));
        Assert.Same(imperium, universe.FactionRegistry.OwnerOf(SolId(universe)));
    }

    [Fact]
    public void Claim_LeavesExactlyOneOwner_AndMovesTheSystemBetweenFactions()
    {
        var universe = NewUniverse();
        var imperium = universe.Factions[0];
        var other = new Faction { FactionId = "other", Name = "Other", HomeSystemId = "home", OwnedSystemIds = { "home" } };
        universe.Factions.Add(other);
        universe.Factions = universe.Factions; // rebuild the registry over the new list
        var registry = universe.FactionRegistry;

        registry.Claim(other, SolId(universe));

        Assert.Same(other, registry.OwnerOf(SolId(universe)));
        Assert.DoesNotContain(SolId(universe), imperium.OwnedSystemIds);
        Assert.Contains(SolId(universe), other.OwnedSystemIds);
        Assert.Null(registry.OwnerOf("nowhere"));
    }

    [Fact]
    public void ASaveWithoutFactions_GetsTheImperiumWhenItIsPlayed()
    {
        var universe = NewUniverse();
        universe.Factions = new List<Faction>(); // as loaded from a save made before factions
        universe.Generate(null);

        Assert.Equal(SolId(universe), Assert.Single(universe.Factions).HomeSystemId);
    }

    [Fact]
    public void Factions_SurviveASaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"su-factions-{Guid.NewGuid():N}.json");
        try
        {
            var universe = NewUniverse();
            new FileSaveService(path).Save(universe);

            var loaded = new FileSaveService(path).LoadAll().Single();

            var imperium = Assert.Single(loaded.Factions);
            Assert.Equal(universe.Factions[0].FactionId, imperium.FactionId);
            Assert.Equal(universe.Factions[0].MapColor, imperium.MapColor);
            Assert.Equal(SolId(universe), imperium.HomeSystemId);
            Assert.Equal(universe.Factions[0].OwnedSystemIds, imperium.OwnedSystemIds);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void LoadingDropsUnknownSystems_AndKeepsTheFirstClaimOfADuplicate()
    {
        var universe = NewUniverse();
        string sol = SolId(universe);
        var second = new Faction { FactionId = "second", Name = "Second", HomeSystemId = sol, OwnedSystemIds = { sol } };
        universe.Factions[0].OwnedSystemIds.Add("a system that is not there");
        universe.Factions.Add(second);
        universe.Factions = universe.Factions;

        universe.Generate(null);

        Assert.Contains(sol, universe.Factions[0].OwnedSystemIds);
        Assert.DoesNotContain("a system that is not there", universe.Factions[0].OwnedSystemIds);
        Assert.Empty(second.OwnedSystemIds);
        Assert.Same(universe.Factions[0], universe.FactionRegistry.OwnerOf(sol));
    }
}
