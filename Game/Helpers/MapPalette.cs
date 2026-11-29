using System;
using System.Collections.Generic;
using System.Linq;

namespace Strange_Universe.Game.Helpers;

/// <summary>The colours the galaxy map gives to the systems themselves. Faction colours keep clear of them (see <see cref="FactionColors"/>).</summary>
public static class MapPalette
{
    public static readonly Rgba Node = new(160, 180, 210);
    public static readonly Rgba Current = new(80, 220, 120);
    public static readonly Rgba Hover = new(255, 220, 60);
    public static readonly Rgba Selected = new(255, 130, 40);
    public static readonly Rgba Undiscovered = new(50, 60, 80);

    /// <summary>Every colour a faction's colour must not be mistaken for.</summary>
    public static readonly Rgba[] Reserved = { Node, Current, Hover, Selected, Undiscovered };
}

/// <summary>
/// Makes colours for factions, which are unlimited in number: each new colour is bright and as far as can be found from every colour already
/// taken, so factions stay apart on the map for as long as possible, and from <see cref="MapPalette.Reserved"/>, so no faction looks like a selection.
/// </summary>
public static class FactionColors
{
    private const int Candidates = 64;
    private const double MinReservedDistance = 100;

    /// <summary>A new colour for a faction, unlike any of <paramref name="taken"/>.</summary>
    public static Rgba Next(IEnumerable<Rgba> taken, Random random)
    {
        var others = taken.ToList();
        var candidates = Enumerable.Range(0, Candidates)
            .Select(_ => FromHsv(random.NextDouble() * 360, 0.6 + random.NextDouble() * 0.4, 0.85 + random.NextDouble() * 0.15))
            .Where(candidate => !others.Contains(candidate))
            .ToList();

        // Prefer a colour clear of the reserved ones; the farthest from all the others of those.
        var clear = candidates.Where(candidate => MapPalette.Reserved.All(reserved => Distance(candidate, reserved) >= MinReservedDistance)).ToList();
        return (clear.Count > 0 ? clear : candidates).MaxBy(candidate => others.Count == 0 ? 0 : others.Min(other => Distance(candidate, other)));
    }

    /// <summary>How different two colours look: the "redmean" weighting of the RGB distance, which follows the eye better than a plain one.</summary>
    public static double Distance(Rgba a, Rgba b)
    {
        double redMean = (a.R + b.R) / 2.0, dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt((2 + redMean / 256) * dr * dr + 4 * dg * dg + (2 + (255 - redMean) / 256) * db * db);
    }

    private static Rgba FromHsv(double hue, double saturation, double value)
    {
        double chroma = value * saturation;
        double x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        double m = value - chroma;
        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (chroma, x, 0.0),
            1 => (x, chroma, 0.0),
            2 => (0.0, chroma, x),
            3 => (0.0, x, chroma),
            4 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };
        return new Rgba((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
    }
}
