using System;
using System.IO;
using System.Linq;

namespace Strange_Universe.Game.Helpers;

/// <summary>
/// A universe's log file: one line for each universe event and system discovery (see <see cref="Entities.Universe.Log"/>), the oldest at the top. It never grows without
/// limit: once it holds more than <see cref="MaxEntries"/> lines the oldest are dropped, down to <see cref="KeptEntries"/>. With no path nothing is written. A log that
/// cannot be written to is skipped, never an error in the game.
/// </summary>
public sealed class UniverseLog
{
    public const int MaxEntries = 1000;
    public const int KeptEntries = 800;

    private readonly string _path;
    private int _count = -1; // lines in the file; counted the first time it is needed

    public UniverseLog(string path) => _path = path;

    /// <summary>Adds a line for something that happened on <paramref name="turn"/> of the universe.</summary>
    public void Add(int turn, string message)
    {
        if (_path == null) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            if (_count < 0)
                _count = File.Exists(_path) ? File.ReadLines(_path).Count() : 0;

            File.AppendAllText(_path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] turn {turn}: {message.ReplaceLineEndings(" ")}{Environment.NewLine}");
            if (++_count > MaxEntries)
                Trim();
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.TraceWarning($"[Strange Universe] Could not write the universe log '{_path}': {e.Message}");
        }
    }

    /// <summary>Drops the oldest lines, keeping the newest <see cref="KeptEntries"/>.</summary>
    private void Trim()
    {
        var kept = File.ReadLines(_path).TakeLast(KeptEntries).ToList();
        string tmp = _path + ".tmp";
        File.WriteAllLines(tmp, kept);
        File.Move(tmp, _path, overwrite: true);
        _count = kept.Count;
    }
}
