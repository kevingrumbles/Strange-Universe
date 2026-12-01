using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Strange_Universe.Game.Entities;
using Xunit;

namespace Strange_Universe.Tests;

public class PersistenceRoundTripTests
{
    private static string SamplePath =>
        Path.Combine(AppContext.BaseDirectory, "Data", "sample-universe-settings.json");

    [Fact]
    public void Persist_Then_LoadExisting_RoundTrips()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"su-test-{Guid.NewGuid():N}.json");
        try
        {
            var universes = JsonSerializer.Deserialize<List<Universe>>(
                File.ReadAllText(SamplePath), FileSaveService.ReadOptions);

            new FileSaveService(tmp).Save(universes[0]);
            var loaded = new FileSaveService(tmp).LoadAll();

            Assert.Single(loaded);
            Assert.Equal(universes[0].Id, loaded[0].Id);
            Assert.Equal(universes[0].Player.Position, loaded[0].Player.Position);
            Assert.Equal(universes[0].Player.Velocity, loaded[0].Player.Velocity);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

}
