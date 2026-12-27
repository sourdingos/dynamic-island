#if DEBUG   // a look at the to-do list: not in the release build
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; todo": dates by themselves, what is done goes into the history; that by weeks and by days; a thing written in on the
/// spot, here and there, with looks; pictures from the clipboard and from a file, seen large, taken away.
/// </summary>
public partial class MainWindow
{
    /// <summary>A picture of nobody's screen: a few windows of plain colours with lines of "text".</summary>
    private static BitmapSource MadeUpShot(int w, int h, int seed)
    {
        var rnd = new Random(seed);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            Brush One(byte a, byte b, byte c) => new SolidColorBrush(Color.FromRgb(a, b, c));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb((byte)rnd.Next(30, 120), 60, (byte)rnd.Next(90, 200)), Color.FromRgb(20, (byte)rnd.Next(40, 160), 120), 40), null, new Rect(0, 0, w, h));
            for (int i = 0; i < 3; i++)
            {
                var r = new Rect(w * (0.06 + 0.24 * i), h * (0.1 + 0.12 * i), w * 0.44, h * 0.52);
                dc.DrawRoundedRectangle(One(246, 246, 248), null, r, 12, 12);
                dc.DrawRoundedRectangle(One(214, 216, 224), null, new Rect(r.X, r.Y, r.Width, 30), 12, 12);
                for (int k = 0; k < 9; k++) dc.DrawRectangle(One(150, 152, 162), null, new Rect(r.X + 24, r.Y + 52 + k * 24, r.Width * (0.4 + rnd.NextDouble() * 0.45), 8));
            }
        }
        var picture = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        picture.Render(dv);
        picture.Freeze();
        return picture;
    }

    private async Task OwnTodoAsync(string folder, Action<string, bool> check)
    {
        TodoStore.FilePath = System.IO.Path.Combine(folder, "todo-history-demo.json");
        try { System.IO.File.Delete(TodoStore.FilePath); } catch (System.IO.IOException) { }
        TodoStore.Forget();
        PictureStore.Folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "atoll-test-pictures");
        try { System.IO.Directory.Delete(PictureStore.Folder, true); } catch (System.IO.IOException) { }
        var now = DateTime.Now;
        var list = _settings.WidgetTodos;
        list.Clear();
        AddTodo("Полить цветы"); AddTodo("Записаться к врачу"); AddTodo("Купить подарок Ане"); AddTodo("  Отправить отчёт ");
        check("dated by themselves, trimmed", list.Count == 4 && list.All(t => t.Created is { } c && (DateTime.Now - c).TotalSeconds < 5) && list[0].Text == "Отправить отчёт");
        list[1].Created = now.AddDays(-1); list[2].Created = now.AddDays(-3);
        TodoStore.Tick(list[2], true, now);
        check("ticked: in the history at once, still on the list", TodoStore.History is [{ Text: "Записаться к врачу" }] && list.Count == 4 && list[2].DoneAt != null);
        foreach (var (text, back) in new[] { ("Забрать посылку", 1), ("Оплатить интернет", 1), ("Продлить домен example.com", 1), ("Поменять резину", 7), ("Заказать билеты", 8), ("Сделать резервную копию", 9), ("Собрать документы", 16), ("Отдать книгу", 17), ("Починить кран", 40) })
            TodoStore.History.Add(new DoneTodo { Text = text, Created = now.AddDays(-back - 2), Done = now.Date.AddDays(-back).AddHours(11 + text.Length % 7) });
        list[0].Format = "b0+9"; list[1].Text = "Купить подарок Ане: https://example.com/gifts";

        TabHome.IsChecked = true;
        _settings.HomeWidgets.Clear();
        _settings.HomeWidgets["todo"] = "M"; _settings.HomeWidgets["timer"] = "S"; _settings.HomeWidgets["reminders"] = "M";
        BuildHome();
        _pinnedOpen = true;
        Expand();
        await Task.Delay(1200);
        Snap(folder, "todo-home");
        OpenHomeWidget("todo");
        await Task.Delay(700);
        static string NameOf(DependencyObject d) => System.Windows.Automation.AutomationProperties.GetName(d);
        Border Named(string name) => Within(HomeBig).OfType<Border>().First(b => b.IsVisible && NameOf(b) == name);
        List<FormatBox> Boxes() => Within(HomeBig).OfType<FormatBox>().Where(b => b.IsVisible).ToList();
        IEnumerable<string> Said() => Within(HomeBig).OfType<TextBlock>().Where(t => t.IsVisible).Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text);
        Grid Words(string text) => (Grid)VisualTreeHelper.GetParent(Within(HomeBig).OfType<TextBlock>().First(t => t.IsVisible && new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text == text));
        void Press(UIElement e) => e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonDownEvent });

        // ---- a new one with a look and a picture
        var field = Boxes().First();
        field.Focus();
        await TypeInto(field, "Починить отчёт");
        field.Select(9, 5); field.Toggle(Looks.Bold);
        try { Clipboard.SetImage(MadeUpShot(1600, 900, 3)); } catch (System.Runtime.InteropServices.COMException) { }
        ApplicationCommands.Paste.Execute(null, field);
        await _pictureComes; await Task.Delay(700);
        Snap(folder, "todo-new");
        check($"a picture pasted belongs to the one being written: {_todoNew.Pictures.Count}", _todoNew.Pictures.Count == 1 && PictureStore.Has(_todoNew.Pictures[0]) && field.Value.Text == "Починить отчёт");
        KeyOn(field, Key.Enter);
        await Task.Delay(500);
        check("Enter adds it with both", list.Count == 5 && list[0] is { Text: "Починить отчёт", Format: "b9+5", Pictures.Count: 1 } && field.Blank && _todoNew.Pictures.Count == 0);

        // ---- written in on the spot
        Press(Words("Полить цветы"));
        await Task.Delay(400);
        var box = Boxes().Last();
        check("pressed in its words it is written in there", box != field && box.Value.Text == "Полить цветы");
        box.ToEnd();
        await TypeInto(box, " и фикус");
        box.Select(9, 0);
        box.Toggle(Looks.Italic);
        await Task.Delay(100);
        Snap(folder, "todo-writing");
        Press(Words("Отправить отчёт"));   // another one: this one is kept
        await Task.Delay(400);
        check("another pressed: the first is kept, the second written in: " + list[4].Text + " " + list[4].Format, list[4] is { Text: "Полить цветы и фикус", Format: "i7+5" } && Boxes().Last().Value is { Text: "Отправить отчёт", Format: "b0+9" });
        box = Boxes().Last();
        box.ToEnd(); await TypeInto(box, "!!!");
        KeyOn(box, Key.Escape);
        await Task.Delay(300);
        check("Esc: as it was", list[1].Text == "Отправить отчёт" && Boxes().Count == 1 && _homeOpen?.Id == "todo");
        Snap(folder, "todo-open");

        // ---- the history, by weeks
        PressAndLetGo(Named(L.T("История")));
        await Task.Delay(600);
        Snap(folder, "todo-weeks");
        var weeks = Within(HomeBig).OfType<Border>().Where(b => b.Uid.StartsWith("week:")).ToList();
        check($"by weeks: {string.Join(", ", weeks.Select(NameOf))}", weeks.Count >= 4 && NameOf(weeks[0]) == L.T("Эта неделя") && NameOf(weeks[1]) == L.T("Прошлая неделя") && Said().Contains("Поменять резину") && !Said().Contains("Отдать книгу"));
        PressAndLetGo(weeks[2]);
        await Task.Delay(300);
        check("an older one unfolded", Said().Contains("Отдать книгу"));
        PressAndLetGo(Within(HomeBig).OfType<Border>().First(b => b.Uid.StartsWith("week:")));
        await Task.Delay(300);
        check("this one folded", !Said().Contains("Забрать посылку") && Said().Contains("Поменять резину"));
        _todoWeeks.Clear();
        PressAndLetGo(Named(L.T("По дням")));
        await Task.Delay(400);
        Snap(folder, "todo-history");
        check("by days", _settings.TodoByDays && Said().Contains(L.T("Вчера")) && Said().Contains("Продлить домен example.com") && Said().Contains("Починить кран"));
        PressAndLetGo(Named(L.T("По неделям")));
        await Task.Delay(300);

        // ---- in the history too: words and pictures
        Press(Words("Записаться к врачу"));
        await Task.Delay(400);
        box = Boxes().Last();
        box.Select(0, 10); box.Toggle(Looks.Struck);
        try { Clipboard.SetImage(MadeUpShot(700, 1200, 8)); } catch (System.Runtime.InteropServices.COMException) { }
        ApplicationCommands.Paste.Execute(null, box);
        await Task.Delay(700);
        var entry = TodoStore.History[0];
        check($"in the history: looks and a picture ({entry.Format}, {entry.Pictures.Count}); the list, where it still stands, has them too", entry is { Format: "s0+10", Pictures.Count: 1 } && list.Find(t => t.Done) is { Format: "s0+10" } l && l.Pictures.SequenceEqual(entry.Pictures));
        var file = System.IO.Path.Combine(folder, "a-file.png");
        using (var fs = System.IO.File.Create(file)) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(MadeUpShot(1280, 720, 21))); enc.Save(fs); }
        var second = PictureStore.AddFile(file);
        TodoStore.Change(entry, list, pictures: [.. entry.Pictures, second!]);
        System.IO.File.WriteAllText(System.IO.Path.ChangeExtension(file, ".jpg"), "no picture");
        check("a file: a copy of it; what is none isn't taken", second != null && PictureStore.Has(second) && PictureStore.AddFile(System.IO.Path.ChangeExtension(file, ".jpg")) == null);
        System.IO.File.Delete(file); System.IO.File.Delete(System.IO.Path.ChangeExtension(file, ".jpg"));
        PressAndLetGo(Named(L.T("Дела"))); PressAndLetGo(Named(L.T("История")));
        await Task.Delay(800);
        Snap(folder, "todo-pictures");
        var small = Within(HomeBig).OfType<Border>().Where(b => b.Uid.StartsWith("picture:")).ToList();
        check($"its pictures, small: {small.Count}", small.Count == 2 && small.All(b => b.Background is ImageBrush));

        // ---- large
        PressAndLetGo(small[1]);
        await Task.Delay(900);
        var viewer = Application.Current.Windows.OfType<PictureViewer>().Single();
        SweepShot(folder, "todo-viewer");
        TextBlock Bar() => FindAll<TextBlock>(viewer).First(t => t.Text.Contains('×'));
        check($"seen large, over the whole screen: {viewer.ActualWidth:0}×{viewer.ActualHeight:0}, «{Bar().Text}»", Bar().Text.StartsWith(L.F("{0} из {1}", 2, 2)) && Bar().Text.Contains("1280×720") && viewer.ActualHeight >= SystemParameters.PrimaryScreenHeight - 1);
        KeyOn(viewer, Key.Left);
        check($"the other one: «{Bar().Text}»", Bar().Text.Contains("700×1200"));
        KeyOn(viewer, Key.D1);
        check($"dot for dot: «{Bar().Text}»", Bar().Text.EndsWith("100%"));
        KeyOn(viewer, Key.Add);
        check($"larger: «{Bar().Text}»", Bar().Text.EndsWith("125%"));
        KeyOn(viewer, Key.Delete); KeyOn(viewer, Key.Delete);
        await Task.Delay(300);
        check("both taken away, it closes; the history has none", !Application.Current.Windows.OfType<PictureViewer>().Any() && entry.Pictures.Count == 0 && list.Find(t => t.Done)!.Pictures.Count == 0);
        PictureStore.Tidy(list.SelectMany(t => t.Pictures), DateTime.Now);
        int soon = System.IO.Directory.GetFiles(PictureStore.Folder).Length;
        PictureStore.Tidy(list.SelectMany(t => t.Pictures), DateTime.Now.AddDays(2));
        check($"files nobody speaks of go after a day: {soon} → {System.IO.Directory.GetFiles(PictureStore.Folder).Length}", soon == 3 && System.IO.Directory.GetFiles(PictureStore.Folder).Length == 1);

        TodoStore.Return(TodoStore.History[1], list); TodosChanged();
        check("brought back from it", list.Count == 6 && list[0] is { Text: "Забрать посылку", Done: false } && TodoStore.History.All(h => h.Text != "Забрать посылку"));
        CloseHomeWidget();
        _todoDay = default;
        list.Find(t => t.Done)!.DoneAt = now.AddDays(-1);
        if (TodoStore.Tidy(list, now)) TodosChanged();
        check("a new day: what was done has left the list, not the history", list.Count == 5 && list.All(t => !t.Done) && TodoStore.History.Any(h => h.Text == "Записаться к врачу"));
        await Task.Delay(300);
        Snap(folder, "todo-card");
        _settings.HomeWidgets.Clear(); BuildHome();
        try { System.IO.Directory.Delete(PictureStore.Folder, true); } catch (System.IO.IOException) { }
    }
}
#endif
