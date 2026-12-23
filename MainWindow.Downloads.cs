using System.IO;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: a finished download as a card under the capsule: the file with its own icon and a line that runs out as the card's time
/// does (the pointer on it holds both). A click opens its folder with the file selected; it can also be dragged off the card.
/// </summary>
public partial class MainWindow
{
    private readonly List<SideToast> _fileCards = [];
    private const int FileCardsAtMost = 3;

    private void Downloaded(string path)
    {
        if (!FocusMode.IsOn) Chime("done");
        string name = Path.GetFileName(path);
        void Reveal() => SafeShell.ShowInFolder(path);
        var blue = (Brush)FindResource("AccentBlue");
        if (_settings.DownloadCard == "on") { ShowToast("\uE896", L.T("Загрузка завершена"), name, Reveal, blue, ms: _settings.DownloadCardSeconds * 1000, keep: true); return; }

        var kept = new NotificationStack.Item("\uE896", blue, L.T("Загрузка завершена"), name, DateTime.Now, Reveal);
        HomeMissed.Add(kept);
        if (_settings.DownloadCard == "none" || _fullscreenHidden || _fullscreenFront) return;   // not over a film or a game: it is on Home
        var card = _fileCards.Find(c => !_cards.Contains(c));
        if (card == null && _fileCards.Count < FileCardsAtMost) _fileCards.Add(card = new SideToast());
        if (card == null)
        {
            // three stand already: the one shown first makes room
            card = _cards.First(_fileCards.Contains);
            card.Hide(animate: false);
        }
        card.HideFromCapture = HideFromCapture;
        card.Carries = path;
        card.ToolTip = path;
        card.Show(AlarmCardPlace(), "\uE896", blue, MiddleShortened(name, 34), L.F("Скачано · {0}", SizeOfFile(path)), () => { HomeMissed.Forget(kept); Reveal(); },
            Math.Clamp(_settings.DownloadCardSeconds, 3, 60) * 1000, under: true, counts: true, picture: ShellIcons.Get(path, 64) ?? SmallAppIcon(path));
        Stand(card);
        Character.Cheer();
        MenuBuddy.Cheer();
        PulseGlow(((SolidColorBrush)blue).Color);
    }

    private static string SizeOfFile(string path)
    {
        try { return DownloadWatcher.FormatBytes(new FileInfo(path).Length); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Path.GetExtension(path).TrimStart('.').ToUpperInvariant(); }   // moved on already
    }

    /// <summary>A long file name keeps its end: what kind of a file it is.</summary>
    internal static string MiddleShortened(string s, int max)
    {
        if (s.Length <= max) return s;
        int tail = Math.Min(12, max / 3);
        return s[..(max - tail - 1)].TrimEnd() + "…" + s[^tail..];
    }

    private UIElement DownloadsTile() => SettingsTile(L.T("ЗАГРУЗКИ"),
        SettingsChoice(L.T("Готовый файл"), "DownloadCard", [("under", L.T("Карточкой под капсулой")), ("on", L.T("На самом острове")), ("none", L.T("Не показывать"))], () => _settings.DownloadCard, v => _settings.DownloadCard = v),
        SettingsSlider(L.T("Держится"), 3, 30, 1, () => _settings.DownloadCardSeconds, v => _settings.DownloadCardSeconds = v, v => L.F("{0} с", v)),
        SettingsHint(L.T("Полоска внизу карточки показывает, сколько ей осталось; под курсором она ждёт. Клик открывает папку, где этот файл уже выделен. Файл можно и перетащить прямо с карточки, например в чат.")));
}
