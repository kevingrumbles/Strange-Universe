using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Strange_Universe.Game.Entities;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>How new systems are placed: apart from each other, leading onward, fanning out, and never crossing.</summary>
public class GalaxyLayoutTests
{
    /// <summary>A galaxy of Sol plus every system within a few jumps, each entered like the player would.</summary>
    private static GalaxyGraph Explore(int entries)
    {
        var galaxy = new GalaxyGraph(new List<StarSystemNode>());
        var sol = new StarSystemNode("seed", Vector2.Zero, existingNodes: galaxy.Nodes);
        galaxy.Add(sol);

        var random = new Random();
        for (int i = 0; i < entries; i++)
        {
            var open = galaxy.Nodes.Where(n => !n.Discovered).ToList();
            var node = i == 0 ? sol : open[random.Next(open.Count)];
            node.Discovered = true;
            galaxy.GenerateConnections(node, random.Next(2, 5), "seed");
        }
        return galaxy;
    }

    private static IEnumerable<(StarSystemNode a, StarSystemNode b)> Edges(GalaxyGraph galaxy) =>
        from a in galaxy.Nodes
        from id in a.SystemConnectionIds
        let b = galaxy.FindById(id)
        where b != null && string.CompareOrdinal(a.SystemId, b.SystemId) < 0
        select (a, b);

    [Fact]
    public void NoTwoSystems_AreCloserThanTheMinimumSpacing()
    {
        for (int run = 0; run < 10; run++)
        {
            var nodes = Explore(40).Nodes;
            foreach (var a in nodes)
                foreach (var b in nodes.Where(b => b != a))
                    Assert.True(Vector2.Distance(a.GalaxyPosition, b.GalaxyPosition) >= GalaxyGraph.MinSystemSpacing - 0.001f);
        }
    }

    [Fact]
    public void NoTwoConnections_Cross()
    {
        for (int run = 0; run < 10; run++)
        {
            var galaxy = Explore(40);
            var edges = Edges(galaxy).ToList();
            foreach (var (a, b) in edges)
                foreach (var (c, d) in edges)
                {
                    if (a == c || a == d || b == c || b == d) continue; // sharing a system is not crossing
                    Assert.False(GalaxyGraph.Crosses(a.GalaxyPosition, b.GalaxyPosition, c.GalaxyPosition, d.GalaxyPosition), $"{a.Name}-{b.Name} crosses {c.Name}-{d.Name}");
                }
        }
    }

    [Fact]
    public void ASystemsConnections_FanOut()
    {
        for (int run = 0; run < 10; run++)
        {
            var galaxy = Explore(40);
            foreach (var node in galaxy.Nodes)
            {
                var directions = node.SystemConnectionIds.Select(id => galaxy.FindById(id).GalaxyPosition - node.GalaxyPosition).ToList();
                for (int i = 0; i < directions.Count; i++)
                    for (int j = i + 1; j < directions.Count; j++)
                        Assert.True(GalaxyGraph.AngleBetween(directions[i], directions[j]) >= GalaxyGraph.MinFan - 0.001f, $"{node.Name} has two connections close together");
            }
        }
    }

    [Fact]
    public void ANewConnection_LeadsOnwardFromTheSystemItCameFrom_NeverBackTowardsIt()
    {
        for (int run = 0; run < 30; run++)
        {
            var galaxy = Explore(1);
            var parent = galaxy.Nodes[0];
            var node = galaxy.FindById(parent.SystemConnectionIds.First());
            node.Discovered = true;

            galaxy.GenerateConnections(node, 4, "seed");

            Vector2 onward = node.GalaxyPosition - parent.GalaxyPosition;
            foreach (var other in node.SystemConnectionIds.Where(id => id != parent.SystemId).Select(galaxy.FindById))
                Assert.True(GalaxyGraph.AngleBetween(onward, other.GalaxyPosition - node.GalaxyPosition) <= GalaxyGraph.MaxTurn + 0.001f);
        }
    }

    [Fact]
    public void NoSystem_IsLeftIsolated()
    {
        Assert.All(Explore(40).Nodes, node => Assert.NotEmpty(node.SystemConnectionIds));
    }

    [Fact]
    public void TheGalaxy_StaysOneConnectedPiece()
    {
        var galaxy = Explore(40);
        var seen = new HashSet<string>();
        var queue = new Queue<StarSystemNode>(new[] { galaxy.Nodes[0] });
        seen.Add(galaxy.Nodes[0].SystemId);
        while (queue.Count > 0)
            foreach (string id in queue.Dequeue().SystemConnectionIds)
                if (seen.Add(id)) queue.Enqueue(galaxy.FindById(id));

        Assert.Equal(galaxy.Nodes.Count, seen.Count);
    }
}
