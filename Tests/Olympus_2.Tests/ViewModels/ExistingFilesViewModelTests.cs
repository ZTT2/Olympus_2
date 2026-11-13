using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The existing files prompt: the names already in the folder and the one-time choice.</summary>
public class ExistingFilesViewModelTests
{
    private static readonly string[] Names = { "1-page-table.csv", "1-page-cells.csv" };

    [Fact]
    public void Replace_All_sets_the_result_and_calls_back_once()
    {
        var calls = new List<ExistingFileChoice>();
        var vm = new ExistingFilesViewModel(Names, calls.Add);

        vm.ReplaceAllCommand.Execute(null);

        Assert.Equal(ExistingFileChoice.ReplaceAll, vm.Result);
        Assert.Equal(new[] { ExistingFileChoice.ReplaceAll }, calls);
    }

    [Fact]
    public void Keep_Both_sets_the_result()
    {
        var vm = new ExistingFilesViewModel(Names, _ => { });

        vm.KeepBothCommand.Execute(null);

        Assert.Equal(ExistingFileChoice.KeepBoth, vm.Result);
    }

    [Fact]
    public void Cancel_sets_the_result()
    {
        var vm = new ExistingFilesViewModel(Names, _ => { });

        vm.CancelCommand.Execute(null);

        Assert.Equal(ExistingFileChoice.Cancel, vm.Result);
    }

    [Fact]
    public void A_second_choice_after_the_first_is_ignored()
    {
        var calls = new List<ExistingFileChoice>();
        var vm = new ExistingFilesViewModel(Names, calls.Add);

        vm.KeepBothCommand.Execute(null);
        vm.CancelCommand.Execute(null);
        vm.ReplaceAllCommand.Execute(null);

        Assert.Equal(ExistingFileChoice.KeepBoth, vm.Result);
        Assert.Equal(new[] { ExistingFileChoice.KeepBoth }, calls);
    }

    [Fact]
    public void The_view_model_lists_every_existing_file_name()
    {
        var vm = new ExistingFilesViewModel(Names, _ => { });

        Assert.Equal(Names, vm.FileNames);
    }

    [AvaloniaFact]
    public void The_view_shows_the_names_and_three_buttons()
    {
        var vm = new ExistingFilesViewModel(Names, _ => { });
        var view = new ExistingFilesView { DataContext = vm };
        var window = new Window { Width = 720, Height = 800, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            foreach (var name in Names) Assert.Contains(name, texts);

            // The header's icon-only Close button has no text; the three choices are the buttons with text.
            var buttons = view.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).Where(c => c is not null).ToList();
            Assert.Equal(3, buttons.Count);
            Assert.Contains("Replace All", buttons);
            Assert.Contains("Keep Both", buttons);
            Assert.Contains("Cancel", buttons);
        }
        finally
        {
            window.Close();
        }
    }
}
