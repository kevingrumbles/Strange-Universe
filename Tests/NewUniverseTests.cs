using Strange_Universe.Game.Components;
using System;
using System.IO;
using System.Linq;
using Strange_Universe.Game.Entities;
using Strange_Universe.Tests.Fakes;
using Xunit;
using Strange_Universe.Game.Components.ShipComponents;
using Strange_Universe.Game.Entities.ShipParts;

namespace Strange_Universe.Tests;

/// <summary>A new universe is saved the moment it is created.</summary>
public class NewUniverseTests
{
    private static string TempPath() => Path.Combine(Path.GetTempPath(), $"su-new-{Guid.NewGuid():N}.json");

    [Fact]
    public void CreateUniverse_IsOnDisk_Immediately()
    {
        string path = TempPath();
        try
        {
            var saves = new FileSaveService(path);
            var list = saves.LoadAll();

            var created = saves.CreateUniverse(list, "  My Universe  ");

            Assert.Contains(created, list);
            var onDisk = new FileSaveService(path).LoadAll().Single(); // a fresh read of the file, as after a restart
            Assert.Equal(created.Id, onDisk.Id);
            Assert.Equal("My Universe", onDisk.Name);
            Assert.Equal(created.Seed, onDisk.Seed);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    // -- the spawn point ----------------------------------------------------

}
