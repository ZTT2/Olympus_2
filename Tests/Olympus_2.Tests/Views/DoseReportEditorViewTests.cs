using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>The dose report editor (D290): sized to the area it is shown over, and its Units used dropdown opens by click and keyboard.</summary>
public class DoseReportEditorViewTests
{
    private static (Window Window, DoseReportEditorView View) Show(double width, double height)
    {
        var site = new Sites { SiteID = 1, Name = "Test site" };
        var units = Enumerable.Range(1, 9)
            .Select(i => new Units { id = i, SiteID = 1, Modality = i % 2 == 0 ? Modalities.CT : Modalities.XRayRoom, Make = "Make", Model = $"Model {i}", Room = $"{100 + i}" })
            .ToList();
        var view = new DoseReportEditorView { DataContext = new DoseReportEditorViewModel(new ShadUI.DialogManager(), site, units, null) };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static FlyoutBase UnitsFlyout(DoseReportEditorView view) => FlyoutBase.GetAttachedFlyout(view.FindControl<TextBox>("UnitsBox")!)!;

    [AvaloniaFact]
    public void The_dialog_takes_the_area_less_the_margins_up_to_the_wide_editor_width()
    {
        var (window, view) = Show(1600, 1200);
        try
        {
            var frame = view.FindControl<Control>("Frame")!;
            Assert.Equal(1600 - 2 * 40, frame.Width);
            Assert.True(view.FindControl<ScrollViewer>("Body")!.MaxHeight > 640, "the body grows past the standard dialog body height");
        }
        finally { window.Close(); }

        (window, view) = Show(2400, 1200);
        try { Assert.Equal(1640, view.FindControl<Control>("Frame")!.Width); }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_click_or_Enter_on_Units_used_opens_the_dropdown()
    {
        var (window, view) = Show(1600, 1200);
        try
        {
            var box = view.FindControl<TextBox>("UnitsBox")!;
            var centre = box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), window)!.Value;
            window.MouseDown(centre, MouseButton.Left);
            window.MouseUp(centre, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(UnitsFlyout(view).IsOpen, "a click opens the dropdown");

            UnitsFlyout(view).Hide();
            Dispatcher.UIThread.RunJobs();
            box.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(UnitsFlyout(view).IsOpen, "Enter opens the dropdown");
            UnitsFlyout(view).Hide();
        }
        finally { window.Close(); }
    }
}
