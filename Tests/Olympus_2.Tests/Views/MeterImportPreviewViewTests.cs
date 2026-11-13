using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Tests.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;

namespace Olympus_2.Tests.Views;

public class MeterImportPreviewViewTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_preview_draws_mappings_commands_and_only_shows_replacement_rows_when_needed(bool stored)
    {
        var table = MeterImportFixture.Table(); var current = new MeterImportFixture.Cells(table);
        if (stored) current.Entries.TableCell("t", "kvp", 1, "65");
        var vm = new MeterImportPreviewViewModel("kvp\n70", table, current);
        var view = new MeterImportPreviewView { DataContext = vm };
        var window = new Window { Width = 1400, Height = 1000, Content = view };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Single(view.GetVisualDescendants().OfType<ComboBox>());
            Assert.Equal(stored, view.FindControl<ListBox>("ChangesList")!.IsEffectivelyVisible);
            var footer = Assert.Single(view.GetVisualDescendants().OfType<DialogFooter>());
            Assert.Same(vm.ApplyCommand, footer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_PrimaryButton").Command);
            Assert.Same(vm.CancelCommand, footer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_CancelButton").Command);
            if (stored) Assert.Single(view.GetVisualDescendants().OfType<CheckBox>());
        }
        finally { window.Close(); }
    }
}
