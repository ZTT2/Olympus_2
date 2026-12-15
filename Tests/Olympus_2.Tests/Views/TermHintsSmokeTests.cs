using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Controls;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

public class TermHintsSmokeTests
{
    [AvaloniaFact]
    public void A_text_with_hints_shows_in_a_window_and_changes_text_without_failing()
    {
        var text = new TextBlock { Text = "Check the air kerma and the kVp.", TextWrapping = Avalonia.Media.TextWrapping.Wrap, Width = 300 };
        TermHints.SetIsEnabled(text, true);
        var window = new Window { Content = text, Width = 400, Height = 200 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            text.Text = "No terms here.";
            Dispatcher.UIThread.RunJobs();
            text.Text = "AGD and HVL";
            Dispatcher.UIThread.RunJobs();
            Assert.True(text.Focusable);
        }
        finally { window.Close(); }
    }
}
