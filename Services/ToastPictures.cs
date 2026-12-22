using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;
using System.Xml;
using System.Xml.Linq;

namespace DynamicIsland.Services;

/// <summary>
/// The sender's photo of a message. Windows hands other programs a notification's words and its program's logo, not
/// the picture the messenger put in it. That picture is a file named in the notification itself, and Windows keeps
/// the notifications in a small database of the user's own (wpndatabase.db): it is opened for reading only, the
/// notification just heard of is looked up, and its picture is read from the disk. Nothing found: the logo, as before.
/// </summary>
public static class ToastPictures
{
    private const int SqliteRow = 100, OpenReadOnly = 1, OpenNoMutex = 0x8000;

    // SQLite as Windows itself carries it: no library of our own for one question
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr statement, IntPtr tail);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_bind_text(IntPtr statement, int index, byte[] text, int bytes, IntPtr destructor);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_step(IntPtr statement);
    [DllImport("winsqlite3.dll")] private static extern IntPtr sqlite3_column_blob(IntPtr statement, int column);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_column_bytes(IntPtr statement, int column);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_finalize(IntPtr statement);

    private static string _lastProblem = "";

    internal static string DatabaseFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Notifications", "wpndatabase.db");

    /// <summary>The picture of the notification with these words from this program (its Windows id), or null. Any thread.</summary>
    public static BitmapImage? Find(string appId, IReadOnlyCollection<string> texts) => Find(DatabaseFile, appId, texts);

    internal static BitmapImage? Find(string database, string appId, IReadOnlyCollection<string> texts)
    {
        if (appId.Length == 0 || texts.Count == 0) return null;
        try
        {
            foreach (var xml in Latest(database, appId, 12))
                if (PictureIn(xml, texts) is { } source)
                    return LocalFile(source) is { } file ? Read(file) : null;
        }
        catch (Exception ex)
        {
            // a Windows without the database, or a locked one: said once, the logo is shown instead
            var problem = ex.GetType().Name + ": " + ex.Message;
            if (problem != _lastProblem) Log.Write("sender pictures: " + problem);
            _lastProblem = problem;
        }
        return null;
    }

    /// <summary>The program's newest notifications as Windows keeps them (XML), the newest first.</summary>
    private static List<string> Latest(string database, string appId, int count)
    {
        var found = new List<string>();
        if (!File.Exists(database)) return found;
        IntPtr db = IntPtr.Zero, statement = IntPtr.Zero;
        try
        {
            int code = sqlite3_open_v2(Utf8(database), out db, OpenReadOnly | OpenNoMutex, IntPtr.Zero);
            if (code != 0) throw new InvalidOperationException("the database doesn't open: " + code);
            sqlite3_busy_timeout(db, 200);
            var sql = Utf8("SELECT n.Payload FROM Notification n JOIN NotificationHandler h ON h.RecordId = n.HandlerId " +
                           $"WHERE n.Type = 'toast' AND h.PrimaryId = ?1 ORDER BY n.ArrivalTime DESC LIMIT {count}");
            code = sqlite3_prepare_v2(db, sql, sql.Length, out statement, IntPtr.Zero);
            if (code != 0) throw new InvalidOperationException("the database has another shape: " + code);
            var id = Encoding.UTF8.GetBytes(appId);
            sqlite3_bind_text(statement, 1, id, id.Length, -1);   // -1: SQLite makes a copy of its own
            while (sqlite3_step(statement) == SqliteRow)
            {
                int size = sqlite3_column_bytes(statement, 0);
                var at = sqlite3_column_blob(statement, 0);
                if (at == IntPtr.Zero || size is <= 0 or > 1_000_000) continue;
                var bytes = new byte[size];
                Marshal.Copy(at, bytes, 0, size);
                found.Add(Encoding.UTF8.GetString(bytes).Trim('\uFEFF', '\0', ' ', '\r', '\n'));
            }
        }
        finally
        {
            if (statement != IntPtr.Zero) sqlite3_finalize(statement);
            if (db != IntPtr.Zero) sqlite3_close(db);
        }
        return found;
    }

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

    /// <summary>Where the picture of this notification is, when it is the one with these words and has one.</summary>
    internal static string? PictureIn(string xml, IReadOnlyCollection<string> texts)
    {
        XDocument doc;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc = XDocument.Load(reader);
        }
        catch (XmlException) { return null; }
        static string Plain(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var said = doc.Descendants().Where(e => e.Name.LocalName == "text").Select(e => Plain(e.Value)).ToHashSet();
        if (!texts.All(t => said.Contains(Plain(t)))) return null;
        // the round picture in place of the program's logo is the sender; a photo sent in the message is not
        return doc.Descendants().Where(e => e.Name.LocalName == "image")
            .FirstOrDefault(e => string.Equals((string?)e.Attribute("placement"), "appLogoOverride", StringComparison.OrdinalIgnoreCase))
            ?.Attribute("src")?.Value;
    }

    /// <summary>A file on this PC's own disks, or null: nothing is fetched from the internet or from another computer.</summary>
    internal static string? LocalFile(string source)
    {
        if (source.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            source = Uri.TryCreate(source, UriKind.Absolute, out var uri) && !uri.IsUnc ? uri.LocalPath : "";
        bool drive = source.Length > 3 && char.IsAsciiLetter(source[0]) && source[1] == ':' && source[2] is '\\' or '/';
        return drive ? source : null;
    }

    private static BitmapImage? Read(string file)
    {
        if (!File.Exists(file) || new FileInfo(file).Length > 5_000_000) return null;
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.DecodePixelWidth = 128;
        picture.StreamSource = new MemoryStream(File.ReadAllBytes(file));   // the messenger may delete it any moment
        picture.EndInit();
        picture.Freeze();
        return picture;
    }
}
