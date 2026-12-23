using System.IO;
using System.Text;

namespace DynamicIsland.Services;

/// <summary>
/// Own: Valve's files, "key" "value" and "key" { … }, as text or in their binary form, read whole into a tree. A broken file gives
/// what could be read of it. Pure.
/// </summary>
public sealed class Vdf
{
    public string Value { get; private set; } = "";
    public Dictionary<string, Vdf> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What lies under these keys, one in another; null when there is no such thing.</summary>
    public Vdf? Under(params string[] path)
    {
        Vdf? at = this;
        foreach (var key in path) if (at == null || !at.Children.TryGetValue(key, out at)) return null;
        return at;
    }

    public string Text(string key) => Children.TryGetValue(key, out var v) ? v.Value : "";

    public static Vdf Parse(string text)
    {
        var root = new Vdf();
        var open = new Stack<Vdf>();
        open.Push(root);
        string? key = null;
        int i = 0;
        while (Next(text, ref i, out char brace) is var word)
        {
            if (brace == '{')
            {
                var child = new Vdf();
                open.Peek().Children[key ?? ""] = child;
                open.Push(child);
                key = null;
            }
            else if (brace == '}')
            {
                if (open.Count > 1) open.Pop();
                key = null;
            }
            else if (word == null) break;
            else if (key == null) key = word;
            else
            {
                open.Peek().Children[key] = new Vdf { Value = word };
                key = null;
            }
        }
        return root;
    }

    /// <summary>The next word or brace; null and no brace at the end of the text.</summary>
    private static string? Next(string s, ref int i, out char brace)
    {
        brace = '\0';
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c) || c == '\uFEFF') i++;
            else if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; }
            else if (c == '[') { while (i < s.Length && s[i] != ']' && s[i] != '\n') i++; i++; }   // [$WIN32]: for which system the line is
            else break;
        }
        if (i >= s.Length) return null;
        if (s[i] is '{' or '}') { brace = s[i++]; return ""; }
        var word = new StringBuilder();
        if (s[i] != '"')
        {
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] is not ('{' or '}' or '"')) word.Append(s[i++]);
            return word.ToString();
        }
        for (i++; i < s.Length && s[i] != '"'; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length) { word.Append(s[i]); continue; }
            i++;
            word.Append(s[i] switch { 'n' => '\n', 't' => '\t', _ => s[i] });
        }
        i++;   // the closing quote
        return word.ToString();
    }

    // ---------------------------------------------------------------- the binary form

    /// <summary>
    /// A tree in the binary form. In the newest files the keys are numbers of words kept in one list for the whole file
    /// (<paramref name="words"/>); in the older ones they are written out.
    /// </summary>
    public static Vdf Binary(byte[] b, int at, IReadOnlyList<string>? words = null)
    {
        var root = new Vdf();
        var open = new Stack<Vdf>();
        open.Push(root);
        try
        {
            while (at < b.Length && open.Count > 0)
            {
                byte kind = b[at++];
                if (kind is 8 or 11) { open.Pop(); continue; }
                string key;
                if (words == null) key = Word(b, ref at);
                else { int n = BitConverter.ToInt32(b, at); at += 4; key = n >= 0 && n < words.Count ? words[n] : "#" + n; }
                var child = new Vdf();
                open.Peek().Children[key] = child;
                switch (kind)
                {
                    case 0: open.Push(child); break;
                    case 1: child.Value = Word(b, ref at); break;
                    case 2: child.Value = BitConverter.ToInt32(b, at).ToString(); at += 4; break;
                    case 3 or 4 or 6: at += 4; break;
                    case 7: child.Value = BitConverter.ToUInt64(b, at).ToString(); at += 8; break;
                    case 10: child.Value = BitConverter.ToInt64(b, at).ToString(); at += 8; break;
                    default: return root;   // a kind nobody knows: what follows can't be read
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException) { /* cut short: what was read is there */ }
        return root;
    }

    private static string Word(byte[] b, ref int at)
    {
        int end = Array.IndexOf(b, (byte)0, at);
        if (end < 0) throw new ArgumentException("a word without an end");
        var s = Encoding.UTF8.GetString(b, at, end - at);
        at = end + 1;
        return s;
    }

    /// <summary>
    /// Names and kinds ("Game", "Tool"…) of these programs from Steam's appcache\appinfo.vdf, the list it keeps of everything in the
    /// library, installed or not. The file can be hundreds of megabytes: only what is asked for is read.
    /// </summary>
    public static Dictionary<string, (string Name, string Kind)> AppNames(Stream file, IReadOnlySet<string> wanted)
    {
        var found = new Dictionary<string, (string, string)>();
        using var r = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        try
        {
            uint magic = r.ReadUInt32();
            if (magic is not (0x07564427 or 0x07564428 or 0x07564429)) return found;
            r.ReadUInt32();   // the universe
            List<string>? words = null;
            if (magic == 0x07564429)
            {
                long list = r.ReadInt64(), start = file.Position;
                file.Position = list;
                var all = r.ReadBytes((int)Math.Min(int.MaxValue / 2, file.Length - list));
                int n = BitConverter.ToInt32(all, 0), at = 4;
                words = new List<string>(Math.Clamp(n, 0, 200_000));
                for (int i = 0; i < n && at < all.Length; i++) words.Add(Word(all, ref at));
                file.Position = start;
            }
            // state, time, token, a hash and the change's number; since 28 one more hash
            int head = 4 + 4 + 8 + 20 + 4 + (magic == 0x07564427 ? 0 : 20);
            while (found.Count < wanted.Count && r.ReadUInt32() is var id and not 0)
            {
                uint size = r.ReadUInt32();
                long next = file.Position + size;
                if (wanted.Contains(id.ToString()))
                {
                    var common = Binary(r.ReadBytes((int)size), head, words).Under("appinfo", "common");
                    if (common?.Text("name") is { Length: > 0 } name) found[id.ToString()] = (name, common.Text("type"));
                }
                if (next > file.Length) break;
                file.Position = next;
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException) { /* it ends sooner than it says */ }
        return found;
    }
}
