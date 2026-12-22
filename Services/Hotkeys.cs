namespace DynamicIsland.Services;

/// <summary>
/// A shortcut as it is kept in the settings ("Ctrl+Alt+O", "F8", "Alt+Num+") and as Windows registers it: the
/// modifiers and the key's code. A key is named by its place on an English keyboard, whatever layout is on.
/// </summary>
public static class Hotkeys
{
    public const uint Alt = 0x1, Ctrl = 0x2, Shift = 0x4, Win = 0x8;

    public readonly record struct Combo(uint Mods, uint Vk);

    private static readonly (string Name, uint Mod)[] Mods = [("Ctrl", Ctrl), ("Alt", Alt), ("Shift", Shift), ("Win", Win)];

    private static readonly Dictionary<uint, string> Names = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown",
        [0x23] = "End", [0x24] = "Home", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2C] = "PrintScreen",
        [0x2D] = "Insert", [0x2E] = "Delete", [0x5D] = "Menu", [0x6A] = "Num*", [0x6B] = "Num+", [0x6D] = "Num-", [0x6E] = "Num.", [0x6F] = "Num/",
        [0x91] = "ScrollLock", [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`",
        [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'", [0xE2] = "<",
    };

    private static readonly Dictionary<string, uint> Codes = MakeCodes();

    private static Dictionary<string, uint> MakeCodes()
    {
        for (uint d = 0; d <= 9; d++) { Names[0x30 + d] = d.ToString(); Names[0x60 + d] = "Num" + d; }
        for (uint c = 'A'; c <= 'Z'; c++) Names[c] = ((char)c).ToString();
        for (uint f = 1; f <= 24; f++) Names[0x6F + f] = "F" + f;
        return Names.ToDictionary(n => n.Value, n => n.Key, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>"Ctrl+Alt+O" → its keys; null for "", for a modifier alone and for anything unknown.</summary>
    public static Combo? Parse(string? text)
    {
        var rest = text?.Trim() ?? "";
        uint mods = 0;
        for (bool more = true; more;)
        {
            more = false;
            foreach (var (name, mod) in Mods)
                if (rest.StartsWith(name + "+", StringComparison.OrdinalIgnoreCase)) { mods |= mod; rest = rest[(name.Length + 1)..]; more = true; }
        }
        if (Codes.TryGetValue(rest, out uint vk)) return new(mods, vk);
        return rest.StartsWith('#') && uint.TryParse(rest[1..], out vk) && vk is > 0 and < 256 ? new(mods, vk) : null;
    }

    public static string Name(Combo c) =>
        string.Concat(Mods.Where(m => (c.Mods & m.Mod) != 0).Select(m => m.Name + "+")) + Names.GetValueOrDefault(c.Vk, "#" + c.Vk);

    /// <summary>
    /// This key types or moves something by itself: as a shortcut without Ctrl, Alt or Win it would stop doing so in
    /// every program. The function keys, Pause and the like are free to be used alone.
    /// </summary>
    public static bool NeedsModifier(Combo c) =>
        (c.Mods & (Ctrl | Alt | Win)) == 0 && c.Vk is not (>= 0x70 and <= 0x87 or 0x13 or 0x91 or 0x2D or 0x5D or >= 0xA6 and <= 0xB7);

    /// <summary>Ctrl, Alt, Shift or Win itself.</summary>
    public static bool IsModifier(uint vk) => vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or >= 0xA0 and <= 0xA5;
}
