using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The Edit Site dialog lists its fields in the approved sample's order, and Tab follows it.</summary>
public class SiteEditorFieldOrderTests
{
    [AvaloniaFact]
    public void Site_name_comes_first_and_is_focused_then_Parent_facility()
    {
        var view = new SiteEditorView { DataContext = new SiteEditorViewModel(new DialogManager(), null) };
        var window = new Window { Width = 1600, Height = 1000, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            // Visual-tree order is the Tab order.
            var boxes = view.GetVisualDescendants().OfType<TextBox>().ToList();
            var labels = boxes.Select(b => b.GetValue(ControlAssist.LabelProperty)).ToList();
            Assert.Equal(["Site Name *", "Parent Facility *", "Address Line 1 *", "Address Line 2", "City *"], labels.Take(5));
            Assert.True(boxes[0].IsFocused);
        }
        finally
        {
            window.Close();
        }
    }
}
