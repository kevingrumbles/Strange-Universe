using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Strange_Universe.Game.Entities;

/// <summary>
/// The galaxy-level graph of star system nodes: lookup by id/position and
/// procedural generation of jump connections.
/// Wraps the persisted node list; indices pick up nodes appended to the list directly.
/// </summary>
public class GalaxyGraph
{
    private readonly Dictionary<string, StarSystemNode> _byId = new();
    private readonly Dictionary<Vector2, StarSystemNode> _byPosition = new();
    private int _indexedCount;

    public GalaxyGraph(List<StarSystemNode> nodes)
    {
        Nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
    }

    /// <summary>The underlying (persisted) node list.</summary>
    public List<StarSystemNode> Nodes { get; }

    public StarSystemNode FindById(string systemId)
    {
        if (systemId == null) return null;
        EnsureIndexed();
        return _byId.TryGetValue(systemId, out var node) ? node : null;
    }

    public StarSystemNode FindByPosition(Vector2 position)
    {
        EnsureIndexed();
        return _byPosition.TryGetValue(position, out var node) ? node : null;
    }

    /// <summary>
    /// Up to <paramref name="count"/> systems the player does not know yet (not discovered), nearest first: by the fewest connections to
    /// cross from <paramref name="fromId"/>, those at the same distance in the order they are met.
    /// </summary>
    public List<StarSystemNode> ClosestUnknownSystems(string fromId, int count)
    {
        var found = new List<StarSystemNode>();
        var start = FindById(fromId);
        if (start == null) return found;

        var seen = new HashSet<string> { start.SystemId };
        var queue = new Queue<StarSystemNode>();
        queue.Enqueue(start);
        while (queue.Count > 0 && found.Count < count)
        {
            var node = queue.Dequeue();
            if (!node.Discovered) found.Add(node);
            foreach (string id in node.SystemConnectionIds.OrderBy(id => id))
                if (seen.Add(id) && FindById(id) is { } next)
                    queue.Enqueue(next);
        }
        return found;
    }

    /// <summary>
    /// The fewest connections to cross from <paramref name="from"/> to reach a system that satisfies <paramref name="match"/> (0 when <paramref name="from"/>
    /// does); null when none can be reached within <paramref name="maxJumps"/>.
    /// </summary>
    public int? JumpsToNearest(StarSystemNode from, Func<StarSystemNode, bool> match, int maxJumps = int.MaxValue)
    {
        var seen = new HashSet<string> { from.SystemId };
        var frontier = new List<StarSystemNode> { from };
        for (int jumps = 0; frontier.Count > 0 && jumps <= maxJumps; jumps++)
        {
            if (frontier.Any(match))
                return jumps;

            frontier = frontier.SelectMany(node => node.SystemConnectionIds).Where(seen.Add).Select(FindById).Where(node => node != null).ToList();
        }
        return null;
    }

    public void Add(StarSystemNode node)
    {
        Nodes.Add(node);
        EnsureIndexed();
    }

    private void EnsureIndexed()
    {
        if (_indexedCount > Nodes.Count)
        {
            _byId.Clear();
            _byPosition.Clear();
            _indexedCount = 0;
        }

        for (; _indexedCount < Nodes.Count; _indexedCount++)
        {
            var n = Nodes[_indexedCount];
            // First occurrence wins, matching the previous FirstOrDefault scans.
            if (n.SystemId != null) _byId.TryAdd(n.SystemId, n);
            _byPosition.TryAdd(n.GalaxyPosition, n);
        }
    }

    // -- Placing new systems ---------------------------------------------------------
    // Positions are saved once made, so placement is simply random: nothing needs to reproduce it. The rules keep the map readable:
    // systems keep their distance from each other, routes lead away from where they came from instead of doubling back, a system's
    // connections fan out, and no connection crosses another or runs through a third system.

    /// <summary>The closest two systems may be.</summary>
    public const float MinSystemSpacing = 2.5f;

    /// <summary>How far a connection may turn away from "straight on" (away from the systems already connected), in radians.</summary>
    public static readonly float MaxTurn = 100f * MathF.PI / 180f;

    /// <summary>The smallest angle between two connections of one system, in radians.</summary>
    public static readonly float MinFan = 40f * MathF.PI / 180f;

    private const float MinNewDistance = 3f;
    private const float MaxNewDistance = 6.5f;
    private const int PlacementAttempts = 12;

    private readonly Random _random = new();

    /// <summary>
    /// Adds connections from <paramref name="node"/> until it has <paramref name="targetConnectionCount"/>, linking to nearby existing systems or
    /// creating new ones (named from <paramref name="seed"/>). A system that has no room for another connection is left with fewer.
    /// </summary>
    public void GenerateConnections(StarSystemNode node, int targetConnectionCount, string seed)
    {
        double linkChance = ExistingConnectionChance(node);

        while (node.SystemConnectionIds.Count < targetConnectionCount)
        {
            Vector2? heading = AwayHeading(node);
            bool added = _random.NextDouble() < linkChance && TryLinkExisting(node, heading);
            if (!added)
                added = TryCreateNew(node, heading, seed) != null;
            if (!added)
                return; // no room: a dead end
        }
    }

    // -- The edge of the map ---------------------------------------------------------

    /// <summary>How wide, in galaxy units, a row or column of systems is when finding the edge: systems whose positions fall in the same cell count as level.</summary>
    private const float EdgeCell = 3f;

    /// <summary>
    /// The systems on the edge of the map: in each row of systems the one furthest left and the one furthest right, and in each column the highest and
    /// the lowest. (Positions are not on a grid, so a row or column is a band <see cref="EdgeCell"/> wide.)
    /// </summary>
    public List<StarSystemNode> EdgeSystems() => EdgeOf(Nodes);

    private static List<StarSystemNode> EdgeOf(IReadOnlyCollection<StarSystemNode> nodes)
    {
        var edge = new HashSet<StarSystemNode>();
        foreach (var row in nodes.GroupBy(n => MathF.Floor(n.GalaxyPosition.Y / EdgeCell)))
        {
            edge.Add(row.MinBy(n => n.GalaxyPosition.X));
            edge.Add(row.MaxBy(n => n.GalaxyPosition.X));
        }
        foreach (var column in nodes.GroupBy(n => MathF.Floor(n.GalaxyPosition.X / EdgeCell)))
        {
            edge.Add(column.MinBy(n => n.GalaxyPosition.Y));
            edge.Add(column.MaxBy(n => n.GalaxyPosition.Y));
        }
        return edge.ToList();
    }

    private static IOrderedEnumerable<StarSystemNode> Sparsest(IEnumerable<StarSystemNode> nodes) =>
        nodes.OrderBy(n => n.SystemConnectionIds.Count).ThenByDescending(n => n.GalaxyPosition.LengthSquared());

    /// <summary>
    /// Adds <paramref name="count"/> new systems, each connected to the discovered edge system that has the fewest connections (the furthest from the middle of those
    /// that tie), so the map grows outwards where it is thinnest. A system with no room to grow is passed over, and if none of the edge can grow, any discovered
    /// system is tried. Returns how many were made, fewer than asked only when the map has no room at all.
    /// </summary>
    public int GrowEdge(int count, string seed)
    {
        int created = 0;
        while (created < count)
        {
            var explored = Nodes.Where(n => n.Discovered).ToList(); // new systems are not grown from: they are the ones left to discover
            bool grown = Sparsest(EdgeOf(explored)).Concat(Sparsest(explored)).Any(site => TryCreateNew(site, AwayHeading(site), seed) != null);
            if (!grown)
                break;
            created++;
        }
        return created;
    }

    /// <summary>
    /// How "developed" the region around a node is:
    /// 0 nearby systems -> 5% chance, 40 nearby systems -> 85% chance.
    /// </summary>
    private double ExistingConnectionChance(StarSystemNode node)
    {
        const float LocalDensityRadius = 30f;

        int nearbySystemCount = Nodes.Count(n =>
            n.SystemId != node.SystemId &&
            Vector2.Distance(node.GalaxyPosition, n.GalaxyPosition) <= LocalDensityRadius);

        return Math.Clamp(0.05 + (nearbySystemCount / 40.0) * 0.80, 0.05, 0.85);
    }

    /// <summary>
    /// The direction away from where <paramref name="node"/> was reached from: from the discovered systems it is connected to (systems it made itself are
    /// not discovered), else from all of its connections. Null when there is nothing to be away from (or it cancels out).
    /// </summary>
    private Vector2? AwayHeading(StarSystemNode node)
    {
        var neighbours = node.SystemConnectionIds.Select(FindById).Where(other => other != null).ToList();
        if (neighbours.Any(other => other.Discovered))
            neighbours = neighbours.Where(other => other.Discovered).ToList();

        var sum = Vector2.Zero;
        foreach (var other in neighbours)
        {
            var offset = other.GalaxyPosition - node.GalaxyPosition;
            if (offset != Vector2.Zero)
                sum -= Vector2.Normalize(offset);
        }
        return sum.Length() < 0.5f ? null : Vector2.Normalize(sum);
    }

    internal static float AngleBetween(Vector2 a, Vector2 b) => MathF.Abs(MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)));

    /// <summary>Whether a connection from <paramref name="node"/> towards <paramref name="direction"/> goes on, not back, and fans out from the node's other connections.</summary>
    private bool SuitsDirection(StarSystemNode node, Vector2? heading, Vector2 direction) =>
        (!heading.HasValue || AngleBetween(heading.Value, direction) <= MaxTurn) && FansOut(node, direction);

    /// <summary>Whether a new connection of <paramref name="node"/> towards <paramref name="direction"/> keeps clear of its other connections by <see cref="MinFan"/>.</summary>
    private bool FansOut(StarSystemNode node, Vector2 direction) =>
        node.SystemConnectionIds.All(id =>
            FindById(id) is not { } other || AngleBetween(direction, other.GalaxyPosition - node.GalaxyPosition) >= MinFan);

    /// <summary>Connects <paramref name="node"/> to one of the nearest suitable existing systems (to close a loop). False when there is none.</summary>
    private bool TryLinkExisting(StarSystemNode node, Vector2? heading)
    {
        var candidates = UnconnectedNeighbors(node)
            .Where(other => SuitsDirection(node, heading, other.GalaxyPosition - node.GalaxyPosition)
                            && FansOut(other, node.GalaxyPosition - other.GalaxyPosition) // and from the other end
                            && IsClearRoute(node, other, other.GalaxyPosition))
            .Take(3).ToList();
        if (candidates.Count == 0)
            return false;

        Connect(node, candidates[_random.Next(candidates.Count)]);
        return true;
    }

    /// <summary>Makes a new system ahead of <paramref name="node"/>, trying random places until one keeps clear of everything. False when none does.</summary>
    private StarSystemNode TryCreateNew(StarSystemNode node, Vector2? heading, string seed)
    {
        for (int attempt = 0; attempt < PlacementAttempts; attempt++)
        {
            float baseAngle = heading.HasValue ? MathF.Atan2(heading.Value.Y, heading.Value.X) : 0f;
            float turn = heading.HasValue ? (float)(_random.NextDouble() * 2 - 1) * MaxTurn : (float)(_random.NextDouble() * 2 * Math.PI);
            float angle = baseAngle + turn;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            Vector2 location = node.GalaxyPosition + direction * (MinNewDistance + (float)_random.NextDouble() * (MaxNewDistance - MinNewDistance));

            if (!SuitsDirection(node, heading, direction)
                || Nodes.Any(other => Vector2.Distance(other.GalaxyPosition, location) < MinSystemSpacing)
                || !IsClearRoute(node, null, location))
                continue;

            var created = new StarSystemNode(seed, location, node, Nodes);
            Add(created);
            Connect(node, created);
            return created;
        }
        return null;
    }

    /// <summary>
    /// Whether a connection from <paramref name="from"/> to <paramref name="to"/> (a system, or null for a place with none yet) crosses no other
    /// connection and runs through no other system.
    /// </summary>
    private bool IsClearRoute(StarSystemNode from, StarSystemNode to, Vector2 end)
    {
        Vector2 start = from.GalaxyPosition;

        foreach (var other in Nodes)
        {
            if (other == from || other == to) continue;
            if (DistanceToSegment(other.GalaxyPosition, start, end) < MinSystemSpacing / 2)
                return false;

            foreach (string id in other.SystemConnectionIds)
            {
                if (string.CompareOrdinal(other.SystemId, id) > 0) continue; // each connection once
                var far = FindById(id);
                if (far == null || far == from || far == to) continue;
                if (Crosses(start, end, other.GalaxyPosition, far.GalaxyPosition))
                    return false;
            }
        }
        return true;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab == Vector2.Zero ? 0f : Math.Clamp(Vector2.Dot(point - a, ab) / ab.LengthSquared(), 0f, 1f);
        return Vector2.Distance(point, a + ab * t);
    }

    /// <summary>Whether segment a-b properly crosses segment c-d.</summary>
    internal static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        static float Side(Vector2 p, Vector2 q, Vector2 r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        return Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0;
    }

    private List<StarSystemNode> UnconnectedNeighbors(StarSystemNode node)
    {
        const float MaxConnectionDistance = 8f;

        return Nodes
            .Where(n =>
                n.SystemId != node.SystemId &&
                !node.SystemConnectionIds.Contains(n.SystemId) &&
                Vector2.Distance(node.GalaxyPosition, n.GalaxyPosition) <= MaxConnectionDistance)
            .OrderBy(n => Vector2.Distance(node.GalaxyPosition, n.GalaxyPosition))
            .ToList();
    }

    private static void Connect(StarSystemNode a, StarSystemNode b)
    {
        a.SystemConnectionIds.Add(b.SystemId);
        b.SystemConnectionIds.Add(a.SystemId);
    }
}
