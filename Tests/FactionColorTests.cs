using System;
using System.Collections.Generic;
using System.Linq;
using Strange_Universe.Game.Helpers;
using Xunit;

namespace Strange_Universe.Tests;

public class FactionColorTests
{
    private static List<Rgba> Make(int count, int seed = 5)
    {
        var colors = new List<Rgba>();
        var random = new Random(seed);
        for (int i = 0; i < count; i++)
            colors.Add(FactionColors.Next(colors, random));
        return colors;
    }

    [Fact]
    public void ThereIsNoLimit_AndNoColourIsEverUsedTwice()
    {
        var colors = Make(400);

        Assert.Equal(400, colors.Distinct().Count());
    }

    [Fact]
    public void TheFirstColours_AreFarApart()
    {
        var colors = Make(40);

        for (int i = 0; i < colors.Count; i++)
            for (int j = i + 1; j < colors.Count; j++)
                Assert.True(FactionColors.Distance(colors[i], colors[j]) >= 40, $"{colors[i]} and {colors[j]} are too alike");
    }

    [Fact]
    public void FactionColours_AreBright_AndNeverLookLikeASystemColour()
    {
        foreach (var color in Make(300))
        {
            Assert.True(Math.Max(color.R, Math.Max(color.G, color.B)) >= 215, $"{color} is dull");
            Assert.All(MapPalette.Reserved, reserved => Assert.True(FactionColors.Distance(color, reserved) >= 100, $"{color} is too like {reserved}"));
        }
    }

    [Fact]
    public void ANewColour_KeepsAwayFromTheOnesAlreadyTaken()
    {
        var taken = new[] { new Rgba(255, 190, 50) }; // the Imperium
        var random = new Random(1);

        for (int i = 0; i < 50; i++)
            Assert.True(FactionColors.Distance(FactionColors.Next(taken, random), taken[0]) > 60);
    }
}
