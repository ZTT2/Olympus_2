using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Services;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

[Collection("SpellCheck")]
public class SpellCheckBehaviorTests
{
    private sealed class Fake : ISpellEngine
    {
        public bool IsCorrect(string word) => !word.Equals("teh", StringComparison.OrdinalIgnoreCase) && !word.Equals("recieve", StringComparison.OrdinalIgnoreCase);
        public IReadOnlyList<string> Suggest(string word) => ["the"];
    }

    [AvaloniaFact]
    public async Task A_multi_line_box_is_checked_after_typing_and_the_box_stays_usable()
    {
        SpellCheck.Engine = new Fake();
        var box = new TextBox { AcceptsReturn = true, Width = 400, Height = 100, Text = "Teh dose and recieve" };
        SpellCheckBehavior.SetIsEnabled(box, true);
        var window = new Window { Content = box, Width = 500, Height = 300 };
        try
        {
            window.Show();
            box.Focus();
            box.CaretIndex = box.Text!.Length;
            window.KeyTextInput(" more");
            for (var i = 0; i < 100 && SpellCheckBehavior.MarksOf(box).Count == 0; i++) await Task.Delay(50);   // awaiting lets the timer run
            Assert.Equal("Teh dose and recieve more", box.Text);
            Assert.Equal(["Teh", "recieve"], SpellCheckBehavior.MarksOf(box).Select(m => m.Word));
            Assert.InRange(SpellCheckBehavior.ChecksOf(box), 1, 2);   // once when shown, once after the pause; not once per key
        }
        finally { window.Close(); SpellCheck.ResetForTests(); }
    }

    [AvaloniaFact]
    public void The_dictionary_of_this_computer_answers_off_the_UI_thread()
    {
        SpellCheck.ResetForTests();
        SpellCheck.NameSource = () => [];
        try
        {
            if (SpellCheck.Engine is null) Assert.Skip("This computer has no English dictionary.");
            var found = Task.Run(() => SpellCheck.Find("The chamber wass checked")).GetAwaiter().GetResult();
            Assert.Equal("wass", Assert.Single(found).Word);
        }
        finally { SpellCheck.ResetForTests(); }
    }
}
