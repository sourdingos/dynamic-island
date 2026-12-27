using System.IO;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>The way of the user's own things into their files and out of them again: nothing of them gets lost by a file that is held or broken.</summary>
public sealed class OwnFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "atoll-files-" + Guid.NewGuid().ToString("N"));
    private string Notes => Path.Combine(_folder, "notes.json");

    public void Dispose() { try { Directory.Delete(_folder, recursive: true); } catch (IOException) { } }

    [Fact]
    public void Written_and_read_again()
    {
        Assert.Null(KeptFile.Read<List<string>>(Notes, "test"));
        Assert.False(KeptFile.Lost(Notes));
        Assert.True(KeptFile.Write(Notes, "test", "[\"одно\",\"другое\"]"));   // (the folder is made)
        Assert.Equal(["одно", "другое"], KeptFile.Read<List<string>>(Notes, "test"));
        Assert.Single(Directory.GetFiles(_folder));   // nothing is left beside it
    }

    [Fact]
    public void A_broken_one_is_kept_aside_and_known_as_lost()
    {
        KeptFile.Write(Notes, "test", "[\"одно\", ");
        Assert.Null(KeptFile.Read<List<string>>(Notes, "test"));
        Assert.True(KeptFile.Lost(Notes));
        Assert.True(KeptFile.Write(Notes, "test", "[]"));   // a copy is there: the program goes on
        Assert.Equal("[\"одно\", ", File.ReadAllText(Directory.GetFiles(_folder, "notes.json.broken-*").Single()));
        Assert.Equal([], KeptFile.Read<List<string>>(Notes, "test"));
        Assert.True(KeptFile.Lost(Notes));                  // …and still known some other day
        Assert.False(KeptFile.Lost(Path.Combine(_folder, "games.json")));
    }

    [Fact]
    public void One_that_is_held_is_never_written_over()
    {
        KeptFile.Write(Notes, "test", "[\"всё, что было\"]");
        using (new FileStream(Notes, FileMode.Open, FileAccess.Read, FileShare.None))   // an antivirus, just as Windows starts
            Assert.Null(KeptFile.Read<List<string>>(Notes, "test"));
        Assert.False(KeptFile.Write(Notes, "test", "[]"));
        Assert.Equal(["всё, что было"], KeptFile.Read<List<string>>(Notes, "test"));
        Assert.False(KeptFile.Lost(Notes));
        Assert.True(KeptFile.Write(Notes, "test", "[]"));   // read since: it is known what is in it
    }

    [Fact]
    public async Task A_short_hold_is_waited_out()
    {
        KeptFile.Write(Notes, "test", "[\"одно\"]");
        var held = new FileStream(Notes, FileMode.Open, FileAccess.Read, FileShare.None);
        var read = Task.Run(() => KeptFile.Read<List<string>>(Notes, "test"));
        await Task.Delay(400);
        held.Dispose();
        Assert.Equal(["одно"], await read);
    }
}
