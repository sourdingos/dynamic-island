using System.IO;
using System.Text.Json;

namespace DynamicIsland.Services;

/// <summary>Own: a list kept in a file of %APPDATA%\DynamicIsland: read once, written whole and only then put in its place, so a crash in the middle leaves the old one.</summary>
public sealed class ShelfFile<T>(string file, string name)
{
    private readonly object _writing = new();

    public static string In(string fileName) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", fileName);

    public List<T> Read()
    {
        try
        {
            if (File.Exists(file)) return JsonSerializer.Deserialize<List<T>>(File.ReadAllText(file)) ?? [];
        }
        catch (Exception ex)
        {
            Log.Write($"{name}: read: {ex.GetType().Name}: {ex.Message}");
            // kept aside: the next save must not write an empty list over one that couldn't be read
            try { File.Copy(file, file + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), overwrite: false); } catch { /* nothing to keep */ }
        }
        return [];
    }

    /// <summary>What is in the list now is written, by another thread unless there is no time left for one.</summary>
    public void Write(List<T> all, bool wait = false)
    {
        var json = JsonSerializer.Serialize(all);
        void Put()
        {
            lock (_writing)
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    var tmp = file + ".tmp";
                    File.WriteAllText(tmp, json);
                    File.Move(tmp, file, overwrite: true);
                }
                catch (Exception ex) { Log.Write($"{name}: save: {ex.GetType().Name}: {ex.Message}"); }
        }
        if (wait) Put(); else Task.Run(Put);
    }
}
