using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Strange_Universe.Game.Entities;

/// <summary>What kind of system a star system is, decided when it is created (see <c>EventController.StarSystemSpawnEvent</c>). It shapes how the system is generated.</summary>
public enum SystemType
{
    /// <summary>An ordinary system.</summary>
    Standard,

    /// <summary>A rich, well connected hub: at least five planets and three connections.</summary>
    Core,

    /// <summary>Nothing in it: no planets and no asteroids.</summary>
    Empty,
}

/// <summary>How firmly a system is held, or how far a challenger has got with it.</summary>
public enum SystemControl
{
    /// <summary>Nobody owns it and nobody is pushing in.</summary>
    Unclaimed,

    /// <summary>Owned and not challenged.</summary>
    Secure,

    /// <summary>A challenger has made a first move.</summary>
    Pressured,

    /// <summary>The challenger is well established.</summary>
    Contested,

    /// <summary>One more step and the challenger takes it.</summary>
    Falling,
}

public class StarSystemNode
{
    public string SystemId { get; set; }
    public HashSet<string> SystemConnectionIds { get; set; } = new();
    public string Name { get; set; }
    public Vector2 GalaxyPosition { get; set; }
    public bool Discovered { get; set; } = false;
    [JsonConverter(typeof(JsonStringEnumConverter))] public SystemType SystemType { get; set; } = SystemType.Standard;

    /// <summary>The id of the faction that owns the system; null when it is unclaimed. The only place ownership is saved, so a system cannot have two owners; read and change it through <see cref="FactionRegistry"/>.</summary>
    public string FactionId { get; set; }

    /// <summary>The faction pushing into this system, with <see cref="ChallengeStage"/> saying how far it has got: it is expanding into an unclaimed system or attacking an owned one. Null when nobody is. Change it through <see cref="FactionRegistry"/>.</summary>
    public string ChallengerId { get; set; }

    /// <summary>How far the challenger has got, 0 to <see cref="FactionRegistry.MaxChallengeStage"/>. Moving past the last stage gives the system to the challenger.</summary>
    public int ChallengeStage { get; set; }

    /// <summary>The state of the system's ownership, from <see cref="ChallengeStage"/>. It shapes what appears in the system.</summary>
    [JsonIgnore] public SystemControl Control => ChallengerId == null
        ? (FactionId == null ? SystemControl.Unclaimed : SystemControl.Secure)
        : ChallengeStage switch { <= 1 => SystemControl.Pressured, 2 => SystemControl.Contested, _ => SystemControl.Falling };

    /// <summary>Name of the starting system; its layout is hand-tuned.</summary>
    public const string HomeName = "Sol";

    /// <summary>True for the starting system. Derived from the name, so it is not serialized.</summary>
    [JsonIgnore] public bool IsHome => Name == HomeName;
    [JsonIgnore] public string DisplayName
    {
        get
        {
            return (Name is null || !Discovered) ? "Undiscovered" : Name;
        }
    }

    public StarSystemNode() { }
    public StarSystemNode(string seed, Vector2 position, StarSystemNode backConnection = null, IReadOnlyList<StarSystemNode> existingNodes = null)
    {
        Name = NameGenerator.GetStarSystemName(seed, existingNodes);
        SystemId = $"{seed}_{Name}";
        GalaxyPosition = position;

        if (backConnection != null)
        {
            SystemConnectionIds.Add(backConnection.SystemId);
        }
    }
}
