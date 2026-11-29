using System.Text.Json.Serialization;
using Strange_Universe.Game.Helpers;

namespace Strange_Universe.Game.Entities;

/// <summary>A power that owns star systems. Persisted with the universe, like <see cref="StarSystemNode"/>. Which systems it owns is saved on the systems (<see cref="StarSystemNode.FactionId"/>); change it through <see cref="FactionRegistry.Claim"/>.</summary>
public class Faction
{
    /// <summary>Faction ids are short numbers, counting up from the Imperium (see <see cref="FactionRegistry.NextFactionId"/>).</summary>
    public const string ImperiumId = "1";

    public string FactionId { get; set; }
    public string Name { get; set; }

    /// <summary>The faction's character, which shapes how things of its own are named (see <see cref="NameGenerator.GenerateFactionName"/>).</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))] public FactionTheme Theme { get; set; } = FactionTheme.Human;

    public Rgba MapColor { get; set; }

    /// <summary>The id of the faction's home system, one of its owned systems; null while it has not settled one yet (a faction founded in play settles as it grows).</summary>
    public string HomeSystemId { get; set; }

    /// <summary>The Imperium of Man, whose home is the system <paramref name="homeSystemId"/> (Sol).</summary>
    public static Faction Imperium(string homeSystemId) => new()
    {
        FactionId = ImperiumId,
        Name = "The Imperium of Man",
        Theme = FactionTheme.Human,
        MapColor = new Rgba(255, 190, 50),
        HomeSystemId = homeSystemId,
    };
}
