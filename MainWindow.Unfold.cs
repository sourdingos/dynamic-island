using System.Windows;
using System.Windows.Media.Animation;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: a notice that tells of several things at once unfolds into a list of them, right where it stands: by a click on it or on its
/// arrow. Unfolded it waits as long as the pointer is on it. (Beside the open island, and passed over to Home, it is one line: a click
/// on that opens what it is about.)
/// </summary>
public partial class MainWindow
{
    private Func<UIElement>? _toastList;

    private bool ToastUnfolded => _toastList != null && ToastMore.Visibility == Visibility.Visible;

    /// <summary>A new notice begins folded, with an arrow if there is a list under it.</summary>
    private void FoldToast(Func<UIElement>? list)
    {
        _toastList = list;
        ToastMore.Visibility = Visibility.Collapsed;
        ToastMore.Child = null;
        ToastUnfold.Visibility = list == null ? Visibility.Collapsed : Visibility.Visible;
        ToastUnfold.Content = "\uE70D";
    }

    private Size UnfoldedToast()
    {
        double wide = ToastMore.Width + ToastView.Margin.Left + ToastView.Margin.Right;
        ToastView.Measure(new Size(wide, double.PositiveInfinity));
        return new Size(wide, ToastView.DesiredSize.Height);
    }

    private void UnfoldToast(bool on)
    {
        if (_mode != Mode.Toast || _toastList == null || on == ToastUnfolded) return;
        if (on)
        {
            ToastMore.Child ??= _toastList();
            ToastMore.Visibility = Visibility.Visible;
            ToastMore.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Services.Motion.Paced(260))) { BeginTime = TimeSpan.FromMilliseconds(60) });
        }
        else ToastMore.Visibility = Visibility.Collapsed;
        ToastUnfold.Content = on ? "\uE70E" : "\uE70D";
        ToastUnfold.ToolTip = on ? L.T("Свернуть список") : L.T("Показать список");
        // it is being read: it goes some time after the pointer has left it
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(on ? 8 : 4);
        if (!Island.IsMouseOver) _toastTimer.Start();
        Kick(1.5);
        MorphTo(TargetSize(Mode.Toast));
    }

    private void ToastUnfold_Click(object sender, RoutedEventArgs e) => UnfoldToast(!ToastUnfolded);
}
