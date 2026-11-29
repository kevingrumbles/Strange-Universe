using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Entities;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>There is always a system left to discover: when all have been, new ones appear on the edge of the map.</summary>
public class FrontierTests
{
    private static StarSystemNode Node(string id, float x, float y, params string[] connections) =>
        new() { SystemId = id, Name = id, GalaxyPosition = new Vector2(x, y), SystemConnectionIds = new HashSet<string>(connections), Discovered = true };

    [Fact]
    public void TheEdgeOfTheMap_IsTheFirstAndLastOfEachRowAndColumn()
    {
        // A 3 x 3 block of systems: everything but the middle one is on an edge
        var nodes = (from i in Enumerable.Range(0, 3) from j in Enumerable.Range(0, 3) select Node($"s{i}{j}", i * 3f, j * 3f)).ToList();

        var edge = new GalaxyGraph(nodes).EdgeSystems();

        Assert.Equal(8, edge.Count);
        Assert.DoesNotContain(edge, n => n.SystemId == "s11");
    }

    [Fact]
    public void AnExhaustedMap_GrowsOnTheEdge_ToTheSystemsWithTheFewestConnections()
    {
        var galaxy = new GalaxyGraph(new List<StarSystemNode>());
        // a line a - b - c - d with a branch c - e: a, d and e are the dead ends
        galaxy.Add(Node("a", 0, 0, "b")); galaxy.Add(Node("b", 4, 0, "a", "c")); galaxy.Add(Node("c", 8, 0, "b", "d", "e"));
        galaxy.Add(Node("d", 12, 0, "c")); galaxy.Add(Node("e", 8, 5, "c"));
        var before = galaxy.Nodes.ToDictionary(n => n.SystemId, n => n.SystemConnectionIds.Count);
        int fewest = galaxy.EdgeSystems().Min(n => before[n.SystemId]);

        int made = galaxy.GrowEdge(2, "seed");

        Assert.Equal(2, made);
        var created = galaxy.Nodes.Skip(5).ToList();
        Assert.All(created, n => Assert.False(n.Discovered));
        var firstParent = galaxy.FindById(created[0].SystemConnectionIds.Single());
        Assert.Equal(fewest, before[firstParent.SystemId]);
        Assert.Equal(1, before[firstParent.SystemId]); // a dead end, not the busy middle
    }

    [Fact]
    public void LoadingAMapWhereEverythingIsDiscovered_AddsTwoSystemsToExplore()
    {
        var universe = new Universe("Frontier", "frontier-seed");
        universe.Generate(null);
        foreach (var node in universe.StarSystemNodes)
            node.Discovered = true;
        int systems = universe.StarSystemNodes.Count;

        universe.Generate(null); // as on load

        Assert.Equal(systems + Universe.NewSystemsWhenExhausted, universe.StarSystemNodes.Count);
        var added = universe.StarSystemNodes.Skip(systems).ToList();
        Assert.All(added, n => Assert.False(n.Discovered));
        Assert.All(added, n => Assert.NotEmpty(n.SystemConnectionIds));
        Assert.All(added, n => Assert.Contains(n.SystemId, universe.Galaxy.FindById(n.SystemConnectionIds.First()).SystemConnectionIds)); // joined both ways
        universe.Dispose();
    }

    [Fact]
    public void NothingIsAdded_WhileThereIsStillASystemToDiscover()
    {
        var universe = new Universe("Frontier", "frontier-seed");
        universe.Generate(null);
        Assert.Contains(universe.StarSystemNodes, n => !n.Discovered);
        int systems = universe.StarSystemNodes.Count;

        universe.Generate(null);

        Assert.Equal(systems, universe.StarSystemNodes.Count);
        universe.Dispose();
    }

    [Fact]
    public void ScanningAgainAndAgain_NeverRunsOutOfSystems()
    {
        for (int run = 0; run < 3; run++)
        {
            var universe = new Universe("Frontier", $"scan-{run}");
            universe.Generate(null);

            for (int i = 0; i < 12; i++)
            {
                universe.ScanSystems(10);
                Assert.Contains(universe.StarSystemNodes, n => !n.Discovered);
            }
            universe.Dispose();
        }
    }
}
