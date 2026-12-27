using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace DynamicIsland.Services;

/// <summary>Own: a list of words out of a file: plain text in whatever encoding, a table saved as text, a Word document (its lines, and its tables cell by cell).</summary>
public static class StudyFile
{
    public const string Kinds = "*.txt;*.csv;*.tsv;*.md;*.docx";
    /// <summary>A list is small: what is larger is something else.</summary>
    private const long Most = 8 << 20;

    public static bool Takes(string path) => Kinds.Contains("*" + Path.GetExtension(path).ToLowerInvariant() + ";") || path.EndsWith(".docx", StringComparison.OrdinalIgnoreCase);

    /// <exception cref="IOException">It can't be read, or isn't what its name says.</exception>
    public static string Read(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (new FileInfo(path).Length > Most) throw new IOException(L.T("Файл слишком большой для списка слов"));
        if (ext == ".docx") return Document(path);
        var text = Decode(File.ReadAllBytes(path));
        return ext == ".csv" ? Table(text) : text;
    }

    /// <summary>UTF-8 or UTF-16 if it says so or reads as such, else the old Russian encoding.</summary>
    internal static string Decode(byte[] b)
    {
        if (b is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(b).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1251).GetString(b);
        }
    }

    /// <summary>"queue;очередь", "queue,"линия, очередь"": the first two columns, a tab between.</summary>
    internal static string Table(string text)
    {
        char by = text.Count(c => c == ';') >= text.Count(c => c == '\n') / 2 + 1 ? ';' : ',';
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(line =>
        {
            if (line.Contains('\t')) return line;
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            foreach (char c in line)
            {
                if (c == '"') quoted = !quoted;
                else if (c == by && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
                else cell.Append(c);
            }
            cells.Add(cell.ToString());
            return cells.Count > 1 ? string.Join('\t', cells.Select(c => c.Trim())) : line;
        });
        return string.Join('\n', lines);
    }

    private static string Document(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            using var s = (zip.GetEntry("word/document.xml") ?? throw new IOException(L.T("Это не документ Word"))).Open();
            // no outside parts are fetched: only what is in the file
            using var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64 << 20 });
            var w = XNamespace.Get("http://schemas.openxmlformats.org/wordprocessingml/2006/main");
            var body = XDocument.Load(r).Root?.Element(w + "body");
            var text = new StringBuilder();
            string Words(XElement p) => string.Concat(p.Descendants().Where(e => e.Name == w + "t" || e.Name == w + "tab" && e.Parent?.Name == w + "r" || e.Name == w + "br")
                .Select(e => e.Name == w + "t" ? e.Value : e.Name == w + "tab" ? "\t" : "\n"));
            foreach (var e in body?.Elements() ?? [])
            {
                if (e.Name == w + "p") text.AppendLine(Words(e));
                else if (e.Name == w + "tbl")
                    foreach (var row in e.Descendants(w + "tr"))
                        text.AppendLine(string.Join('\t', row.Elements(w + "tc").Select(c => string.Join(' ', c.Descendants(w + "p").Select(Words)).Replace('\t', ' ').Trim())));
            }
            return text.ToString();
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException) { throw new IOException(L.T("Документ Word не читается"), ex); }
    }
}
