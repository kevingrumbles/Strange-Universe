using System;
using System.Linq;
using Xunit;

namespace Strange_Universe.Tests;

public class FactionNameTests
{

    private static readonly string[][] TitleWords =
    {
        new[] { "Union", "Combine", "Dominion", "League", "Accord", "Concord", "Collective" },   // Human
        new[] { "Industries", "Holdings", "Consortium", "Logistics", "Dynamics", "Partners" },   // Corporate
        new[] { "Republic", "Senate", "Commonwealth", "Free State", "Assembly" },                // Republic
        new[] { "Raiders", "Brotherhood", "Reavers", "Corsairs", "Marauders" },                  // Pirate
        new[] { "Remnant", "Covenant", "Eternal", "Order of", "Conclave" },                      // Ancient
        new[] { "Hive", "Swarm", "Brood", "Choir", "Ascendancy" },                               // Alien
    };

    [Fact]
    public void FactionNames_AreBuiltFromTheBaseNameAndATitleOfTheThemesKind()
    {
        var rng = new Random(7);
        foreach (FactionTheme theme in Enum.GetValues<FactionTheme>())
            for (int i = 0; i < 30; i++)
            {
                string name = NameGenerator.GenerateFactionName(theme, "Calaor", rng);

                Assert.Contains("Calaor", name);
                Assert.Contains(TitleWords[(int)theme], word => name.Contains(word));
            }
    }

    [Fact]
    public void FactionNames_WithNoBaseName_UseANameInTheThemesOwnStyle()
    {
        var name = NameGenerator.GenerateFactionName(FactionTheme.Pirate, random: new Random(3));

        Assert.Contains(TitleWords[(int)FactionTheme.Pirate], word => name.Contains(word));
        Assert.Contains(new[] { "Black", "Dead", "Red", "Skull", "Broken", "Rag", "Scar", "Rust" }, start => name.Contains(start)); // a pirate system name
    }

    [Fact]
    public void FactionNames_SameSeed_SameName_AndTheyVary()
    {
        string Make(int seed) => NameGenerator.GenerateFactionName(FactionTheme.Human, random: new Random(seed));

        Assert.Equal(Make(11), Make(11));
        Assert.True(Enumerable.Range(0, 20).Select(Make).Distinct().Count() > 10);
    }
}
