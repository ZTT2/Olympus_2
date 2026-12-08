using System.Globalization;
using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;
using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Send to reading: the testing dialog's focused reading (a reading box or an input page reading cell), the DICOM Viewer's
/// Send to reading entries, and the values each kind of measurement offers.
/// </summary>
public class SendToReadingTests
{
    public SendToReadingTests() => TestEnvironment.UseInvariantNumbers();

    private static SuiteTest Test(string id, string readings) => new()
    {
        Id = id, Name = "Test " + id, Section = "Section", Formula = "{x.average}", ResultUnit = "HU", Decimals = 1,
        Kind = SuiteTest.Numeric, Inputs = { new SuiteInput { Id = "x", Label = "Water", Readings = readings } }
    };

    private static TestSessionEditorViewModel Open(Units unit, Sites site, SuiteDefinition definition, FocusedReadingService service)
    {
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Physicist", assignment);
        return new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session) { FocusedReadings = service };
    }

    private static TestInputViewModel Input(TestSessionEditorViewModel editor, string id) =>
        editor.Tests.Single(t => t.Definition.Id == id).Inputs.Single();

    // ------------------------------------------------------------------ the focused reading

    [Fact]
    public void Without_a_focused_reading_nothing_can_be_sent()
    {
        var service = new FocusedReadingService();
        Assert.False(service.CanSend);
        Assert.Equal("Click a reading in the testing dialog first", service.Tip);
        Assert.Null(service.Send(12.3, "ROI mean"));
    }

    [AvaloniaFact]
    public void A_send_fills_the_focused_reading_box_and_moves_on_like_enter()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var service = new FocusedReadingService();
            var editor = Open(unit, site, new SuiteDefinition { Tests = { Test("t", "3") } }, service);
            var readings = Input(editor, "t").Readings;

            editor.ReadingFocused(readings[0]);
            Assert.True(service.CanSend);
            Assert.Contains("Water, reading 1", service.Tip);

            var sent = service.Send(12.3, "CT · Head, slice 2, Ellipse mean");
            Assert.NotNull(sent);
            Assert.Equal("12.3", readings[0].Value);
            Assert.Same(readings[1], service.Current?.Reading);
            Assert.Contains("From DICOM: CT · Head, slice 2, Ellipse mean", editor.InfoMessage);

            service.Send(4.5, "SD");
            service.Send(-1, "Min");
            Assert.Equal(new[] { "12.3", "4.5", "-1" }, readings.Select(r => r.Value));
            Assert.Null(service.Current);   // that was the last reading
            Assert.False(service.CanSend);
        }
    }

    [AvaloniaFact]
    public void A_send_to_an_input_page_cell_moves_down_its_column()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var service = new FocusedReadingService();
            var definition = new SuiteDefinition
            {
                Tests = { new SuiteTest { Id = "a", Name = "Owner", Section = "Section", Formula = "{data.p.c}", Kind = SuiteTest.Numeric } },
                Pages = { InputPageViewModelTests.Page() }
            };
            var editor = Open(unit, site, definition, service);
            var table = editor.InputPages.Single().Tables[0];
            var first = table.Rows[0].Cells[0];

            editor.PageCellFocused(table.Rows[0].Cells[2]);   // a choice cell is not a reading
            Assert.Null(service.Current);
            editor.PageCellFocused(first);
            Assert.Same(first, service.Current?.Cell);

            service.Send(7.25, "Distance length");

            Assert.Equal("7.25", first.Text);
            Assert.Same(table.Rows[1].Cells[0], service.Current?.Cell);
        }
    }

    [AvaloniaFact]
    public void Closing_the_dialog_clears_its_focused_reading()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var service = new FocusedReadingService();
            var editor = Open(unit, site, new SuiteDefinition { Tests = { Test("t", "1") } }, service);
            editor.ReadingFocused(Input(editor, "t").Readings[0]);
            Assert.NotNull(service.Current);

            editor.CancelCommand.Execute(null);

            Assert.True(editor.IsClosed);
            Assert.Null(service.Current);
        }
    }

    // ------------------------------------------------------------------ the viewer

    /// <summary>A viewer with one CT series open in its first pane.</summary>
    private static async Task<DicomViewerViewModel> Viewer(TempFolder t, FocusedReadingService service)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "A");
        var vm = new DicomViewerViewModel { FocusedReadings = service };
        await vm.ImportPathsAsync(new[] { t.Path });
        vm.OpenInPane(vm.Series.Single(), vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        vm.ActivePane = vm.Panes[0];
        return vm;
    }

    private static Annotation Draw(ViewerPaneViewModel pane, ViewerTool tool, PixelPoint from, PixelPoint to)
    {
        var a = pane.BeginShape(tool, from)!;
        pane.UpdateShape(to);
        pane.EndShape(to);
        return a;
    }

    private static ViewerMenuEntry? SendEntry(DicomViewerViewModel vm, Annotation under) =>
        ViewerContextMenu.Build(vm, vm.Panes[0], under).SingleOrDefault(e => e.Label == ViewerContextMenu.SendLabel);

    [AvaloniaFact]
    public async Task Each_kind_of_measurement_offers_its_own_values()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, new FocusedReadingService());
        var pane = vm.Panes[0];

        var distance = Draw(pane, ViewerTool.Distance, new PixelPoint(5, 5), new PixelPoint(25, 5));
        var angle = Draw(pane, ViewerTool.Angle, new PixelPoint(20, 10), new PixelPoint(10, 10));
        pane.BeginShape(ViewerTool.Angle, new PixelPoint(10, 20));
        pane.EndShape(new PixelPoint(10, 20));
        var roi = Draw(pane, ViewerTool.Ellipse, new PixelPoint(27, 27), new PixelPoint(37, 37));

        Assert.Equal("Length", Assert.Single(distance.Values).Name);
        var degrees = Assert.Single(angle.Values);
        Assert.Equal(("Angle", 90.0, "°"), (degrees.Name, degrees.Value, degrees.Unit));
        var names = roi.Values.Select(v => v.Name).ToList();
        Assert.Equal("Mean", names[0]);
        Assert.Equal(new[] { "Mean", "SD", "Min", "Max" }, names.Where(n => n != "Area"));
        Assert.Equal(Math.Round(roi.Stats!.Mean, 1), roi.Values[0].Value);

        // A distance or angle sends its one value; an ROI opens a submenu of its values.
        Assert.Null(SendEntry(vm, distance)!.Children);
        Assert.Equal(roi.Values.Select(v => v.Caption(CultureInfo.CurrentCulture)), SendEntry(vm, roi)!.Children!.Select(c => c.Label));

        var note = Draw(pane, ViewerTool.Text, new PixelPoint(40, 40), new PixelPoint(40, 40));
        Assert.Empty(note.Values);
        Assert.Null(SendEntry(vm, note));
    }

    [AvaloniaFact]
    public async Task Send_to_reading_is_disabled_with_the_hint_until_a_reading_is_focused()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var service = new FocusedReadingService();
            using var t = new TempFolder();
            using var vm = await Viewer(t, service);
            var distance = Draw(vm.Panes[0], ViewerTool.Distance, new PixelPoint(5, 5), new PixelPoint(25, 5));

            var off = SendEntry(vm, distance)!;
            Assert.False(off.IsEnabled);
            Assert.Equal(FocusedReadingService.NoReadingTip, off.ToolTip);
            Assert.False(vm.SendAnnotationToReadingCommand.CanExecute(distance));

            var changed = new List<string?>();
            vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            var editor = Open(unit, site, new SuiteDefinition { Tests = { Test("t", "2") } }, service);
            var readings = Input(editor, "t").Readings;
            editor.ReadingFocused(readings[0]);

            Assert.Contains(nameof(DicomViewerViewModel.CanSendToReading), changed);
            Assert.True(vm.CanSendToReading);
            Assert.True(vm.SendAnnotationToReadingCommand.CanExecute(distance));
            var on = SendEntry(vm, distance)!;
            Assert.True(on.IsEnabled);
            Assert.StartsWith("Send to Test t", on.ToolTip);

            on.Run();

            Assert.Equal(distance.Values[0].Value.ToString(CultureInfo.InvariantCulture), readings[0].Value);
            Assert.Same(readings[1], service.Current?.Reading);
            Assert.Contains("Sent Length", vm.StatusText);
        }
    }

    [AvaloniaFact]
    public async Task An_roi_sends_the_value_chosen_in_its_submenu_and_the_list_button_sends_the_mean()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var service = new FocusedReadingService();
            using var t = new TempFolder();
            using var vm = await Viewer(t, service);
            var roi = Draw(vm.Panes[0], ViewerTool.Ellipse, new PixelPoint(27, 27), new PixelPoint(37, 37));
            var editor = Open(unit, site, new SuiteDefinition { Tests = { Test("t", "2") } }, service);
            var readings = Input(editor, "t").Readings;
            editor.ReadingFocused(readings[0]);

            SendEntry(vm, roi)!.Children!.Single(c => c.Label.StartsWith("SD ")).Run();
            vm.SendAnnotationToReadingCommand.Execute(roi);

            var sd = roi.Values.Single(v => v.Name == "SD").Value;
            Assert.Equal(sd.ToString(CultureInfo.InvariantCulture), readings[0].Value);
            Assert.Equal(roi.Values[0].Value.ToString(CultureInfo.InvariantCulture), readings[1].Value);
            Assert.Null(service.Current);
        }
    }
}
