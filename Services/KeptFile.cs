using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the one way what the user has written or gathered (notes, things done, games, titles, the days) gets out of its file and back into it.
/// It is written whole to a file beside it and only then put in its place: a crash in the middle leaves the old one. One that is held (an
/// antivirus looks at it, just as Windows starts) is asked for again for a while; one that can't be read is copied aside; and where not even
/// that can be done, nothing is written over it till the program starts again.
/// </summary>
public static class KeptFile
{
    /// <summary>Those that were there and couldn't be read; true: not copied aside either.</summary>
    private static readonly ConcurrentDictionary<string, bool> Unread = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What is in it. Null: there is no such file, or it can't be read.</summary>
    public static T? Read<T>(string file, string name) where T : class
    {
        Unread.TryRemove(file, out _);
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(Settings.ReadPatiently(file)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            bool aside = true;
            try { File.Copy(file, $"{file}.broken-{DateTime.Now:yyyyMMdd-HHmmss-fff}", overwrite: true); }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { aside = false; }
            Unread[file] = !aside;
            Log.Write($"{name}: read: {ex.GetType().Name}: {ex.Message}; {(aside ? "a copy is kept aside" : "nothing is written over it this time")}");
            return null;
        }
    }

    /// <summary>It couldn't be read once, just now or some other day: what the program has may not be all there was.</summary>
    public static bool Lost(string file) =>
        Unread.ContainsKey(file) || Path.GetDirectoryName(file) is { } folder && Directory.Exists(folder) && Directory.EnumerateFiles(folder, Path.GetFileName(file) + ".broken-*").Any();

    /// <summary>Puts it in its place. False: it couldn't be, and the old one is as it was.</summary>
    public static bool Write(string file, string name, string json)
    {
        if (Unread.TryGetValue(file, out bool held) && held) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var beside = file + ".tmp";
            File.WriteAllText(beside, json);
            File.Move(beside, file, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write($"{name}: save: {ex.GetType().Name}: {ex.Message}"); return false; }
    }
}
