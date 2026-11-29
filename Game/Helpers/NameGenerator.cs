using System;
using System.Text;

namespace Strange_Universe;

public enum FactionTheme
{
    Human,
    Corporate,
    Republic,
    Pirate,
    Ancient,
    Alien
}

public enum CelestialNameType
{
    Star,
    System,
    Planet
}

/// <summary>Procedural names for stars, systems, planets and factions.</summary>
public static class NameGenerator
{
    /// <summary>
    /// A name for a faction of <paramref name="theme"/>: a themed name (<paramref name="baseName"/>, which is usually a system the faction began in, or else
    /// one made like a system's) set in a title of the theme's kind, such as "Republic of Aurelia", "Vx-14 Industries" or "The Black Rock Brotherhood".
    /// </summary>
    public static string GenerateFactionName(FactionTheme theme, string baseName = null, Random random = null)
    {
        random ??= Random.Shared;
        baseName ??= GenerateCelestialName(CelestialNameType.System, theme, random);

        string[] titles = theme switch
        {
            FactionTheme.Human => ["{0} Union", "{0} Combine", "{0} Dominion", "The {0} League", "{0} Accord", "{0} Concord", "The {0} Collective"],
            FactionTheme.Corporate => ["{0} Industries", "{0} Holdings", "{0} Consortium", "{0} Logistics", "{0} Dynamics", "{0} & Partners"],
            FactionTheme.Republic => ["Republic of {0}", "The {0} Senate", "{0} Commonwealth", "Free State of {0}", "The {0} Assembly"],
            FactionTheme.Pirate => ["{0} Raiders", "The {0} Brotherhood", "{0} Reavers", "The {0} Corsairs", "{0} Marauders"],
            FactionTheme.Ancient => ["The {0} Remnant", "The {0} Covenant", "{0} Eternal", "Order of {0}", "The {0} Conclave"],
            _ => ["{0} Hive", "The {0} Swarm", "{0} Brood", "The {0} Choir", "{0} Ascendancy"],
        };
        return string.Format(titles[random.Next(titles.Length)], baseName);
    }

    public static string GetStarSystemName(string seed, System.Collections.Generic.IReadOnlyList<Strange_Universe.Game.Entities.StarSystemNode> existingNodes = null, FactionTheme faction = FactionTheme.Human)
    {
        Random universeRng = new Random(ProceduralHelpers.SeedHash(seed));
        string name = "Sol";
        if (existingNodes?.Count > 0)
        {
            while (name is null || System.Linq.Enumerable.Any(existingNodes, s => s.Name == name))
            {
                name = GenerateCelestialName(CelestialNameType.System, faction, universeRng);
            }
        }
        return name;
    }

    public static string GenerateCelestialName(CelestialNameType type, FactionTheme faction = FactionTheme.Human, Random random = null)
    {
        random ??= Random.Shared;

        string[] starts;
        string[] middles;
        string[] ends;

        switch (faction)
        {
            case FactionTheme.Human:
                starts = ["Al", "Ar", "Bel", "Cal", "Dal", "El", "Far", "Gal", "Hel", "Kel", "Nor", "Tal", "Val", "West", "East", "New"];
                middles = ["a", "e", "i", "o", "u", "ae", "ia", "or", "an", "el", "er", "is"];
                ends = ["on", "ar", "us", "ia", " Prime", " Reach", " Point", " Haven", " Gate"];
                break;

            case FactionTheme.Corporate:
                starts = ["VX", "TR", "AX", "NT", "PR", "Sigma", "Nova", "Omni", "Core", "Helix"];
                middles = ["-", "-", "-", "-", ""];
                ends = [
                    random.Next(10,999).ToString(),
                    $"{random.Next(1,99)}A",
                    $"{random.Next(1,99)}X",
                    "Station",
                    "Hub"
                ];
                break;

            case FactionTheme.Republic:
                starts = ["Aure", "Celes", "Imper", "Prae", "Victo", "Roma", "Solar", "Nova"];
                middles = ["a", "e", "i", "o", "or", "an", "ae"];
                ends = ["ius", "ium", "is", "a", "or", " Prime", " Secundus", " Tertius"];
                break;

            case FactionTheme.Pirate:
                starts = ["Black", "Dead", "Red", "Skull", "Broken", "Rag", "Scar", "Rust"];
                middles = [" "];
                ends = ["Rock", "Reach", "Cove", "Drift", "Haven", "Hole", "Nest"];
                break;

            case FactionTheme.Ancient:
                starts = ["Xa", "Qa", "Ul", "Vor", "Tha", "Esh", "Yth", "Zor"];
                middles = ["ae", "io", "ua", "yth", "esh", "or", "il", "an"];
                ends = ["os", "eth", "uun", "aar", "is", "yx", "oth"];
                break;

            default: // Alien
                starts = ["Zh", "Kr", "Vr", "Xe", "Qo", "Ss", "Th", "Ch"];
                middles = ["aa", "ii", "uu", "ae", "oa", "yx", "ith", "orr"];
                ends = ["q", "th", "k", "x", "ss", "rr", "n", "m"];
                break;
        }

        string name;

        if (faction == FactionTheme.Corporate)
        {
            name = $"{starts[random.Next(starts.Length)]}{middles[random.Next(middles.Length)]}{ends[random.Next(ends.Length)]}";
        }
        else
        {
            var sb = new StringBuilder();

            sb.Append(starts[random.Next(starts.Length)]);

            int syllables = random.Next(1, 3);

            for (int i = 0; i < syllables; i++)
                sb.Append(middles[random.Next(middles.Length)]);

            sb.Append(ends[random.Next(ends.Length)]);

            name = sb.ToString();
        }

        switch (type)
        {
            case CelestialNameType.Star:
                if (random.NextDouble() < 0.25)
                    name += " " + (char)('A' + random.Next(26));
                break;

            case CelestialNameType.System:
                // Systems use the generated name directly.
                break;

            case CelestialNameType.Planet:
                if (random.NextDouble() < 0.60)
                {
                    string[] suffixes =
                    [
                        " I"," II"," III"," IV"," V"," VI",
                        " Alpha"," Beta"," Gamma"," Delta"
                    ];

                    name += suffixes[random.Next(suffixes.Length)];
                }
                break;
        }

        return name;
    }
}
