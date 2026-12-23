using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: what waits for an answer. A finished timer and a reminder each have a card of their own under the island; they stand
/// one under another (an alarm among them), so nothing of one minute covers another, keep under the island when it opens, and
/// wait: a reminder an hour, a timer ten minutes, also when nobody was at the PC. Then they are among Home's notices.
/// </summary>
public partial class MainWindow
{
    /// <summary>The cards standing now, from the island on.</summary>
    private readonly List<SideToast> _cards = [];
    /// <summary>Made so far for timers and reminders: one that has gone serves again.</summary>
    private readonly List<SideToast> _askCards = [];
    /// <summary>What they ask about: the card, the thing (a reminder, <see cref="AboutTimer"/>), "it has been seen".</summary>
    private readonly List<(SideToast Card, object About, Action Seen)> _asked = [];
    /// <summary>The one that rang last: the sound is its.</summary>
    private SideToast? _ringCard;
    private const string AboutTimer = "timer";
    private const int AsksAtMost = 4;

    /// <summary>Something that is to be answered: it rings, and its card with buttons stands under the island (at the top of the screen while the island is put away).</summary>
    /// <param name="about">The thing it is about: <see cref="Answered"/> takes its card away.</param>
    /// <param name="sounds">False: another one of the same moment rings for both.</param>
    private void RingWithCard(string kind, object about, string glyph, Brush badge, string title, string? text, Action? open, bool sounds, params (string Label, Action Do)[] buttons)
    {
        Answered(about);
        if (_asked.Count >= AsksAtMost) _asked[0].Card.Hide(animate: true);   // the oldest stays among Home's notices
        var card = _askCards.Find(c => !_cards.Contains(c));
        if (card == null)
        {
            card = new SideToast { HideFromCapture = HideFromCapture };
            _askCards.Add(card);
            var one = card;
            card.Gone += () => { _asked.RemoveAll(a => a.Card == one); if (_ringCard == one) StopRing(); };   // answered (a button, a click) or its time is over: quiet
        }
        var kept = new NotificationStack.Item(glyph, badge, title, text, DateTime.Now, open);
        HomeMissed.Add(kept);
        void Seen() => HomeMissed.Forget(kept);
        if (sounds) Ring(kind);
        _ringCard = card;
        _asked.Add((card, about, Seen));
        // over a full-screen game or film only while it sounds
        int sound = Math.Max(12, SecondsOf(kind)) * 1000 + 4000;
        int ms = _fullscreenHidden || _fullscreenFront ? sound : Math.Max(sound, kind == "timer" ? 10 * 60_000 : 60 * 60_000);
        card.Show(AlarmCardPlace(), glyph, badge, title, text, () => { Seen(); open?.Invoke(); }, ms,
            buttons.Select(b => (b.Label, (Action)(() => { Seen(); b.Do(); }))).ToList(), under: true, sticky: true);
        Stand(card);
        Character.Cheer();
        MenuBuddy.Cheer();
        PulseGlow(badge is SolidColorBrush sb ? sb.Color : Color.FromRgb(0x0A, 0x84, 0xFF));
    }

    /// <summary>Answered in another place (ticked on a widget, deleted, a new timer started): its card goes, and its notice on Home.</summary>
    private void Answered(object about)
    {
        foreach (var (card, _, seen) in _asked.Where(a => ReferenceEquals(a.About, about) || a.About is string s && about is string w && s == w).ToList())
        {
            seen();
            card.Hide(animate: true);
        }
    }

    private readonly HashSet<SideToast> _cardsKnown = [];

    /// <summary>A card just shown stands under the island, below those that are there already, till it goes.</summary>
    private void Stand(SideToast card)
    {
        card.Owner ??= this;
        if (!_cards.Contains(card)) _cards.Add(card);
        if (_cardsKnown.Add(card))
            card.Gone += async () =>
            {
                _cards.Remove(card);
                if (_cards.Count == 0) return;
                await Task.Delay(450);   // not under a double click meant for the one that went
                PlaceCards(slide: true);
            };
        PlaceCards();
    }

    /// <summary>The cards where they belong now: the island opened, folded, moved, was put away; one of them went.</summary>
    private void PlaceCards(bool slide = false)
    {
        if (_cards.Count == 0) return;
        // not away from under the pointer; but an open island that grows over them sends them on (one had slid under the pointer by itself)
        if ((slide || _mode != Mode.Expanded) && _cards.Any(c => c.IsMouseOver)) return;
        var at = AlarmCardPlace();
        var screen = SideToast.ScreenOf(at);
        double tall = _cards.Sum(c => c.Step);
        bool low = at.Bottom + tall > screen.Bottom, above = low && at.Top - tall >= screen.Top;
        // no room on either side (a small screen, the island open): over its lower part
        if (low && !above) at = new Rect(at.X, at.Y, at.Width, Math.Max(1, screen.Bottom - tall - at.Y));
        foreach (var c in _cards) at = c.Follow(at, above, slide);
        if (low && !above) RaiseCards();
    }

    /// <summary>The cards over the island: it puts itself on top of everything now and then, and on a small screen they stand where it is.</summary>
    private void RaiseCards()
    {
        foreach (var c in _cards) Native.KeepTopmost(new System.Windows.Interop.WindowInteropHelper(c).Handle);
    }
}
