using System.IO;

namespace DynamicIsland.Services;

/// <summary>
/// Own: which of the two programs this is. The island itself, or the one for learning English, built of the same code with -p:Edition=Study.
/// They stand on one computer side by side: each has its own name, folders, place in autostart and settings, and neither touches the other's.
/// </summary>
public static class Edition
{
#if STUDY
    public static bool Study { get; internal set; } = true;
#else
    /// <summary>(Set by tests alone: what the other one looks like.)</summary>
    public static bool Study { get; internal set; }
#endif

#if STUDY
    /// <summary>What its file, its folders and its entry in autostart are called: the same as AssemblyName.</summary>
    public const string Id = "AtollStudy";
#else
    public const string Id = "DynamicIsland";
#endif

    /// <summary>What it is called for people.</summary>
    public static string Name => Study ? "Atoll Study" : "Atoll";

    /// <summary>Where it keeps what is the user's: %APPDATA%, and %LOCALAPPDATA% for what stays on this computer.</summary>
    public static string Roaming { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Id);
    public static string Local { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Id);
}
