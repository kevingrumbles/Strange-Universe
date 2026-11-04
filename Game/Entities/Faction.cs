using System.Collections.Generic;
using Strange_Universe.Game.Helpers;

namespace Strange_Universe.Game.Entities;

/// <summary>A power that owns star systems. Persisted with the universe, like <see cref="StarSystemNode"/>. Change who owns what through <see cref="FactionRegistry.Claim"/>.</summary>
public class Faction
{
    public const string ImperiumId = "imperium_of_man";

    public string FactionId { get; set; }
    public string Name { get; set; }
    public Rgba MapColor { get; set; }

    /// <summary>The id of the system the faction began in. It is always one of <see cref="OwnedSystemIds"/>.</summary>
    public string HomeSystemId { get; set; }

    /// <summary>The ids of the systems the faction owns now.</summary>
    public HashSet<string> OwnedSystemIds { get; set; } = new();

    /// <summary>The Imperium of Man, whose home is the system <paramref name="homeSystemId"/> (Sol).</summary>
    public static Faction Imperium(string homeSystemId) => new()
    {
        FactionId = ImperiumId,
        Name = "The Imperium of Man",
        MapColor = new Rgba(176, 140, 50),
        HomeSystemId = homeSystemId,
        OwnedSystemIds = { homeSystemId },
    };
}
