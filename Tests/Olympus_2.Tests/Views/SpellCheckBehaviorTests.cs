using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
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
    public void A_multi_line_box_is_checked_after_typing_and_the_box_stays_usable()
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
            for (var i = 0; i < 30; i++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(50); }
            Assert.Equal("Teh dose and recieve more", box.Text);
            Assert.Equal(2, SpellCheck.Find(box.Text).Count);
        }
        finally { window.Close(); SpellCheck.ResetForTests(); }
    }
}
