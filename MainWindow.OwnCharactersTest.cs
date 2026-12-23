#if DEBUG   // a look at our characters: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; characters": the rat, the hamster and the die in every mood, on one sheet and in the capsule; the die is thrown.</summary>
public partial class MainWindow
{
    private async Task OwnCharactersAsync(string folder, Action<string, bool> check)
    {
        SavePicture(CharacterView.MoodSheet(["rat", "hamster", "d20"]), Path.Combine(folder, "characters.png"));
        check("all three can be chosen", new[] { "rat", "hamster", "d20" }.All(id => CharacterView.All.Any(a => a.Id == id)));
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(900);
        var die = new CharacterView { Kind = "d20" };
        var seen = new HashSet<int>();
        for (int i = 0; i < 400; i++) { int was = die.Rolled; die.Emote(); if (die.Rolled == was) { check("thrown, it stops at another number", false); break; } seen.Add(die.Rolled); }
        check($"thrown 400 times it has shown {seen.Count} numbers, from {seen.Min()} to {seen.Max()}", seen.Count == 20 && seen.Min() == 1 && seen.Max() == 20);
        var cat = new CharacterView { Kind = "cat" };
        cat.Cheer();
        check("no other character is thrown", cat.Rolled == 20);
        foreach (var id in new[] { "rat", "hamster", "d20" })
        {
            _settings.Character = id;
            Character.Kind = MenuBuddy.Kind = id;
            UpdateEyesVisibility();
            await Task.Delay(500);
            Character.Cheer();
            await Task.Delay(300);
            var bmp = Grab(70);
            bmp.Save(Path.Combine(folder, $"character-{id}.png"));
        }
        _settings.Character = "eyes";
        Character.Kind = MenuBuddy.Kind = "eyes";
    }
}
#endif
