using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: cards to choose one from, each with a small picture of something that moves. They are drawn once they are seen, one after
/// another when there is time for it, and again when what they were drawn for has changed (another theme, another colour).
/// Only the card under the pointer is alive.
/// </summary>
public sealed class PictureGallery : WrapPanel
{
    /// <summary>A small thing that moves, and its next step in so many seconds.</summary>
    public sealed record Alive(FrameworkElement View, Action<double> Step);

    /// <summary>A card's picture (DIP): four in a row of the settings page.</summary>
    public const double PictureWidth = 106, PictureHeight = 68;

    private readonly Size _size;
    private readonly Func<string> _now, _drawnFor;
    private readonly Func<string, Alive> _make;
    private readonly List<(string Id, Border Card, Image Picture)> _cards = [];
    private string? _drawn;

    /// <param name="choices">what can be chosen, in this order</param>
    /// <param name="now">the one chosen now</param>
    /// <param name="choose">a card was clicked</param>
    /// <param name="make">the thing itself, for its picture and for the card under the pointer</param>
    /// <param name="drawnFor">what the pictures depend on; when it says another thing they are drawn again</param>
    /// <param name="still">nothing is to move now (light graphics)</param>
    /// <param name="size">of a picture, if not the usual one</param>
    public PictureGallery((string Id, string Name)[] choices, Func<string> now, Action<string> choose, Func<string, Alive> make, Func<string> drawnFor, Func<bool> still, Size? size = null)
    {
        (_now, _make, _drawnFor) = (now, make, drawnFor);
        _size = size ?? new Size(PictureWidth, PictureHeight);
        var (w, h) = (_size.Width, _size.Height);
        Margin = new Thickness(0, 0, 0, 2);
        foreach (var (id, name) in choices)
        {
            var picture = new Image { Stretch = Stretch.Fill, Width = w, Height = h };
            var inside = new Grid { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), 12, 12), Children = { picture } };
            var card = new Border { Width = w + 4, Height = h + 4, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Child = inside, Cursor = Cursors.Hand, ToolTip = name };
            System.Windows.Automation.AutomationProperties.SetName(card, name);
            _cards.Add((id, card, picture));

            DispatcherTimer? timer = null;
            void Rest() { timer?.Stop(); timer = null; while (inside.Children.Count > 1) inside.Children.RemoveAt(1); }
            card.MouseEnter += (_, _) =>
            {
                if (Services.Motion.Reduced || still()) return;
                var alive = make(id);
                inside.Children.Add(alive.View);
                var clock = Stopwatch.StartNew();
                timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => { alive.Step(Math.Min(0.1, clock.Elapsed.TotalSeconds)); clock.Restart(); }, Dispatcher);
            };
            card.MouseLeave += (_, _) => Rest();
            card.IsVisibleChanged += (_, _) => { if (!card.IsVisible) Rest(); };
            card.MouseLeftButtonUp += (_, _) => { choose(id); Refresh(); };

            var label = new TextBlock { Text = name, FontSize = 11.5, Margin = new Thickness(2, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = w };
            Children.Add(new StackPanel { Margin = new Thickness(0, 0, 6, 8), Children = { card, label } });
        }
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); };   // what is chosen may have been changed elsewhere meanwhile
    }

    /// <summary>The one chosen now is marked; pictures drawn for another look are drawn again.</summary>
    public void Refresh()
    {
        string now = _now(), look = _drawnFor();
        foreach (var (id, card, _) in _cards)
            if (id == now) card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80));
        if (!IsVisible || _drawn == look) return;
        _drawn = look;
        // all of them at once would hold the page up as it opens
        foreach (var (id, _, picture) in _cards)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (_drawn != look) return;   // changed once more
                var alive = _make(id);
                alive.Step(0);
                picture.Source = Picture(alive.View);
            });
    }

    private RenderTargetBitmap Picture(FrameworkElement view)
    {
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
        view.Measure(_size);
        view.Arrange(new Rect(_size));
        view.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(_size.Width * k), (int)Math.Ceiling(_size.Height * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
        bmp.Render(view);
        bmp.Freeze();
        return bmp;
    }
}
