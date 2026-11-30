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

        foreach (var node in galaxy.Nodes.Where(node => node.ChallengerId != null && !_byId.ContainsKey(node.ChallengerId)))
            ClearChallenge(node);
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
        ClearChallenge(node);
    }

    // -- Power ------------------------------------------------------------------

    /// <summary>How strong a faction is: its kind's factor (see <see cref="Faction.PowerFactor"/>) times one more than the systems it owns. Derived, so it can never disagree with ownership.</summary>
    public double PowerOf(Faction faction) => Faction.PowerFactor(faction.Theme) * (1 + SystemsOf(faction).Count);

    /// <summary>The faction with <paramref name="factionId"/>; null when there is none.</summary>
    public Faction Find(string factionId) => factionId != null && _byId.TryGetValue(factionId, out var faction) ? faction : null;

    // -- Challenges -------------------------------------------------------------
    // A system moves from one faction to another in stages: a challenger gains a stage at a time (Challenge) and a defender pushes it back (Retreat).
    // Past MaxChallengeStage the challenger takes the system. All of it is kept on the system itself.

    /// <summary>The last stage a challenger can hold; one more step takes the system.</summary>
    public const int MaxChallengeStage = 3;

    /// <summary>
    /// A capital cannot be challenged while its faction owns other systems; when it is the last one it can, and losing it ends the faction.
    /// </summary>
    public bool IsProtected(StarSystemNode node) =>
        OwnerOf(node.SystemId) is { } owner && owner.HomeSystemId == node.SystemId && SystemsOf(owner).Count > 1;

    /// <summary>
    /// Moves <paramref name="challenger"/> forward <paramref name="stages"/> stages on <paramref name="systemId"/>. A different faction that is already challenging it
    /// is pushed back first. Past <see cref="MaxChallengeStage"/> the challenger takes the system. Returns true when it did.
    /// </summary>
    public bool Challenge(Faction challenger, string systemId, int stages = 1)
    {
        var node = _galaxy.FindById(systemId) ?? throw new ArgumentException("That system is not in the galaxy.", nameof(systemId));
        if (node.FactionId == challenger.FactionId)
            return false;

        if (node.ChallengerId != null && node.ChallengerId != challenger.FactionId)
        {
            Retreat(node, stages);
            return false;
        }

        node.ChallengerId = challenger.FactionId;
        node.ChallengeStage += stages;
        if (node.ChallengeStage <= MaxChallengeStage)
            return false;

        Claim(challenger, systemId);
        return true;
    }

    /// <summary>Pushes whoever is challenging <paramref name="node"/> back <paramref name="stages"/> stages; with none left, the challenge is over.</summary>
    public void Retreat(StarSystemNode node, int stages = 1)
    {
        node.ChallengeStage = Math.Max(node.ChallengeStage - stages, 0);
        if (node.ChallengeStage == 0)
            node.ChallengerId = null;
    }

    private static void ClearChallenge(StarSystemNode node)
    {
        node.ChallengerId = null;
        node.ChallengeStage = 0;
    }

    // -- Hostility --------------------------------------------------------------

    /// <summary>Whether two parties (faction ids, or <see cref="Faction.PlayerId"/>) are hostile to each other. Hostility goes both ways.</summary>
    public bool IsHostile(string a, string b) =>
        a != null && b != null && (Find(a)?.HostileFactionIds.Contains(b) == true || Find(b)?.HostileFactionIds.Contains(a) == true);

    /// <summary>Makes <paramref name="faction"/> and <paramref name="targetId"/> (a faction id or <see cref="Faction.PlayerId"/>) hostile to each other. It is listed on <paramref name="faction"/> only; the other side need not list it back. A faction is never hostile to itself. Returns true when that is new.</summary>
    public bool MakeHostile(Faction faction, string targetId) =>
        targetId != null && targetId != faction.FactionId && !IsHostile(faction.FactionId, targetId) && faction.HostileFactionIds.Add(targetId);

    /// <summary>Ends the hostility between <paramref name="faction"/> and <paramref name="targetId"/>.</summary>
    public void MakePeace(Faction faction, string targetId)
    {
        faction.HostileFactionIds.Remove(targetId);
        Find(targetId)?.HostileFactionIds.Remove(faction.FactionId);
    }
}
