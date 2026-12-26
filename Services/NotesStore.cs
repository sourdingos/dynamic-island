using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DynamicIsland.Services;

public sealed class Note
{
    /// <summary>What a reminder knows its note by.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    /// <summary>Own: how its letters look: bold, a link… ("": plain; <see cref="RichText"/>).</summary>
    public string Format { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    /// <summary>Own: when its text was last changed (null: never since).</summary>
    public DateTime? Changed { get; set; }
    /// <summary>Own: it stands above the others.</summary>
    public bool Pinned { get; set; }
    /// <summary>Own: its colour, #RRGGBB ("": none).</summary>
    public string Color { get; set; } = "";

    /// <summary>Its text with its looks.</summary>
    [JsonIgnore] public RichText Rich { get => RichText.Of(Text, Format); set => (Text, Format) = (value.Text, value.Format); }
}

/// <summary>Quick notes, kept in %APPDATA%\DynamicIsland\notes.json.</summary>
public static class NotesStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "notes.json");

    public static List<Note> Notes { get; } = Load();

    private static List<Note> Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<List<Note>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch (Exception ex)
        {
            Log.Write("notes: read: " + ex.GetType().Name + ": " + ex.Message);
            // kept aside: the next save must not write an empty list over notes that couldn't be read
            try { File.Copy(FilePath, FilePath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), overwrite: false); } catch { /* nothing to keep */ }
        }
        return [];
    }

    public static void Save() => Write(FilePath, Notes);

    private static void Write<T>(string file, T what)
    {
        if (Settings.ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            // written whole to a file beside it, then put in its place: a crash mid-write never leaves half a file
            var tmp = file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(what, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, file, overwrite: true);
        }
        catch (Exception ex) { Log.Write("notes: save: " + ex.GetType().Name + ": " + ex.Message); }
    }

    // ---------------------------------------------------------------- the new one, not saved yet

    private static string DraftPath => Path.Combine(Path.GetDirectoryName(FilePath)!, "note-draft.json");

    /// <summary>What was being written when the program was closed, or an empty one.</summary>
    public static Note Draft()
    {
        try { if (!Settings.ReadOnly && File.Exists(DraftPath)) return JsonSerializer.Deserialize<Note>(File.ReadAllText(DraftPath)) ?? new Note(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { Log.Write("notes: draft: " + ex.Message); }
        return new Note();
    }

    /// <summary>Kept as it is typed; null: it has become a note, or nothing is left of it.</summary>
    public static void KeepDraft(Note? n)
    {
        if (n != null) { Write(DraftPath, n); return; }
        if (Settings.ReadOnly) return;
        try { File.Delete(DraftPath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("notes: draft: " + ex.Message); }
    }
}
