using System;
using System.IO;
using System.Linq;
using Strange_Universe.Game.Entities;
using Strange_Universe.Game.Helpers;
using Xunit;

namespace Strange_Universe.Tests;

/// <summary>The universe log file: universe events and system discoveries go in it, and it keeps to a limited size.</summary>
public sealed class UniverseLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "su-log-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string[] Lines(Universe universe) => File.ReadAllLines(Path.Combine(_dir, $"universe-{universe.Id}.log"));

    [Fact]
    public void OnceThereAreMoreThanTheMostEntries_TheOldestAreDropped()
    {
        string path = Path.Combine(_dir, "log.txt");
        var log = new UniverseLog(path);

        for (int i = 1; i <= UniverseLog.MaxEntries; i++) log.Add(i, $"event {i}");
        Assert.Equal(UniverseLog.MaxEntries, File.ReadAllLines(path).Length);

        log.Add(UniverseLog.MaxEntries + 1, "the last");

        var lines = File.ReadAllLines(path);
        Assert.Equal(UniverseLog.KeptEntries, lines.Length);
        Assert.EndsWith("the last", lines[^1]);
        Assert.DoesNotContain(lines, line => line.EndsWith(": event 1"));
    }

    [Fact]
    public void ADiscovery_AndEveryUniverseEvent_IsLogged_ButNotWhatHappensInASystem()
    {
        using var universe = new Universe("Test");
        universe.Settings.LogDirectory = _dir;
        universe.Generate(null);

        for (int i = 0; i < 50; i++) universe.AdvanceUniverse();
        universe.EventController.RandomSystemEvent(universe.ActiveStarSystem, 1_000_000f); // a merchant, scout or raid: a system event

        var lines = Lines(universe);
        Assert.Contains(lines, line => line.Contains("Discovered the system"));
        Assert.DoesNotContain(lines, line => line.Contains("merchant ship") || line.Contains("raiding party") || line.Contains("scout of"));
    }
}
