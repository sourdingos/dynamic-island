using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>To-dos: looks and pictures kept the same on the list and in the history, weeks; the pictures' files.</summary>
[Collection("todo files")]
public class OwnTodoTests
{
    private sealed class Files : IDisposable
    {
        private readonly bool _readOnly = Settings.ReadOnly;
        private readonly string _history = TodoStore.FilePath, _pictures = PictureStore.Folder;
        public readonly string Dir = Path.Combine(Path.GetTempPath(), "atoll-things-" + Guid.NewGuid().ToString("N"));

        public Files() { Directory.CreateDirectory(Dir); TodoStore.FilePath = Path.Combine(Dir, "todo-history.json"); PictureStore.Folder = Path.Combine(Dir, "pictures"); Settings.ReadOnly = false; TodoStore.Forget(); }
        public void Dispose() { TodoStore.FilePath = _history; PictureStore.Folder = _pictures; Settings.ReadOnly = _readOnly; TodoStore.Forget(); Directory.Delete(Dir, true); }
    }

    private static readonly DateTime Now = new(2026, 12, 26, 12, 0, 0);   // a Saturday

    [Fact]
    public void A_change_is_seen_on_the_list_and_in_the_history()
    {
        using var files = new Files();
        var list = new List<WidgetTodo> { TodoStore.New(RichText.Of("  отправить отчёт ", "b2+9"), ["a.png"], Now) };
        var t = list[0];
        Assert.Equal(("отправить отчёт", "b0+9"), (t.Text, t.Format));
        TodoStore.Tick(t, true, Now);
        var h = Assert.Single(TodoStore.History);
        Assert.Equal((t.Id, t.Text, t.Format), (h.Id, h.Text, h.Format));
        Assert.Equal(["a.png"], h.Pictures);

        TodoStore.Change(t, RichText.Of("отправить счёт", "i0+3"), ["a.png", "b.png"]);
        Assert.Equal(("отправить счёт", "i0+3"), (h.Text, h.Format));
        Assert.Equal(["a.png", "b.png"], h.Pictures);
        Assert.True(TodoStore.Change(h, list, pictures: ["b.png"]));
        Assert.Equal(["b.png"], t.Pictures);
        Assert.Equal("отправить счёт", t.Text);

        TodoStore.Forget();                         // read again from its file
        h = Assert.Single(TodoStore.History);
        Assert.Equal(["b.png"], h.Pictures);
        TodoStore.Tick(t, false, Now);              // a wrong tick: known by its number, whatever its words are now
        Assert.Empty(TodoStore.History);
        TodoStore.Tick(t, true, Now);
        Assert.True(TodoStore.Tidy(list, Now.AddDays(1)));
        Assert.Empty(list);
        Assert.False(TodoStore.Change(TodoStore.History[0], list, RichText.Of("поправлено потом")));   // no longer on the list
        TodoStore.Return(TodoStore.History[0], list);
        Assert.Equal(("поправлено потом", "b.png"), (list[0].Text, Assert.Single(list[0].Pictures)));
    }

    [Fact]
    public void Older_ones_without_a_number_are_known_by_words_and_time()
    {
        using var files = new Files();
        var list = new List<WidgetTodo> { new() { Text = "старое", Done = true, DoneAt = Now }, new() { Text = "старое", Done = true, DoneAt = Now.AddHours(1) } };
        TodoStore.History.Add(new DoneTodo { Text = "старое", Done = Now.AddHours(1) });
        TodoStore.History.Add(new DoneTodo { Text = "старое", Done = Now });
        TodoStore.Change(list[0], RichText.Of("поправлено"));
        Assert.Equal(["старое", "поправлено"], TodoStore.History.Select(h => h.Text));
        Assert.True(list[0].Id.Length > 0 && TodoStore.History[1].Id == list[0].Id);
        TodoStore.Tick(list[1], false, Now);
        Assert.Equal("поправлено", Assert.Single(TodoStore.History).Text);
    }

    [Fact]
    public void Weeks_begin_and_are_called_as_the_language_has_it()
    {
        Assert.Equal(new DateTime(2026, 12, 21), TodoStore.WeekOf(Now));
        Assert.Equal(new DateTime(2026, 12, 21), TodoStore.WeekOf(new DateTime(2026, 12, 27, 23, 59, 0)));   // Sunday is the last day
        Assert.Equal(new DateTime(2026, 12, 28), TodoStore.WeekOf(new DateTime(2026, 12, 28)));
        string Name(int back) => TodoStore.WeekName(TodoStore.WeekOf(Now).AddDays(-7 * back), Now);
        Assert.Equal(["Эта неделя", "Прошлая неделя", "7–13 декабря", "30 ноября – 6 декабря"], new[] { Name(0), Name(1), Name(2), Name(3) });
        Assert.Equal("29 декабря 2025 – 4 января", TodoStore.WeekDays(new DateTime(2025, 12, 29), Now));
        Assert.Equal("15–21 декабря 2025", TodoStore.WeekDays(new DateTime(2025, 12, 15), Now));
    }

    [Fact]
    public void Pictures_are_files_of_their_own()
    {
        using var files = new Files();
        var picture = BitmapSource.Create(40, 30, 96, 96, PixelFormats.Bgr24, null, new byte[40 * 3 * 30], 40 * 3);
        var one = PictureStore.Add(picture);
        Assert.True(PictureStore.Has(one) && one.EndsWith(".png"));
        Assert.Equal((40, 30), (PictureStore.Read(one)!.PixelWidth, PictureStore.Read(one)!.PixelHeight));
        Assert.Equal(20, PictureStore.Read(one, 20)!.PixelWidth);
        var two = PictureStore.AddFile(PictureStore.PathOf(one));
        Assert.True(two != null && two != one && PictureStore.Has(two));
        Assert.Equal(40, PictureStore.Read(two!)!.PixelWidth);   // (read, its file is free again: it can go)
        var none = Path.Combine(files.Dir, "none.png");
        File.WriteAllText(none, "no picture");
        Assert.Null(PictureStore.AddFile(none));
        Assert.Null(PictureStore.AddFile(Path.Combine(files.Dir, "missing.png")));
        Assert.Null(PictureStore.AddFile(TodoStore.FilePath));
        Assert.Null(PictureStore.Read("missing.png"));
        Assert.False(PictureStore.Has(""));
        Assert.Equal(Path.Combine(PictureStore.Folder, "x.png"), PictureStore.PathOf(@"..\..\x.png"));   // a name is a name, not a way out of the folder

        Assert.Equal(0, PictureStore.Tidy([one], DateTime.Now));                 // nobody speaks of the second, but it is new
        Assert.Equal(1, PictureStore.Tidy([one], DateTime.Now.AddDays(2)));
        Assert.True(PictureStore.Has(one) && !PictureStore.Has(two!));
    }
}
