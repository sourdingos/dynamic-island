using System.Windows;
using System.Windows.Controls;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: the edition for learning English is the same island with less in it: words, time, notes, the calendar. The rest is not hidden behind a switch but left
/// out: nothing in it closes programs or switches the computer off, follows what is played, copied, written to one or used, talks to an AI or asks the internet.
/// What is right for it from the start: <see cref="Settings.ForStudy"/>.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] StudyTabs = ["TabHome", "TabStudy", "TabTimer", "TabNotes", "TabCalendar"];
    private static readonly HashSet<string>
        StudyWidgets = ["study", "notes", "todo", "reminders", "calendar", "month", "timer", "stopwatch", "countdown", "clock", "worldclock", "photos", "calc", "focus", "water", "breathe", "moon", "tree"],
        StudyActions = ["region", "full", "theme", "dnd", "note", "remind", "timer5"],
        StudyParts = ["study", "date", "dial", "todo", "next", "timer", "battery", "theme", "dnd", "ghost", "note", "remind", "timer5", "text"],
        StudySettings = ["ТЕМЫ", "СТИЛЬ", "ЦВЕТ ОСТРОВА", "ПЛАШКИ", "ФОРМА И ВИД", "ПЕРЕЛИВАНИЕ В ПОКОЕ", "АНИМАЦИЯ", "ГРАФИКА", "ЖИВОЙ ФОН", "УКРАШЕНИЯ ВОКРУГ ОСТРОВА", "НОВЫЙ ГОД", "КАПСУЛА И КРУЖОЧКИ", "ПИЛЮЛЯ", "ГЛАВНАЯ", "ВКЛАДКИ",
            "ВИДЖЕТЫ НА РАБОЧЕМ СТОЛЕ", "РАСКРЫТИЕ", "МЕСТО НА ЭКРАНЕ", "КОГДА ПРЯТАТЬ", "ЗВУКИ", "КЛАВИШИ", "ПРОФИЛЬ: ПЕРЕНОС НА ДРУГОЙ КОМПЬЮТЕР", "СЪЁМКА ЭКРАНА", "ЗАПУСК"];

    /// <summary>The page tabs this edition has.</summary>
    private RadioButton[] TabsHere(RadioButton[] all) => Edition.Study ? [.. StudyTabs.Select(n => all.First(t => t.Name == n))] : all;

    private bool WidgetHere(string id) => Edition.Study ? StudyWidgets.Contains(id) : id != "study" || StudyHere;
    /// <summary>What can sound in it.</summary>
    private static bool SoundHere(string kind) => !Edition.Study || kind is "timer" or "pomodoro" or "reminder" or "study" or "event" or "alarm";
    private static bool ActionHere(string id) => !Edition.Study || StudyActions.Contains(id);
    private static bool PartHere(string id) => !Edition.Study || StudyParts.Contains(id) || id.StartsWith("tab:", StringComparison.Ordinal) && StudyTabs.Contains(id[4..]);

    /// <summary>Once the pages are made: the tabs that aren't in this edition go, and in the settings what is about them.</summary>
    private void LeaveOutForStudy()
    {
        if (!Edition.Study) return;
        foreach (var tab in Tabs) if (tab != TabSettings && !StudyTabs.Contains(tab.Name)) tab.Visibility = Visibility.Collapsed;
        foreach (var e in new UIElement[]
        {
            OutputMenu, SleepMenu, DonateButton, ClaudeGlowSwitch, MusicWavesSwitch, ThemeStoreStatus, ThemeStore, GameLooksHost, GameStatsSwitch, GameAppsBlock, FpsRow, SystemOrderHint,
            SmartSwitch, SmartHint, SmartForget, CleanDesktopSwitch, CommandHotkeyRow, KeysQuietHost, CheckHost,
        }) e.Visibility = Visibility.Collapsed;
        UninstallWords.Text = L.F("Удалить {0}", Edition.Name);
        UninstallButton.ToolTip = L.T("Удалить программу и её автозапуск");
        var keep = StudySettings.Select(c => SentenceCase(L.T(c))).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        for (int i = 0; i < SettingsSections.Children.Count && i < SettingsNav.Children.Count; i++)
        {
            bool any = false;
            foreach (var tile in FindTiles(SettingsSections.Children[i]))
            {
                string caption = CaptionOf(tile);
                bool stays = caption.Length == 0 ? tile.Visibility == Visibility.Visible : keep.Contains(caption);
                if (!stays) tile.Visibility = Visibility.Collapsed;
                any |= stays;
            }
            if (!any) SettingsNav.Children[i].Visibility = Visibility.Collapsed;
        }
    }

    private IEnumerable<Border> FindTiles(DependencyObject at)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>())
            if (child is Border b && IsTile(b.Style)) yield return b;
            else foreach (var t in FindTiles(child)) yield return t;
    }

    /// <summary>The other edition runs on this computer too: the first time this one stands beside it, not under it.</summary>
    private void StandBesideTheOther()
    {
        if (!Edition.Study || !Settings.FirstRun || Settings.ReadOnly || _settings.CenterX != null) return;
        if (!Mutex.TryOpenExisting("DynamicIsland.SingleInstance", out var other)) return;
        other.Dispose();
        _settings.CenterX = SystemParameters.PrimaryScreenWidth / 2 + 340;
        Log.Write("place: beside the other island");
    }
}
