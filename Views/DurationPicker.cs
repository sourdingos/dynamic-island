using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>Own: how long — hours, minutes and seconds, each on its <see cref="NumberWheel"/>. Enter in any of them is <see cref="Entered"/>.</summary>
public sealed class DurationPicker : StackPanel
{
    private readonly NumberWheel _h, _m, _s;
    private bool _setting;

    /// <summary>The user changed it.</summary>
    public event Action<TimeSpan>? Changed;
    public event Action? Entered;

    /// <param name="digits">The size of the digits.</param>
    /// <param name="ink">The colours by their names in the resources: the digits, the quieter names under them, the plate behind the chosen number.</param>
    public DurationPicker(double digits, string ink = "Fg", string quiet = "Fg2", string plate = "ChipBg", bool longNames = true)
    {
        Orientation = Orientation.Horizontal;
        _h = Wheel(23, 1); _m = Wheel(59, 1); _s = Wheel(59, 5);
        Children.Add(Named(_h, longNames ? L.T("часы") : L.T("ч")));
        Children.Add(Dots());
        Children.Add(Named(_m, longNames ? L.T("минуты") : L.T("мин")));
        Children.Add(Dots());
        Children.Add(Named(_s, longNames ? L.T("секунды") : L.T("с")));

        NumberWheel Wheel(int max, int step)
        {
            var w = new NumberWheel { Maximum = max, Step = step, Digits = digits, Ink = ink, Plate = plate };
            w.ValueChanged += (_, _) => { if (!_setting) Changed?.Invoke(Value); };
            w.Leave += by =>
            {
                var all = new[] { _h, _m, _s }!;
                int to = Array.IndexOf(all, w) + by;
                if (to >= 0 && to < all.Length) Keyboard.Focus(all[to]);
            };
            return w;
        }

        UIElement Named(NumberWheel w, string name)
        {
            AutomationProperties.SetName(w, name);
            var t = new TextBlock { Text = name, FontSize = Math.Clamp(digits * 0.4, 9, 11.5), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, quiet);
            return new StackPanel { MinWidth = longNames ? digits * 1.9 : 0, Children = { w, t } };
        }

        TextBlock Dots()
        {
            var t = new TextBlock { Text = ":", FontSize = digits * 0.8, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(digits * 0.08, Math.Round(digits * 1.3) * 1.5 - digits * 0.6, digits * 0.08, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, quiet);
            return t;
        }

        KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Entered?.Invoke(); } };
    }

    public TimeSpan Value
    {
        get => new(_h.Number, _m.Number, _s.Number);
        set
        {
            _setting = true;
            var v = value < TimeSpan.Zero ? TimeSpan.Zero : value >= TimeSpan.FromHours(24) ? new TimeSpan(23, 59, 59) : value;
            _h.Number = v.Hours; _m.Number = v.Minutes; _s.Number = v.Seconds;
            _setting = false;
        }
    }

    /// <summary>The minutes get the keyboard: that is what is set most.</summary>
    public void FocusMinutes() => Keyboard.Focus(_m);
}
