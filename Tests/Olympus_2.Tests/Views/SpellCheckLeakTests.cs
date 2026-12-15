using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Services;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

[Collection("SpellCheck")]
public class SpellCheckLeakTests
{
    private sealed class Fake : ISpellEngine
    {
        public bool IsCorrect(string word) => true;
        public System.Collections.Generic.IReadOnlyList<string> Suggest(string word) => [];
    }

    [AvaloniaFact]
    public void A_box_taken_out_of_the_window_leaves_nothing_in_the_adorner_layer()
    {
        SpellCheck.Engine = new Fake();
        var panel = new StackPanel();
        var window = new Window { Content = panel, Width = 400, Height = 300 };
        try
        {
            window.Show();
            var layer = Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(panel)!;
            var before = layer.Children.Count;
            var box = new TextBox { AcceptsReturn = true };
            SpellCheckBehavior.SetIsEnabled(box, true);
            panel.Children.Add(box);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before + 1, layer.Children.Count);
            panel.Children.Clear();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, layer.Children.Count);
        }
        finally { window.Close(); SpellCheck.ResetForTests(); }
    }
}
