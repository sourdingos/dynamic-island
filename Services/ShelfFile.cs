using System.IO;
using System.Text.Json;

namespace DynamicIsland.Services;

/// <summary>Own: a list kept in a file of %APPDATA%\DynamicIsland (<see cref="KeptFile"/>), written by another thread.</summary>
public sealed class ShelfFile<T>(string file, string name)
{
    private readonly object _writing = new();
    private int _asked, _written;

    public static string In(string fileName) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", fileName);

    public List<T> Read() => KeptFile.Read<List<T>>(file, name) ?? [];

    /// <summary>What is in the list now is written, by another thread unless there is no time left for one.</summary>
    public void Write(List<T> all, bool wait = false)
    {
        var json = JsonSerializer.Serialize(all);
        int n = Interlocked.Increment(ref _asked);
        void Put()
        {
            lock (_writing)
            {
                if (n < _written) return;   // a later one was quicker
                _written = n;
                KeptFile.Write(file, name, json);
            }
        }
        if (wait) Put(); else Task.Run(Put);
    }
}
