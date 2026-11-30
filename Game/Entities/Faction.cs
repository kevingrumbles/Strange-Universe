using System.Collections.Generic;
using System.Text.Json.Serialization;
using Strange_Universe.Game.Helpers;

namespace Strange_Universe.Game.Entities;

/// <summary>A power that owns star systems. Persisted with the universe, like <see cref="StarSystemNode"/>. Which systems it owns is saved on the systems (<see cref="StarSystemNode.FactionId"/>); change it through <see cref="FactionRegistry.Claim"/>.</summary>
public class Faction
{
    /// <summary>Faction ids are short numbers, counting up from the Imperium (see <see cref="FactionRegistry.NextFactionId"/>).</summary>
    public const string ImperiumId = "1";

    /// <summary>The id of the Player faction, which every universe has (see <see cref="ForPlayers"/>) and the player's ship belongs to by default (see <see cref="ShipParts.Player.FactionIds"/>).</summary>
    public const string PlayerId = "player";

    /// <summary>The Player faction: it owns no systems and takes no part in the universe events, it only gives players a side to be hostile to or friendly with.</summary>
    public static Faction ForPlayers() => new()
    {
        FactionId = PlayerId,
        Name = "Players",
        Theme = FactionTheme.Human,
        MapColor = new Rgba(90, 200, 255),
    };

    public string FactionId { get; set; }
    public string Name { get; set; }

    /// <summary>The faction's character, which shapes how things of its own are named (see <see cref="NameGenerator.GenerateFactionName"/>).</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))] public FactionTheme Theme { get; set; } = FactionTheme.Human;

    public Rgba MapColor { get; set; }

    /// <summary>The id of the faction's home system, one of its owned systems; null while it has not settled one yet (a faction founded in play settles as it grows).</summary>
    public string HomeSystemId { get; set; }

    /// <summary>How readily the faction fights, 0 (never attacks) to <see cref="MaxAggression"/> (warlike). Decided when it is founded and kept; it shapes which sub events the faction rolls (see <c>EventController</c>).</summary>
    public int Aggression { get; set; }

    public const int MaxAggression = 3;

    /// <summary>The ids of the factions this one is hostile to, <see cref="PlayerId"/> among them when it is hostile to players. Its ships treat the ships of those as enemies (see <see cref="ShipParts.Ship.IsEnemyOf"/>). Hostility goes both ways, so the other faction need not list this one back. Change it through <see cref="FactionRegistry"/>.</summary>
    public HashSet<string> HostileFactionIds { get; set; } = new();

    /// <summary>How much the faction's kind adds to its power (see <see cref="FactionRegistry.PowerOf"/>).</summary>
    public static double PowerFactor(FactionTheme theme) => theme switch
    {
        FactionTheme.Corporate => 1.3,
        FactionTheme.Ancient => 1.2,
        FactionTheme.Pirate => 0.8,
        _ => 1.0,
    };

    /// <summary>The aggression a new faction of <paramref name="theme"/> may have, lowest and highest.</summary>
    public static (int Min, int Max) AggressionRange(FactionTheme theme) => theme switch
    {
        FactionTheme.Pirate => (3, 3),
        FactionTheme.Alien => (2, 3),
        FactionTheme.Corporate => (2, 2),
        FactionTheme.Human => (1, 2),
        FactionTheme.Ancient => (1, 1),
        FactionTheme.Republic => (0, 1),
        _ => (1, 2),
    };

    /// <summary>The Imperium of Man, whose home is the system <paramref name="homeSystemId"/> (Sol).</summary>
    public static Faction Imperium(string homeSystemId) => new()
    {
        FactionId = ImperiumId,
        Name = "The Imperium of Man",
        Theme = FactionTheme.Human,
        MapColor = new Rgba(255, 190, 50),
        HomeSystemId = homeSystemId,
        Aggression = 2,
    };
}
