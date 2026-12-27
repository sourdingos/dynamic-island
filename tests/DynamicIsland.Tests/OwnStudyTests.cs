using System.IO;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

public class OwnStudyTests
{
    private static readonly DateTime Now = new(2027, 1, 11, 12, 0, 0);

    /// <summary>The teacher's list just as it came in a chat, with its slips and its empty lines.</summary>
    private const string Sent = """
        trip - поездка
        plan - план, планировать
        tip - совет
        cheap - дешевый
        expensive - дорогой
        floor - этаж, пол
        Central Park - центарльный парк
        remember - помнить
        take - брать, взять


        queue - очередь
        line - линия, очередь
        long - длинный
        always - всегда
        icon - икона


        before - до, перед, раньше
        after - после
        explore - исследовать
        on foot - пешком
        thing - вещь

        statue of Liberty - статья свободы
        buy - покупать
        ticket - билеты


        rent - снимать в аренду
        the best - самый лучшей, лучше всего
        walk - пешком идти, гулять
        shoes - туфли
        important - важно
        slow down - сбавить темп, "притормозить", не торопись
        sit - сидеть
        sit down - присаживаться
        the underground(брит)/the subway(амер.)/metro(рос. и др станы) - метро


        island - остров
        beach - пляж
        hour - час
        delicious - вкусный


        meal - еда
        have a meal - перекусить
        enough - достаточно
        traditional - традиционный
        restaurant - ресторан
        serve - подавать
        """;

    private static StudyBook Book(string? file = null) => new(file ?? Path.Combine(Path.GetTempPath(), "study-" + Guid.NewGuid().ToString("N") + ".json"));

    private static StudySet Take(StudyBook book, string text, string name = "Список", int pace = 0, StudySet? into = null, DateTime? now = null) =>
        book.Take(StudyText.Read(text), name, pace, into, now ?? Now);

    private static StudyWord Word(string term, string meaning) => new() { Term = term, Meaning = meaning };

    // ================================================================ a list as it is written

    [Fact]
    public void The_list_from_the_chat_is_understood_whole()
    {
        var d = StudyText.Read(Sent);
        Assert.Equal(41, d.Lines.Count);
        Assert.All(d.Lines, l => Assert.True(l.Fits && l.Doubt == StudyDoubt.None, l.Term));
        Assert.Equal([9, 5, 5, 3, 9, 4, 6], d.Lines.GroupBy(l => l.Portion).Select(g => g.Count()));
        Assert.Equal(["the underground", "the subway", "metro"], StudyWords.Ways(d.Lines.Single(l => l.Meaning == "метро").Term));
        Assert.Equal(["сбавить темп", "притормозить", "не торопись"], StudyWords.Meanings(d.Lines.Single(l => l.Term == "slow down").Meaning));
    }

    [Theory]
    [InlineData("queue - очередь", "queue", "очередь")]
    [InlineData("queue – очередь", "queue", "очередь")]
    [InlineData("queue—очередь - хвост", "queue—очередь", "хвост")]
    [InlineData("queue\tочередь", "queue", "очередь")]
    [InlineData("arise - arose - arisen\tвозникать", "arise - arose - arisen", "возникать")]
    [InlineData("arise - arose - arisen - возникать", "arise - arose - arisen", "возникать")]
    [InlineData("3. well-known - хорошо известный", "well-known", "хорошо известный")]
    [InlineData("• old-fashioned — старомодный, не модный", "old-fashioned", "старомодный, не модный")]
    [InlineData("- queue - очередь", "queue", "очередь")]
    [InlineData("очередь - queue", "queue", "очередь")]
    [InlineData("queue = очередь", "queue", "очередь")]
    [InlineData("statue  of   Liberty -  статуя Свободы ", "statue of Liberty", "статуя Свободы")]
    [InlineData("the underground(брит)/the subway(амер.) - метро", "the underground (брит)/the subway (амер.)", "метро")]
    [InlineData("TV - телевизор, TV", "TV", "телевизор, TV")]
    [InlineData("bank - банк - финансовый", "bank", "банк - финансовый")]
    public void A_line_falls_into_a_word_and_what_it_means(string line, string term, string meaning)
    {
        var l = Assert.Single(StudyText.Read(line).Lines);
        Assert.Equal((term, meaning), (l.Term, l.Meaning));
    }

    [Fact]
    public void What_is_not_clear_is_said()
    {
        var d = StudyText.Read("queue очередь\njust a remark\nqueue - хвост\nline -");
        Assert.Equal([StudyDoubt.Again, StudyDoubt.NoMeaning, StudyDoubt.NoMeaning], d.Lines.Select(l => l.Doubt));
        Assert.Equal("очередь, хвост", d.Lines[0].Meaning);
        Assert.Equal(StudyDoubt.Guessed, StudyText.Read("queue очередь").Lines[0].Doubt);
        Assert.False(d.Lines[1].Fits);
        Assert.Empty(StudyText.Read(" \n\n").Lines);
    }

    [Fact]
    public void A_programme_has_a_name_and_lessons()
    {
        var d = StudyText.Read("Программа: Английский с нуля\r\nТемп: 7\r\n\r\n# Урок 1. Поездка\r\ntrip - поездка\r\nplan - план\r\n\r\ntip - совет\r\n#Урок 2\r\nqueue - очередь\r\n");
        Assert.Equal(("Английский с нуля", 7), (d.Name, d.Pace));
        Assert.Equal(["Урок 1. Поездка", "Урок 2"], d.Lessons);
        Assert.Equal([(0, 0), (0, 0), (0, 1), (1, 0)], d.Lines.Select(l => (l.Lesson, l.Portion)));
    }

    /// <summary>The sample in the guide that comes with the program.</summary>
    [Fact]
    public void The_sample_in_the_guide_is_a_programme()
    {
        var d = StudyText.Read("Программа: Английский с нуля\nТемп: 7\n\n# Урок 1. Поездка\ntrip - поездка\nplan - план, планировать\n\nqueue - очередь\nline - линия, очередь\n\n# Урок 2. Неправильные глаголы\narise - arose - arisen - возникать");
        Assert.Equal(("Английский с нуля", 7), (d.Name, d.Pace));
        Assert.Equal(["Урок 1. Поездка", "Урок 2. Неправильные глаголы"], d.Lessons);
        Assert.Equal([(0, 0), (0, 0), (0, 1), (0, 1), (1, 0)], d.Lines.Select(l => (l.Lesson, l.Portion)));
        Assert.All(d.Lines, l => Assert.True(l.Fits && l.Doubt == StudyDoubt.None));
        Assert.Equal(("arise - arose - arisen", "возникать"), (d.Lines[4].Term, d.Lines[4].Meaning));
        // the text another program gives: a tab between, nothing else
        var tabs = StudyText.Read("queue\tочередь\nline\tлиния, очередь");
        Assert.Equal([("queue", "очередь"), ("line", "линия, очередь")], tabs.Lines.Select(l => (l.Term, l.Meaning)));
    }

    [Fact]
    public void Written_out_it_reads_the_same()
    {
        var text = "Программа: Проба\nТемп: 3\n\n# Урок 1\narise - arose - arisen\tвозникать\nbank\tбанк\tгде деньги\n\nplan - план, планировать\n\n# Урок 2\nqueue - очередь\n";
        var a = StudyText.Read(text);
        var set = Book().Take(a, a.Name, a.Pace, null, Now);
        var b = StudyText.Read(StudyText.Write(set));
        Assert.Equal((a.Name, a.Pace), (b.Name, b.Pace));
        Assert.Equal(a.Lessons, b.Lessons);
        Assert.Equal(a.Lines, b.Lines);
        Assert.Equal("где деньги", b.Lines[1].Note);
    }

    // ================================================================ one right answer

    [Fact]
    public void Words_that_could_both_be_right_never_meet()
    {
        StudyWord queue = Word("queue", "очередь"), line = Word("line", "линия, очередь"), walk = Word("walk", "пешком идти, гулять"), foot = Word("on foot", "пешком"), sit = Word("sit", "сидеть"), down = Word("sit down", "присаживаться"),
            wonderful = Word("wonderful", "чудесно"), fascinating = Word("fascinating", "замечательно");
        Assert.True(StudyWords.Clash(queue, line) && StudyWords.Clash(line, queue));
        Assert.True(StudyWords.Clash(walk, foot));
        Assert.True(StudyWords.Clash(sit, down));
        Assert.False(StudyWords.Clash(queue, walk));
        Assert.False(StudyWords.Clash(wonderful, fascinating));
        Assert.True(StudyWords.Clash(wonderful, fascinating, new HashSet<string> { StudyWords.Pair(fascinating, wonderful) }));
        Assert.True(StudyWords.Clash(Word("ёлка", "x"), Word("Елка", "y")));
        Assert.False(StudyWords.Clash(Word("the island", "остров"), Word("the beach", "пляж")));
    }

    [Fact]
    public void In_sixty_thousand_questions_there_is_one_right_answer_each()
    {
        var book = Book();
        Take(book, Sent);
        var all = book.Words.ToList();
        var random = new Random(7);
        int four = 0, asked = 0;
        for (int i = 0; i < 60_000; i++)
        {
            var w = all[random.Next(all.Count)];
            var q = StudyAsk.Choice(w, back: i % 2 == 1, book.Near(w), all, book.Alike, random)!;
            asked++;
            Assert.Contains(w, q.Options);
            var right = w.Facts.Meanings.ToHashSet();
            Assert.Equal(1, q.Options.Count(o => ReferenceEquals(o, w) || o.Facts.Meanings.Exists(right.Contains) || o.Facts.Name == w.Facts.Name));
            Assert.Equal(q.Options.Count, q.Options.Select(q.Said).Distinct().Count());
            if (q.Options.Count == 4) four++;
        }
        Assert.Equal(asked, four);
    }

    [Fact]
    public void Wrong_answers_look_like_the_right_one()
    {
        var book = Book();
        Take(book, Sent);
        var all = book.Words.ToList();
        var buy = all.Single(w => w.Term == "buy");
        var others = StudyAsk.Others(buy, book.Near(buy), all, 3, null, new Random(1));
        Assert.All(others, o => Assert.Equal('v', o.Facts.Kind));
        Assert.Equal('a', all.Single(w => w.Term == "delicious").Facts.Kind);
        Assert.Equal('w', all.Single(w => w.Term == "thing").Facts.Kind);
        Assert.Equal('p', all.Single(w => w.Term == "on foot").Facts.Kind);
        Assert.Equal('f', Word("arise - arose - arisen", "возникать").Facts.Kind);
    }

    [Fact]
    public void A_short_list_has_fewer_answers_and_a_single_word_none()
    {
        StudyWord a = Word("queue", "очередь"), b = Word("line", "линия, очередь"), c = Word("long", "длинный");
        Assert.Equal(2, StudyAsk.Choice(a, false, [a, b, c], [a, b, c], null, new Random(1))!.Options.Count);
        Assert.Null(StudyAsk.Choice(a, false, [a, b], [a, b], null, new Random(1)));
        Assert.Null(StudyAsk.Truth(a, [a, b], [a, b], null, new Random(1)));
    }

    [Fact]
    public void Each_of_the_pairs_has_one_partner()
    {
        var book = Book();
        Take(book, Sent);
        var all = book.Words.ToList();
        for (int seed = 0; seed < 300; seed++)
        {
            var five = StudyAsk.Pairs([all[seed % all.Count]], all, 5, null, new Random(seed));
            Assert.Equal(5, five.Count);
            foreach (var a in five) foreach (var b in five) Assert.Equal(ReferenceEquals(a, b), StudyWords.Clash(a, b));
        }
    }

    [Theory]
    [InlineData("queue", true, 5)]
    [InlineData("slow down", true, 8)]
    [InlineData("statue of Liberty", false, 3)]
    [InlineData("arise - arose - arisen", false, 3)]
    [InlineData("the subway (амер.) / metro", true, 9)]
    public void A_word_is_put_together_from_letters_a_phrase_from_words(string term, bool letters, int tiles)
    {
        var b = StudyAsk.Build(Word(term, "x"), new Random(3))!;
        Assert.Equal((letters, tiles), (b.Letters, b.Tiles.Length));
        Assert.Equal(b.Parts.Where(p => p != " ").Order(), b.Tiles.Order());
        Assert.False(b.Tiles.SequenceEqual(b.Parts.Where(p => p != " ")));
    }

    [Fact]
    public void What_can_not_be_put_together_is_not_asked() { Assert.Null(StudyAsk.Build(Word("I", "я"), new Random(1))); Assert.Null(StudyAsk.Build(Word("aaa", "x"), new Random(1))); }

    // ================================================================ when a word comes again

    [Fact]
    public void A_mistake_brings_a_word_back_sooner()
    {
        var w = Word("queue", "очередь");
        StudyPlan.Answer(w, true, Now);
        Assert.Equal((4, Now.AddHours(3)), (w.Score, w.Due));
        StudyPlan.Answer(w, true, Now.AddHours(3));
        Assert.Equal((3, Now.AddHours(27)), (w.Score, w.Due));
        StudyPlan.Answer(w, false, Now.AddHours(27));
        Assert.Equal((5, Now.AddHours(27.5)), (w.Score, w.Due));
        Assert.Equal((2, 1), (w.Right, w.Wrong));
        var t = Now.AddHours(28);
        for (int i = 0; i < 9; i++) { StudyPlan.Answer(w, true, t); t = w.Due!.Value; }
        Assert.Equal((0, true), (w.Score, w.Known));
    }

    [Fact]
    public void The_same_word_over_and_over_does_not_become_known_in_ten_minutes()
    {
        var w = Word("queue", "очередь");
        for (int i = 0; i < 20; i++) StudyPlan.Answer(w, true, Now.AddSeconds(30 * i));
        Assert.Equal((4, 20), (w.Score, w.Right));
        Assert.Equal(Now.AddHours(3), w.Due);
    }

    [Fact]
    public void That_is_right_too_takes_the_mistake_back()
    {
        var book = Book();
        Take(book, "wonderful - чудесно\nfascinating - замечательно\nplan - план");
        StudyWord a = book.Words.First(), b = book.Words.Skip(1).First();
        var was = book.Answer(a, false, Now);
        Assert.Equal((5, 1), (a.Score, a.Wrong));
        book.AlsoRight(a, b, was, Now);
        Assert.Equal((4, 0, 1), (a.Score, a.Wrong, a.Right));
        Assert.Equal((1, 0), (book.Today(Now).Right, book.Today(Now).Wrong));
        Assert.True(StudyWords.Clash(a, b, book.Alike));
    }

    [Fact]
    public void A_portion_a_day_and_the_forgotten_first()
    {
        var book = Book();
        Take(book, "a1 - раз\na2 - два\n\nb1 - три\nb2 - четыре\n\nc1 - пять");
        var fresh = book.Fresh(Now, 0);
        Assert.Equal(["a1", "a2"], fresh.Select(w => w.Term));
        book.Begin(fresh[0], Now);
        Assert.Equal(["a2"], book.Fresh(Now, 0).Select(w => w.Term));
        book.Begin(fresh[1], Now);
        Assert.Empty(book.Fresh(Now, 0));                              // enough for today
        Assert.Equal(["b1", "b2"], book.Fresh(Now, 0, another: true).Select(w => w.Term));
        Assert.Equal(["b1", "b2"], book.Fresh(Now.AddDays(1), 0).Select(w => w.Term));
        Assert.Equal(["b1"], book.Fresh(Now, 3).Select(w => w.Term));   // three a day: two are begun
        book.Answer(fresh[0], true, Now);
        book.Answer(fresh[1], false, Now);
        var later = Now.AddHours(4);
        Assert.Equal(["a2", "a1"], book.Next(5, [], more: true, later).Select(w => w.Term));
        Assert.Equal(["a2"], book.Next(1, book.Fresh(later, 0, true), more: true, later).Select(w => w.Term));
    }

    [Fact]
    public void A_list_without_empty_lines_is_not_a_portion_of_sixty_words()
    {
        var book = Book();
        var set = Take(book, string.Join("\n", Enumerable.Range(0, 61).Select(i => $"{(char)('a' + i % 26)}{(char)('a' + i / 26)}word - слово{(char)('а' + i % 30)}{i / 30}")));
        var portions = StudyPlan.Portions(set.Lessons[0]).ToList();
        Assert.Equal((6, 61), (portions.Count, portions.Sum(p => p.Count)));
        Assert.All(portions, p => Assert.InRange(p.Count, 10, 11));
        Assert.Equal(set.Words, portions.SelectMany(p => p));   // in their order
        for (int day = 0; day < 6; day++)
        {
            var fresh = book.Fresh(Now.AddDays(day), 0);
            Assert.Equal(portions[day], fresh);
            foreach (var w in fresh) book.Begin(w, Now.AddDays(day));
            Assert.Empty(book.Fresh(Now.AddDays(day), 0));
        }
        // the teacher's own portions stay as they are, a somewhat longer one too
        Assert.Single(StudyPlan.Portions(Take(book, string.Join("\n", Enumerable.Range(0, 15).Select(i => $"w{i} - с{i}")), "Другой").Lessons[0]));
        Assert.Equal([9, 5, 5, 3, 9, 4, 6], StudyPlan.Portions(Take(book, Sent, "Поездка").Lessons[0]).Select(p => p.Count));
    }

    [Fact]
    public void The_next_lesson_opens_when_the_last_is_nearly_known_or_after_its_days()
    {
        const string two = "# 1\na1 - раз\na2 - два\na3 - три\na4 - четыре\na5 - пять\n# 2\nb1 - шесть";
        var book = Book();
        var set = Take(book, two);
        Assert.Equal([true, false], set.Lessons.Select(l => l.Opened != null));
        foreach (var w in set.Lessons[0].Words.Take(4)) book.Knows(w, Now);
        Assert.True(set.Lessons[1].Opened != null);

        var paced = Take(Book(), two, pace: 7);
        Assert.False(StudyPlan.Open(paced, Now.AddDays(6)));
        Assert.True(StudyPlan.Open(paced, Now.AddDays(7)));
    }

    // ================================================================ a programme sent again, corrected

    [Fact]
    public void A_corrected_programme_keeps_what_is_known()
    {
        var book = Book();
        var set = Take(book, "# Урок 1\ntrip - поездка\nqeue - очередь\nold - старый\n# Урок 2\nline - линия", "Английский");
        foreach (var w in set.Lessons[0].Words) { book.Answer(w, true, Now); }
        Assert.Same(set, book.Named(" английский "));
        Take(book, "# Урок 1\ntrip - поездка, путешествие\nqueue - очередь\n# Урок 2\nline - линия, строка\nlong - длинный", "Английский", into: set, now: Now.AddDays(1));
        Assert.Single(book.Sets);
        var words = set.Words.ToDictionary(w => w.Term);
        Assert.Equal(["line", "long", "queue", "trip"], words.Keys.Order());
        Assert.Equal((4, "поездка, путешествие"), (words["trip"].Score, words["trip"].Meaning));
        Assert.Equal((4, 1), (words["queue"].Score, words["queue"].Right));   // the slip in the word itself is mended
        Assert.True(words["long"].New && set.Lessons[0].Opened != null);
    }

    [Fact]
    public void A_list_without_a_name_takes_no_other_ones_place()
    {
        var book = Book();
        Take(book, "queue - очередь", book.Free("Список от 27 декабря"));
        Assert.Equal("Список от 27 декабря (2)", book.Free("Список от 27 декабря"));
        Take(book, "sea - море", book.Free("Список от 27 декабря"));
        Assert.Equal("Список от 27 декабря (3)", book.Free("Список от 27 декабря"));
        Assert.Equal(2, book.Sets.Count);
        // and it is said how many words would go with a new text in a list's place: a mistyped one is the same word, not another
        var set = Take(book, "trip - поездка\ntiket - билет\nbeach - пляж", "Поездка");
        Assert.Equal(1, StudyBook.Gone(StudyText.Read("trip - поездка, путешествие\nticket - билет"), set));
        Assert.Equal(0, StudyBook.Gone(StudyText.Read(StudyText.Write(set)), set));
    }

    [Fact]
    public void Three_thousand_words_are_no_trouble()
    {
        var random = new Random(5);
        string Some(string of, int n) => string.Concat(Enumerable.Range(0, n).Select(_ => of[random.Next(of.Length)]));
        var text = new System.Text.StringBuilder();
        var said = new HashSet<string>();
        for (int i = 0; i < 3000; i++)
        {
            if (i % 100 == 0) text.AppendLine($"# Урок {i / 100 + 1}");
            else if (i % 10 == 0) text.AppendLine();
            string term;
            do term = Some("abcdefghiklmnoprstuvwy", 4 + i % 5); while (!said.Add(term));
            text.AppendLine($"{term} - {Some("абвгдежзиклмнопрстуфхчшя", 5 + i % 6)}, {Some("абвгдежзиклмнопрстуфхчшя", 6)}");
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var book = Book();
        var set = Take(book, text.ToString(), "База");
        Assert.Equal((3000, 30), (set.Words.Count(), set.Lessons.Count));
        foreach (var l in set.Lessons) l.Opened = Now;
        Take(book, text.ToString(), "База", into: set);   // the same once more: each word finds itself
        Assert.Equal(3000, set.Words.Count());
        var all = book.Words.ToList();
        for (int i = 0; i < 200; i++) Assert.Equal(4, StudyAsk.Choice(all[i * 14], false, book.Near(all[i * 14]), all, book.Alike, random)!.Options.Count);
        for (int i = 0; i < 200; i++) Assert.Equal(10, book.Fresh(Now, 0).Count);
        Assert.True(clock.Elapsed.TotalSeconds < 8, $"{clock.Elapsed.TotalSeconds:0.0} s");   // (it takes well under one; what grows with the square of a list would take minutes)
    }

    [Fact]
    public void What_is_kept_comes_back()
    {
        var file = Path.Combine(Path.GetTempPath(), "study-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var book = Book(file);
            Assert.True(book.Empty);
            var set = Take(book, Sent, "Поездка");
            var w = set.Words.First();
            var was = book.Answer(w, false, Now);
            book.AlsoRight(w, set.Words.Last(), was, Now);
            book.Save(wait: true);
            var again = Book(file);
            Assert.False(again.Empty);
            Assert.Equal((41, 7), (again.Words.Count(), again.Words.Select(x => x.Portion).Distinct().Count()));
            Assert.Equal((w.Score, w.Due, w.Begun, 1), (again.Words.First().Score, again.Words.First().Due, again.Words.First().Begun, again.Today(Now).Right));
            Assert.True(StudyWords.Clash(again.Words.First(), again.Words.Last(), again.Alike));
            Assert.Equal(1, again.Streak(Now));
        }
        finally { File.Delete(file); }
    }

    // ================================================================ by itself, now and then

    [Fact]
    public void The_moments_of_a_day_lie_within_it_and_apart()
    {
        for (int seed = 0; seed < 2000; seed++)
        {
            var m = StudyPlan.Moments(seed, 6, 10 * 60, 21 * 60);
            Assert.Equal(6, m.Count);
            Assert.InRange(m[0], 600, 1260);
            Assert.InRange(m[^1], 600, 1260);
            Assert.All(m.Zip(m.Skip(1)), p => Assert.True(p.Second - p.First >= 30, $"{seed}: {string.Join(", ", m)}"));
        }
        Assert.Equal(StudyPlan.Moments(5, 6, 600, 1260), StudyPlan.Moments(5, 6, 600, 1260));
        Assert.NotEqual(StudyPlan.Moments(5, 6, 600, 1260), StudyPlan.Moments(6, 6, 600, 1260));
        Assert.Equal(2, StudyPlan.Moments(1, 40, 600, 660).Count);              // an hour holds two
        Assert.All(StudyPlan.Moments(1, 4, 22 * 60, 2 * 60), t => Assert.InRange(t, 1320, 1560));   // over midnight
        Assert.Equal([600, 780, 960, 1140], StudyPlan.Steps(180, 600, 1260));
    }

    [Fact]
    public void A_moment_waits_for_a_good_time_but_not_long()
    {
        int[] m = [600, 700, 800];
        Assert.Equal(-1, StudyPlan.Reached(m, 599, -1));
        Assert.Equal(600, StudyPlan.Reached(m, 630, -1));
        Assert.Equal(-1, StudyPlan.Reached(m, 641, -1));
        Assert.Equal(-1, StudyPlan.Reached(m, 630, 600));
        Assert.Equal(800, StudyPlan.Reached(m, 805, 600));   // the one between is gone: they don't pile up
    }

    [Fact]
    public void Days_in_a_row()
    {
        var today = DateOnly.FromDateTime(Now);
        var days = new Dictionary<DateOnly, StudyDay>();
        Assert.Equal(0, StudyPlan.Streak(days, today));
        for (int i = 1; i <= 3; i++) days[today.AddDays(-i)] = new StudyDay { Right = 1 };
        Assert.Equal(3, StudyPlan.Streak(days, today));      // today isn't over
        days[today] = new StudyDay { Wrong = 1 };
        Assert.Equal(4, StudyPlan.Streak(days, today));
        days[today.AddDays(-2)] = new StudyDay();
        Assert.Equal(2, StudyPlan.Streak(days, today));
    }

    private static Settings Set(Action<Settings>? how = null)
    {
        var s = new Settings { StudyFrom = 600, StudyTo = 1260, StudyTimes = 6 };
        how?.Invoke(s);
        return s;
    }

    [Fact]
    public void A_word_comes_once_at_each_moment_and_is_quiet_when_told()
    {
        var s = Set();
        var day = Now.Date;
        int came = 0;
        for (int m = 0; m < StudyPlan.Midnight; m++)
        {
            int at = StudyNotices.Reached(s, day.AddMinutes(m));
            if (at < 0) continue;
            came++;
            StudyNotices.Done(s, day.AddMinutes(m), at);
        }
        Assert.Equal(6, came);
        Assert.Equal((0, -1), StudyNotices.Ahead(s, day.AddHours(21)));
        Assert.Equal(6, StudyNotices.Ahead(s, day.AddDays(1).AddHours(9)).Left);

        s.StudyQuietOn = day.AddDays(1);
        Assert.True(StudyNotices.Quiet(s, day.AddDays(1).AddHours(15)));
        Assert.Equal(-1, StudyNotices.Reached(s, day.AddDays(1).AddHours(20)));
        Assert.False(StudyNotices.Quiet(s, day.AddDays(2).AddHours(15)));
        s.StudyPops = false;
        Assert.Equal(-1, StudyNotices.Reached(s, day.AddDays(2).AddHours(20)));
    }

    [Fact]
    public void Three_without_an_answer_are_enough_for_a_day()
    {
        var s = Set();
        Assert.False(StudyNotices.Missed(s, Now));
        Assert.False(StudyNotices.Missed(s, Now));
        Assert.True(StudyNotices.Missed(s, Now));
        Assert.True(StudyNotices.Quiet(s, Now));
        Assert.False(StudyNotices.Quiet(s, Now.AddDays(1)));
        Assert.Equal(0, s.StudyMissed);
    }

    [Fact]
    public void Hours_that_go_over_midnight_belong_to_the_day_they_began()
    {
        var s = Set(x => { x.StudyFrom = 20 * 60; x.StudyTo = 2 * 60; x.StudyEvery = 60; });
        Assert.Equal((Now.Date, 21 * 60), StudyNotices.Clock(s, Now.Date.AddHours(21)));
        Assert.Equal((Now.Date, 25 * 60), StudyNotices.Clock(s, Now.Date.AddHours(25)));
        Assert.Equal([1200, 1260, 1320, 1380, 1440, 1500], StudyNotices.Moments(s, Now.Date));
        StudyNotices.Done(s, Now.Date.AddHours(24), 1440);
        Assert.Equal(1500, StudyNotices.Reached(s, Now.Date.AddHours(25).AddMinutes(5)));
        s.StudyQuietOn = Now.Date;
        Assert.True(StudyNotices.Quiet(s, Now.Date.AddHours(25)));
    }

    [Fact]
    public void A_lesson_is_told_of_the_evening_before_and_an_hour_before()
    {
        // Now is a Monday noon; the lesson is on Tuesday at five
        var s = Set(x => { x.StudyLessons = [new StudyHour { Day = DayOfWeek.Tuesday, At = 17 * 60 }]; x.StudyRemindAt = 19 * 60; });
        Assert.Equal(DayOfWeek.Monday, Now.DayOfWeek);
        Assert.Equal(Now.Date.AddDays(1).AddHours(17), StudyNotices.NextLesson(s.StudyLessons, Now));
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, Now, 5, Now, null));
        var evening = Now.Date.AddHours(19);
        Assert.Equal(StudyNotices.Kind.LessonTomorrow, StudyNotices.Due(s, evening, 5, Now, null));
        StudyNotices.Told(s, StudyNotices.Kind.LessonTomorrow, evening);
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, evening.AddMinutes(1), 5, Now, null));   // no second card the same evening
        var before = Now.Date.AddDays(1).AddHours(16);
        Assert.Equal(StudyNotices.Kind.LessonSoon, StudyNotices.Due(s, before, 0, Now, null));
        StudyNotices.Told(s, StudyNotices.Kind.LessonSoon, before);
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, before.AddMinutes(30), 0, Now, null));
        Assert.Equal(Now.Date.AddDays(8).AddHours(17), StudyNotices.NextLesson(s.StudyLessons, Now.Date.AddDays(1).AddHours(17)));
        s.StudyLessonRemind = false;
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, Now.Date.AddDays(8).AddHours(16), 0, Now.Date.AddDays(7), null));
    }

    [Fact]
    public void It_is_time_to_repeat_once_a_day_and_only_if_there_is_something()
    {
        var s = Set(x => x.StudyRemindAt = 19 * 60);
        var evening = Now.Date.AddHours(19);
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, evening.AddMinutes(-1), 5, Now, null));
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, evening, 0, Now, null));
        Assert.Equal(StudyNotices.Kind.Repeat, StudyNotices.Due(s, evening, 5, Now, null));
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, evening.AddHours(4), 5, Now, null));    // too late in the day
        StudyNotices.Told(s, StudyNotices.Kind.Repeat, evening);
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, evening.AddMinutes(5), 5, Now, null));
        s.StudyAgainAt = evening.AddHours(1);
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, evening.AddMinutes(59), 5, Now, null));
        Assert.Equal(StudyNotices.Kind.Repeat, StudyNotices.Due(s, evening.AddMinutes(60), 5, Now, null));
        StudyNotices.Told(s, StudyNotices.Kind.Repeat, evening.AddHours(1));
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, evening.AddMinutes(61), 5, Now, null));
        Assert.Equal(StudyNotices.Kind.Repeat, StudyNotices.Due(s, evening.AddDays(1), 5, Now, null));
    }

    [Fact]
    public void After_three_days_without_a_word_it_is_said_once_a_week()
    {
        var s = Set(x => x.StudyRemind = false);
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, Now, 5, Now.AddDays(-2), null));
        Assert.Equal(StudyNotices.Kind.LongAgo, StudyNotices.Due(s, Now, 5, Now.AddDays(-3), null));
        StudyNotices.Told(s, StudyNotices.Kind.LongAgo, Now);
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, Now.AddDays(6), 5, Now.AddDays(-3), null));
        Assert.Equal(StudyNotices.Kind.LongAgo, StudyNotices.Due(s, Now.AddDays(7), 5, Now.AddDays(-3), null));
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(s, Now.AddDays(7), 5, null, null));          // no words, nothing to forget
        Assert.Equal(StudyNotices.Kind.Started, StudyNotices.Due(Set(), Now, 5, Now, Now.AddMinutes(-1)));
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(Set(), Now, 0, Now, Now.AddMinutes(-1)));
        Assert.Equal(StudyNotices.Kind.None, StudyNotices.Due(Set(), Now, 5, Now, Now.AddMinutes(1)));
    }

    // ================================================================ a file

    [Fact]
    public void A_text_is_read_in_whatever_encoding_it_is()
    {
        const string text = "queue - очередь\nёлка - fir";
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        Assert.Equal(text, StudyFile.Decode(new System.Text.UTF8Encoding(false).GetBytes(text)));
        Assert.Equal(text, StudyFile.Decode([0xEF, 0xBB, 0xBF, .. new System.Text.UTF8Encoding(false).GetBytes(text)]));
        Assert.Equal(text, StudyFile.Decode(System.Text.Encoding.GetEncoding(1251).GetBytes(text)));
        Assert.Equal(text, StudyFile.Decode([0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes(text)]));
    }

    [Fact]
    public void A_table_and_a_Word_document_give_their_words()
    {
        var csv = StudyText.Read(StudyFile.Table("queue;очередь;стоять\r\nline;\"линия; очередь\"\r\nlong;длинный"));
        Assert.Equal([("queue", "очередь", "стоять"), ("line", "линия; очередь", ""), ("long", "длинный", "")], csv.Lines.Select(l => (l.Term, l.Meaning, l.Note)));
        Assert.Equal(("line", "линия, очередь"), StudyText.Read(StudyFile.Table("queue,очередь\nline,\"линия, очередь\"\n")).Lines.Select(l => (l.Term, l.Meaning)).Last());

        var file = Path.Combine(Path.GetTempPath(), "study-" + Guid.NewGuid().ToString("N") + ".docx");
        try
        {
            using (var zip = System.IO.Compression.ZipFile.Open(file, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
                w.Write("""
                    <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>
                    <w:p><w:r><w:t># Урок 1</w:t></w:r></w:p>
                    <w:p><w:r><w:t xml:space="preserve">trip </w:t></w:r><w:r><w:t>– поездка</w:t></w:r></w:p>
                    <w:p/>
                    <w:p><w:r><w:t>plan</w:t><w:tab/><w:t>план</w:t></w:r></w:p>
                    <w:tbl><w:tr><w:tc><w:p><w:r><w:t>beach</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>пляж</w:t></w:r></w:p></w:tc></w:tr></w:tbl>
                    </w:body></w:document>
                    """);
            Assert.True(StudyFile.Takes(file));
            var d = StudyText.Read(StudyFile.Read(file));
            Assert.Equal(["Урок 1"], d.Lessons);
            Assert.Equal([("trip", "поездка", 0), ("plan", "план", 1), ("beach", "пляж", 1)], d.Lines.Select(l => (l.Term, l.Meaning, l.Portion)));
        }
        finally { File.Delete(file); }
        Assert.False(StudyFile.Takes("photo.png"));
        Assert.False(StudyFile.Takes("a.doc"));
        Assert.True(StudyFile.Takes(@"C:\Слова\Урок 1.TXT"));
    }

    // ================================================================ the two editions

    [Fact]
    public void The_island_has_the_tab_switched_off_and_an_older_file_gets_it_so()
    {
        Assert.Equal(["TabStudy"], new Settings().HiddenTabs);
        var old = new Settings { HiddenTabs = ["TabChat"], OwnVersion = 11 };
        old.BringOwn();
        Assert.Equal(["TabChat", "TabStudy"], old.HiddenTabs);
        old.HiddenTabs.Remove("TabStudy");      // switched on by hand: it stays on
        old.BringOwn();
        Assert.Equal(["TabChat"], old.HiddenTabs);
    }

    [Fact]
    public void The_edition_for_learning_follows_nothing_whatever_a_profile_brings()
    {
        // (Edition.Study is not switched here: other tests run beside this one)
        var s = new Settings();
        s.ForStudy();
        Assert.Empty(s.HiddenTabs);
        Assert.Contains("study", s.HomeWidgets.Keys);
        Assert.False(s.CaptureHidden);
        Assert.False(s.TrackUsage || s.TrackGames || s.MirrorNotifications || s.HomeActions || s.HomeMusic || s.HomeWeather);
        var brought = new Settings { MirrorNotifications = true, TrackUsage = true, LayoutFix = true, SweepWithGame = true, CommandHotkey = "Alt+Space", SweepHotkey = "F8", MangaEvery = 6, OwnVersion = 12 };
        brought.LeaveOutForStudy();
        Assert.False(brought.MirrorNotifications || brought.TrackUsage || brought.LayoutFix || brought.SweepWithGame);
        Assert.Equal(("", "", 0), (brought.CommandHotkey, brought.SweepHotkey, brought.MangaEvery));
    }

    [Fact]
    public void The_list_it_comes_with_is_whole()
    {
        using var s = typeof(StudyBook).Assembly.GetManifestResourceStream("DynamicIsland.Assets.study.first.txt")!;
        using var r = new StreamReader(s);
        var d = StudyText.Read(r.ReadToEnd());
        Assert.Equal(("Поездка", 41, 7), (d.Name, d.Lines.Count, d.Lines.Select(l => l.Portion).Distinct().Count()));
        Assert.All(d.Lines, l => Assert.True(l.Fits && l.Doubt == StudyDoubt.None, l.Term));
    }
}
