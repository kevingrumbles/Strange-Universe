using Microsoft.Xna.Framework.Content;
using Strange_Universe.Game.Components;
using Strange_Universe.Game.NavSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Strange_Universe.Game.Components.ShipComponents;

namespace Strange_Universe.Game.Entities.ShipParts;

/// <summary>
/// Nonplayer-controlled ship. Inherits shared ship functionality from Ship base class.
/// AI behavior is managed internally through a behavior strategy and activities.
/// </summary>
public class Nonplayer : Ship
{
    /// <summary>
    /// Marks this NPC for removal from the system (e.g., after jumping out).
    /// </summary>
    [JsonIgnore] public bool Remove { get; set; }

    /// <summary>The id of the faction this ship serves (see <see cref="Faction.FactionId"/>); null for a ship of no faction, such as a pirate or an independent. Set when the ship is spawned.</summary>
    public string FactionId { get; set; }

    [JsonIgnore] public override IEnumerable<string> Affiliations => FactionId == null ? Array.Empty<string>() : new[] { FactionId };


    /// <param name="shipType">The ship type, which gives the ship its default loadout. A new Shuttle when not given.</param>
    public Nonplayer(string npcId, ShipStats shipType = null, string npcName = "NPC", bool jumpSpawn = false) : base(npcName, shipType ?? new Shuttle())
    {
        Id = npcId;
        Credits = RollCredits(npcId, ShipType.TypicalCredits);
        if (jumpSpawn)
        {
            EnqueueNavTask(new JumpTask(this, startPhase: JumpTask.Phase.SystemTranslation));
        }
        else
        {
            EnqueueNavTask(new SpawnTask(this));
        }
    }

    /// <summary>
    /// An NPC's credits: between half and one and a half times the ship type's typical amount, rolled from its id so the same NPC always has the
    /// same amount.
    /// </summary>
    private static int RollCredits(string npcId, int typicalCredits)
    {
        var rng = new Random(ProceduralHelpers.SeedHash($"{npcId}_credits"));
        return (int)Math.Round(typicalCredits * (0.5 + rng.NextDouble()));
    }

    /// <summary>Used by System.Text.Json when loading a saved universe.</summary>
    [JsonConstructor]
    public Nonplayer() : base()
    {
    }

    /// <summary>Flags the attacker as hostile and puts the navigator on alert (see <see cref="AlertTask"/>).</summary>
    protected override void OnAttacked(Ship attacker)
    {
        if (attacker == null || ReferenceEquals(attacker, this)) return;

        MarkHostile(attacker);
        Navigator.RaiseAlert();
    }

    /// <summary>How often, in seconds, a ship of a faction looks for its faction's enemies.</summary>
    public const float EnemyScanInterval = 0.5f;

    private float _secondsToEnemyScan;

    public new void Update(float deltaTime)
    {
        _secondsToEnemyScan -= deltaTime;
        if (_secondsToEnemyScan <= 0f)
        {
            _secondsToEnemyScan = EnemyScanInterval;
            LookForEnemies();
        }

        base.Update(deltaTime);
    }

    /// <summary>A raider is hostile to every ship that is not of its own faction (see <see cref="IsEnemyOf"/>). Set for the ships of a raiding party.</summary>
    public bool IsRaider { get; set; }

    public override bool IsEnemyOf(Ship other) =>
        base.IsEnemyOf(other) || (IsRaider && other != null && !ReferenceEquals(other, this) && (FactionId == null || !other.Affiliations.Contains(FactionId)));

    /// <summary>
    /// Treats every ship in the system that is an enemy of this one (see <see cref="Ship.IsEnemyOf"/>), or has flagged this ship as hostile (see <see cref="Ship.Hostiles"/>),
    /// exactly as if it had shot this ship: flags it hostile and raises the alert (see <see cref="OnAttacked"/>).
    /// </summary>
    private void LookForEnemies()
    {
        if (StarSystem == null)
            return;

        foreach (var ship in StarSystem.AllShips())
        {
            if (!ship.IsDestroyed && ship is not Nonplayer { Remove: true } && (ship.Hostiles.Contains(this) || IsEnemyOf(ship)))
                OnAttacked(ship);
        }
    }
}
