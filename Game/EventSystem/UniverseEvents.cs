using System;
using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.Entities;

namespace Strange_Universe.Game.EventSystem;

// -- Universe events ------------------------------------------------------------------------
// The universe moves on a little whenever the player lands or jumps (Universe.AdvanceUniverse). Each tick every faction takes a turn: it rolls one event from a weighted
// table, a good part of which is Quiet, so a faction does not always do something. Factions spread into unclaimed systems and take systems from each other in stages (see FactionRegistry.Challenge), and
// what stage a system is at (StarSystemNode.Control) shapes what turns up in it.
//
// An event then picks a sub event, a move with weights that depend on the faction's aggression (0 to 3), so factions do not all act alike.
// An attempt against another faction then rolls a last sub event, the resolution, weighted by the power of the two (FactionRegistry.PowerOf).

public partial class EventController
{
    private enum UniverseEventKind { Quiet, Expand, Challenge, Reinforce }

    private enum ExpandMove { Settle, LandGrab, Consolidate }

    private enum ChallengeMove { Posture, Skirmish, Offensive }

    private enum DefenceMove { FallBack, Hold, Counterattack }

    /// <summary>How an attempt against another faction turns out.</summary>
    public enum Resolution { Success, Stalemate, Backfire }

    // The weights of the universe events (not percentages). Quiet is about half of everything.
    public const double QuietWeight = 50, ExpandWeight = 20, ChallengeWeight = 20, ReinforceWeight = 10;

    // The weights of each move by the faction's aggression, 0 to 3.
    private static readonly (ExpandMove Move, double[] Weights)[] ExpandMoves =
    {
        (ExpandMove.Settle, new[] { 10d, 8, 5, 2 }),
        (ExpandMove.LandGrab, new[] { 0d, 2, 5, 8 }),
        (ExpandMove.Consolidate, new[] { 4d, 2, 1, 0 }),
    };

    private static readonly (ChallengeMove Move, double[] Weights)[] ChallengeMoves =
    {
        (ChallengeMove.Posture, new[] { 0d, 6, 2, 1 }),
        (ChallengeMove.Skirmish, new[] { 0d, 4, 6, 4 }),
        (ChallengeMove.Offensive, new[] { 0d, 0, 2, 6 }),
    };

    private static readonly (DefenceMove Move, double[] Weights)[] DefenceMoves =
    {
        (DefenceMove.FallBack, new[] { 4d, 2, 0, 0 }),
        (DefenceMove.Hold, new[] { 6d, 8, 6, 4 }),
        (DefenceMove.Counterattack, new[] { 0d, 0, 3, 6 }),
    };

    /// <summary>How likely a faction is to be the one that starts a challenge, by aggression. Peaceful factions never are.</summary>
    private static readonly double[] AggressorWeights = { 0, 1, 3, 6 };

    private static double AggressorWeight(Faction faction) => AggressorWeights[Math.Clamp(faction.Aggression, 0, Faction.MaxAggression)];

    /// <summary>The weights of <paramref name="moves"/> for a faction of <paramref name="aggression"/>, leaving out the ones that cannot happen.</summary>
    private static IEnumerable<(T Move, double Weight)> WeightsFor<T>(IEnumerable<(T Move, double[] Weights)> moves, int aggression, Func<T, bool> possible) =>
        moves.Where(move => possible(move.Move)).Select(move => (move.Move, move.Weights[Math.Clamp(aggression, 0, Faction.MaxAggression)]));

    /// <summary>The weights of the three outcomes of an attempt by a faction of power <paramref name="attacker"/> against one of <paramref name="defender"/>: even power succeeds 40%, stalls 30%, backfires 30%.</summary>
    public static (double Success, double Stalemate, double Backfire) ResolutionWeights(double attacker, double defender)
    {
        double ratio = Math.Clamp(attacker / defender, 0.25, 4);
        return (40 * ratio, 30, 30 / ratio);
    }

    private FactionRegistry Registry => _universe.FactionRegistry;

    private StarSystemNode NodeOf(string systemId) => _universe.Galaxy.FindById(systemId);

    private List<StarSystemNode> OwnedBy(Faction faction) => Registry.SystemsOf(faction).Select(NodeOf).Where(node => node != null).ToList();

    /// <summary>The systems next to any of <paramref name="systems"/>, none of them one of those.</summary>
    private List<StarSystemNode> Beyond(List<StarSystemNode> systems) =>
        systems.SelectMany(node => node.SystemConnectionIds).Distinct().Select(NodeOf).Where(node => node != null && !systems.Contains(node)).ToList();

    /// <summary>Logs a universe event, and shows it on the HUD when <paramref name="node"/>, where it happens, has been discovered.</summary>
    private void Announce(StarSystemNode node, string message)
    {
        _universe.Log(message);
        if (node.Discovered)
            _universe.Post(message);
    }

    /// <summary>One step of the universe: every faction takes a turn. Called when the player lands or jumps.</summary>
    public void UniverseEvent()
    {
        foreach (var faction in _universe.Factions.ToList())
            FactionEvent(faction);
    }

    /// <summary>One faction's turn: it rolls one event from the table, out of the ones open to it. A faction with no systems has none, so it never acts.</summary>
    public void FactionEvent(Faction faction)
    {
        var options = new List<(UniverseEventKind Kind, double Weight)> { (UniverseEventKind.Quiet, QuietWeight) };
        if (UnclaimedBeside(faction).Count > 0) options.Add((UniverseEventKind.Expand, ExpandWeight * FactionGrowthChanceFor(Registry.SystemsOf(faction).Count) / FactionGrowthChance)); // the bigger it is, the less often
        if (CanChallenge(faction)) options.Add((UniverseEventKind.Challenge, ChallengeWeight * AggressorWeight(faction) / AggressorWeights.Max()));
        if (ContestedSystems(faction).Count > 0) options.Add((UniverseEventKind.Reinforce, ReinforceWeight));

        switch (Pick(options))
        {
            case UniverseEventKind.Expand: ExpandEvent(faction); break;
            case UniverseEventKind.Challenge: ChallengeEvent(faction); break;
            case UniverseEventKind.Reinforce: ReinforceEvent(faction); break;
        }
    }

    /// <summary>A faction's attempt took <paramref name="node"/>: it may settle a home, and a faction that lost its last system is finished.</summary>
    private void Captured(Faction taker, Faction previousOwner, StarSystemNode node)
    {
        Announce(node, previousOwner == null ? $"{taker.Name} has settled {node.Name}." : $"{taker.Name} has taken {node.Name} from {previousOwner.Name}.");
        SettleFactionHome(taker);
        if (previousOwner != null && Registry.SystemsOf(previousOwner).Count == 0)
        {
            _universe.Log($"{previousOwner.Name} has fallen.");
            _universe.Post($"{previousOwner.Name} has fallen.");
        }
    }

    /// <summary>Moves <paramref name="faction"/> forward on <paramref name="node"/>, and deals with it if that takes the system.</summary>
    private void Advance(Faction faction, StarSystemNode node, int stages = 1)
    {
        var previousOwner = Registry.OwnerOf(node.SystemId);
        if (Registry.Challenge(faction, node.SystemId, stages))
            Captured(faction, previousOwner, node);
    }

    // -- Resolution ---------------------------------------------------------------------------

    /// <summary>The last sub event of an attempt against another faction: whether it works, stalls or backfires, by the power of the two.</summary>
    public Resolution Resolve(Faction attacker, Faction defender)
    {
        var (success, stalemate, backfire) = ResolutionWeights(Registry.PowerOf(attacker), Registry.PowerOf(defender));
        return Pick(new[] { (Resolution.Success, success), (Resolution.Stalemate, stalemate), (Resolution.Backfire, backfire) });
    }

    // -- Expand -------------------------------------------------------------------------------

    /// <summary>The unclaimed systems next to <paramref name="faction"/>'s own.</summary>
    private List<StarSystemNode> UnclaimedBeside(Faction faction) => Beyond(OwnedBy(faction)).Where(node => node.FactionId == null).ToList();

    /// <summary>Of those, the ones no other faction borders.</summary>
    private List<StarSystemNode> QuietCorners(Faction faction) => UnclaimedBeside(faction).Where(node => NeighbourOwners(node).All(owner => owner == faction)).ToList();

    /// <summary>A faction spreads into the unclaimed systems beside it, one stage at a time.</summary>
    public void ExpandEvent(Faction faction)
    {
        if (UnclaimedBeside(faction).Count == 0) return;

        bool Possible(ExpandMove move) => move != ExpandMove.Settle || QuietCorners(faction).Count > 0;

        switch (Pick(WeightsFor(ExpandMoves, faction.Aggression, Possible)))
        {
            case ExpandMove.Settle: Settle(faction); break;
            case ExpandMove.LandGrab: LandGrab(faction); break;
        }
    }

    /// <summary>Expand into an unclaimed system that no rival borders.</summary>
    public void Settle(Faction faction) => Advance(faction, QuietCorners(faction).RandomOne(_random));

    /// <summary>Expand into any unclaimed system beside the faction, even one a rival borders.</summary>
    public void LandGrab(Faction faction) => Advance(faction, UnclaimedBeside(faction).RandomOne(_random));

    // -- Challenge ----------------------------------------------------------------------------

    /// <summary>The systems of other factions next to <paramref name="faction"/>'s own that it could challenge: not a capital with others behind it.</summary>
    private List<StarSystemNode> Targets(Faction faction) =>
        Beyond(OwnedBy(faction)).Where(node => node.FactionId != null && node.FactionId != faction.FactionId && !Registry.IsProtected(node)).ToList();

    /// <summary>The targets a faction goes for: the cautious only go for a system that is already under pressure.</summary>
    private List<StarSystemNode> TargetsFor(Faction faction) =>
        faction.Aggression <= 1 ? Targets(faction).Where(node => node.ChallengeStage > 0).ToList() : Targets(faction);

    /// <summary>Whether <paramref name="faction"/> is aggressive enough to start a challenge (the peaceful never do) and has a neighbour to start it on.</summary>
    private bool CanChallenge(Faction faction) => AggressorWeight(faction) > 0 && Targets(faction).Count > 0;

    /// <summary>An aggressive faction moves on a neighbour; how it goes about it is a sub event of its own.</summary>
    public void ChallengeEvent(Faction faction)
    {
        if (!CanChallenge(faction)) return;

        var targets = TargetsFor(faction);
        bool Possible(ChallengeMove move) => move == ChallengeMove.Posture || targets.Count > 0;

        var move = Pick(WeightsFor(ChallengeMoves, faction.Aggression, Possible));
        var target = Pick((targets.Count > 0 ? targets : Targets(faction)).Select(node => (node, 1d + node.ChallengeStage))); // a system already under pressure draws the most
        switch (move)
        {
            case ChallengeMove.Posture: Posture(faction, target); break;
            case ChallengeMove.Skirmish: Skirmish(faction, target); break;
            case ChallengeMove.Offensive: Offensive(faction, target); break;
        }
    }

    /// <summary>Forces mass near <paramref name="target"/>, and nothing else happens.</summary>
    public void Posture(Faction attacker, StarSystemNode target) =>
        Announce(target, $"{attacker.Name} is massing forces near {target.Name}.");

    /// <summary>A small attack: if it works, the challenge moves one stage.</summary>
    public void Skirmish(Faction attacker, StarSystemNode target) => Attack(attacker, target, 1, "skirmish");

    /// <summary>A big attack: if it works, the challenge moves two stages.</summary>
    public void Offensive(Faction attacker, StarSystemNode target) => Attack(attacker, target, 2, "offensive");

    /// <summary>An attack on another faction's system makes the two factions hostile to each other, whatever comes of it, and so their ships (see <see cref="Faction.HostileFactionIds"/>).</summary>
    private void DeclareWar(Faction attacker, Faction defender, StarSystemNode where)
    {
        if (Registry.MakeHostile(attacker, defender.FactionId))
            Announce(where, $"{attacker.Name} and {defender.Name} are now at war.");
    }

    private void Attack(Faction attacker, StarSystemNode target, int stages, string kind)
    {
        var defender = Registry.OwnerOf(target.SystemId);
        DeclareWar(attacker, defender, target);
        switch (Resolve(attacker, defender))
        {
            case Resolution.Success:
                Announce(target, $"{attacker.Name} presses a {kind} on {target.Name}.");
                Advance(attacker, target, stages);
                break;
            case Resolution.Stalemate:
                Announce(target, $"{defender.Name} holds {target.Name} against a {kind} by {attacker.Name}.");
                break;
            default:
                if (target.ChallengerId == attacker.FactionId)
                    Registry.Retreat(target);
                Announce(target, $"A {kind} by {attacker.Name} on {target.Name} has failed.");
                break;
        }
    }

    // -- Reinforce ----------------------------------------------------------------------------

    /// <summary>The systems <paramref name="defender"/> owns that have a challenger on them.</summary>
    private List<StarSystemNode> ContestedSystems(Faction defender) => OwnedBy(defender).Where(node => node.ChallengerId != null && node.ChallengeStage > 0).ToList();

    /// <summary>The challenger's systems the defender could hit back at: beside its own, and not a capital with others behind it.</summary>
    private List<StarSystemNode> Strikes(Faction defender, Faction challenger) => Targets(defender).Where(node => node.FactionId == challenger.FactionId).ToList();

    /// <summary>A faction answers a challenge on one of its systems. How, is a sub event by its aggression.</summary>
    public void ReinforceEvent(Faction defender)
    {
        var contested = ContestedSystems(defender);
        if (contested.Count == 0) return;

        var node = Pick(contested.Select(candidate => (candidate, (double)candidate.ChallengeStage))); // the closer to falling, the more urgent
        var challenger = Registry.Find(node.ChallengerId);
        if (challenger == null) return;

        var strikes = Strikes(defender, challenger);
        bool Possible(DefenceMove move) => move != DefenceMove.Counterattack || strikes.Count > 0;

        switch (Pick(WeightsFor(DefenceMoves, defender.Aggression, Possible)))
        {
            case DefenceMove.FallBack: FallBack(node); break;
            case DefenceMove.Hold: Hold(defender, node); break;
            case DefenceMove.Counterattack: Counterattack(defender, node, strikes.RandomOne(_random)); break;
        }
    }

    /// <summary>The defender gives ground: the challenger gains a stage, without a roll.</summary>
    public void FallBack(StarSystemNode node)
    {
        var challenger = Registry.Find(node.ChallengerId);
        if (challenger == null) return;

        Announce(node, $"{Registry.OwnerOf(node.SystemId)?.Name} is giving ground on {node.Name}.");
        Advance(challenger, node);
    }

    /// <summary>The defender digs in: if it works, the challenger loses a stage; if it backfires, it gains one.</summary>
    public void Hold(Faction defender, StarSystemNode node)
    {
        var challenger = Registry.Find(node.ChallengerId);
        if (challenger == null) return;

        switch (Resolve(defender, challenger))
        {
            case Resolution.Success:
                Registry.Retreat(node);
                Announce(node, $"{defender.Name} has pushed {challenger.Name} back on {node.Name}.");
                break;
            case Resolution.Backfire:
                Announce(node, $"{defender.Name}'s defence of {node.Name} has faltered.");
                Advance(challenger, node);
                break;
        }
    }

    /// <summary>The defender strikes back: if it works, the challenger loses a stage here and the defender gains one on <paramref name="strike"/>; if it backfires, the challenger gains one here.</summary>
    public void Counterattack(Faction defender, StarSystemNode node, StarSystemNode strike)
    {
        var challenger = Registry.Find(node.ChallengerId);
        if (challenger == null) return;

        switch (Resolve(defender, challenger))
        {
            case Resolution.Success:
                Registry.Retreat(node);
                Announce(node, $"{defender.Name} has struck back at {challenger.Name} from {node.Name}.");
                Advance(defender, strike);
                break;
            case Resolution.Backfire:
                Announce(node, $"{defender.Name}'s counterattack from {node.Name} has failed.");
                Advance(challenger, node);
                break;
        }
    }
}

internal static class RandomExtensions
{
    internal static T RandomOne<T>(this IList<T> items, Random random) => items[random.Next(items.Count)];
}
