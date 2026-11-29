using System;
using System.Collections.Generic;
using System.Linq;

namespace Strange_Universe.Game.Entities;

/// <summary>
/// Who owns which system. Ownership is stored in one place only: <see cref="StarSystemNode.FactionId"/> on each system, so a system can never have two
/// owners. This registry is the way to read and change it: it finds a faction from a system, keeps a runtime index of the systems each faction owns,
/// and <see cref="Claim"/> is the only thing that changes ownership. A system whose saved faction no longer exists becomes unclaimed on load.
/// </summary>
public class FactionRegistry
{
    private readonly List<Faction> _factions;
    private readonly GalaxyGraph _galaxy;
    private readonly Dictionary<string, Faction> _byId = new();
    private readonly Dictionary<string, HashSet<string>> _owned = new(); // faction id -> ids of the systems it owns: an index of the systems' FactionId

    public FactionRegistry(List<Faction> factions, GalaxyGraph galaxy)
    {
        _factions = factions;
        _galaxy = galaxy;
        foreach (var faction in factions)
            _byId.TryAdd(faction.FactionId, faction);

        foreach (var node in galaxy.Nodes.Where(node => node.FactionId != null))
        {
            if (_byId.ContainsKey(node.FactionId))
                Owned(node.FactionId).Add(node.SystemId);
            else
                node.FactionId = null;
        }
    }

    private HashSet<string> Owned(string factionId)
    {
        if (!_owned.TryGetValue(factionId, out var systems))
            _owned[factionId] = systems = new HashSet<string>();
        return systems;
    }

    /// <summary>The faction that owns <paramref name="systemId"/>; null for an unclaimed system.</summary>
    public Faction OwnerOf(string systemId) =>
        _galaxy.FindById(systemId)?.FactionId is { } factionId && _byId.TryGetValue(factionId, out var owner) ? owner : null;

    /// <summary>The ids of the systems <paramref name="faction"/> owns now.</summary>
    public IReadOnlyCollection<string> SystemsOf(Faction faction) =>
        _owned.TryGetValue(faction.FactionId, out var systems) ? systems : Array.Empty<string>();

    /// <summary>An id for a new faction: the next number after the highest in use, so ids stay short and are never reused.</summary>
    public string NextFactionId() =>
        (_byId.Keys.Select(id => int.TryParse(id, out int number) ? number : 0).DefaultIfEmpty(0).Max() + 1).ToString();

    /// <summary>Adds a new faction to the universe's factions. It owns nothing until it claims a system.</summary>
    public void AddFaction(Faction faction)
    {
        _factions.Add(faction);
        _byId[faction.FactionId] = faction;
    }

    /// <summary>Gives <paramref name="systemId"/>, a system in the galaxy, to <paramref name="faction"/> (one of the universe's factions), taking it from its previous owner.</summary>
    public void Claim(Faction faction, string systemId)
    {
        var node = _galaxy.FindById(systemId) ?? throw new ArgumentException("That system is not in the galaxy.", nameof(systemId));
        if (node.FactionId != null)
            Owned(node.FactionId).Remove(systemId);

        node.FactionId = faction.FactionId;
        Owned(faction.FactionId).Add(systemId);
    }
}
