using System;
using System.Collections.Generic;
using System.Linq;

namespace Strange_Universe.Game.Entities;

/// <summary>
/// Lookup over the persisted faction list: which faction owns a system. Ownership is stored only on the factions; this index is rebuilt from them,
/// and <see cref="Claim"/> is the only way it changes, so a system never has two owners. Where a loaded save lists a system under two factions, the first keeps it.
/// </summary>
public class FactionRegistry
{
    private readonly Dictionary<string, Faction> _owners = new();

    public FactionRegistry(List<Faction> factions)
    {
        Factions = factions ?? throw new ArgumentNullException(nameof(factions));
        foreach (var faction in Factions)
            foreach (string systemId in faction.OwnedSystemIds.ToList())
                if (!_owners.TryAdd(systemId, faction))
                    faction.OwnedSystemIds.Remove(systemId);
    }

    /// <summary>The underlying (persisted) faction list.</summary>
    public List<Faction> Factions { get; }

    public Faction FindById(string factionId) => Factions.FirstOrDefault(f => f.FactionId == factionId);

    /// <summary>The faction that owns <paramref name="systemId"/>; null for an independent system.</summary>
    public Faction OwnerOf(string systemId) => systemId != null && _owners.TryGetValue(systemId, out var owner) ? owner : null;

    /// <summary>Gives <paramref name="systemId"/> to <paramref name="faction"/>, taking it from its previous owner.</summary>
    public void Claim(Faction faction, string systemId)
    {
        ArgumentNullException.ThrowIfNull(faction);
        ArgumentNullException.ThrowIfNull(systemId);

        OwnerOf(systemId)?.OwnedSystemIds.Remove(systemId);
        faction.OwnedSystemIds.Add(systemId);
        _owners[systemId] = faction;
    }

    /// <summary>Drops owned systems that are not in <paramref name="galaxy"/>.</summary>
    public void RemoveUnknownSystems(GalaxyGraph galaxy)
    {
        foreach (var faction in Factions)
            foreach (string systemId in faction.OwnedSystemIds.Where(id => galaxy.FindById(id) == null).ToList())
            {
                faction.OwnedSystemIds.Remove(systemId);
                _owners.Remove(systemId);
            }
    }
}
