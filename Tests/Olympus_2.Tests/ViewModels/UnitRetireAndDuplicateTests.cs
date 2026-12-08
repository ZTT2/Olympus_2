using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Retire Unit…, Return to Service and Duplicate Unit (ranked improvements 29 and 43).</summary>
public class UnitRetireAndDuplicateTests
{
    private static readonly DateTime RetiredOn = new(2026, 11, 30);

    private sealed class RecordingPage : EquipmentManagerViewModel
    {
        public List<(string Title, string Message, bool Success)> Messages { get; } = new();

        protected override void NotifyUser(string title, string message, bool success = true) => Messages.Add((title, message, success));
    }

    private static Units AddUnit(Sites site, string serial, string modality = Modalities.XRayRoom, string make = "Siemens", string model = "Ysio")
    {
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = modality, Make = make, Model = model, SerialNumber = serial, Room = "7" });
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    private static (Window Window, DialogHost Host) ShowDialogs(EquipmentManagerViewModel page)
    {
        var host = new DialogHost { Manager = page.Dialog };
        return (TestWindows.Show(new Grid { Children = { host } }, 1600, 1000), host);
    }

    private static T? OpenDialog<T>(DialogHost host) where T : class
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<T>().FirstOrDefault();
    }

    private static void Press(DialogHost host, string text)
    {
        Dispatcher.UIThread.RunJobs();
        var button = host.GetVisualDescendants().OfType<Button>().First(b =>
            (b.Content as string ?? string.Join(" ", b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))).Trim() == text);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // ------------------------------------------------------------------ the model

    [Fact]
    public void Retire_and_return_to_service_round_trip_and_the_due_state()
    {
        using var db = TestDatabase.Create();
        var (site, old) = db.AddSiteAndUnit("Retire Site", "SN-OLD");
        var successor = AddUnit(site, "SN-NEW");
        var intervals = TestSchedule.GetIntervals();
        Assert.Equal(DueState.NeverTested, TestSchedule.Evaluate(old, intervals, DateTime.Today).State);

        EquipmentManager.RetireUnit(old.id!.Value, RetiredOn, "  End of life ", successor.id);
        var retired = EquipmentManager.GetUnit(old.id.Value)!;
        Assert.True(retired.IsRetired);
        Assert.Equal(UnitServiceStatus.Retired, retired.ServiceStatus);
        Assert.Equal(RetiredOn, retired.RetiredDate);
        Assert.Equal("End of life", retired.RetiredReason);
        Assert.Equal(successor.id, retired.ReplacedByUnitID);

        var due = TestSchedule.Evaluate(retired, intervals, DateTime.Today);
        Assert.Equal(DueState.Retired, due.State);
        Assert.Equal("Retired", due.StateText);
        Assert.Null(due.NextDue);
        Assert.False(due.NeedsAttention);
        Assert.Equal(WorkState.NotScheduled, UnitWork.Of(due.State, default, hasOpenTask: false));

        var units = EquipmentManager.GetUnits();
        Assert.Equal($"Retired on {RetiredOn.ToString("d", System.Globalization.CultureInfo.CurrentCulture)} · Replaced by Siemens Ysio (S/N SN-NEW)",
            EquipmentManager.LineageText(retired, units));
        Assert.Equal("Replaces Siemens Ysio (S/N SN-OLD)", EquipmentManager.LineageText(successor, units));
        Assert.Throws<InvalidOperationException>(() => EquipmentManager.RetireUnit(old.id.Value, RetiredOn, null, null));

        EquipmentManager.ReturnToService(old.id.Value);
        var back = EquipmentManager.GetUnit(old.id.Value)!;
        Assert.False(back.IsRetired);
        Assert.Null(back.ServiceStatus);
        Assert.Null(back.RetiredDate);
        Assert.Null(back.RetiredReason);
        Assert.Null(back.ReplacedByUnitID);
        Assert.Equal(DueState.NeverTested, TestSchedule.Evaluate(back, intervals, DateTime.Today).State);
        Assert.Null(EquipmentManager.LineageText(successor, EquipmentManager.GetUnits()));
    }

    [Fact]
    public void A_replacement_is_another_unit_of_the_same_site()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("Site A", "SN-A");
        var (_, elsewhere) = db.AddSiteAndUnit("Site B", "SN-B");

        Assert.Throws<InvalidOperationException>(() => EquipmentManager.RetireUnit(unit.id!.Value, RetiredOn, null, unit.id));
        Assert.Throws<InvalidOperationException>(() => EquipmentManager.RetireUnit(unit.id!.Value, RetiredOn, null, elsewhere.id));
        Assert.False(EquipmentManager.GetUnit(unit.id!.Value)!.IsRetired);
    }

    [Fact]
    public void Dashboard_charts_and_the_unit_pipeline_leave_retired_units_out()
    {
        using var db = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        var (site, kept) = db.AddSiteAndUnit("Charts Site", "SN-KEPT");
        var retired = AddUnit(site, "SN-GONE", Modalities.CT, "GE", "Revolution");
        EquipmentManager.RetireUnit(retired.id!.Value, RetiredOn, null, null);

        var charts = DashboardCharts.Load(EquipmentManager.GetUnits(), EquipmentManager.GetSites(), DateTime.Today);
        var modality = charts.Single(c => c.Title == DashboardCharts.ByModality);
        Assert.Equal(1, modality.Values.Sum(v => v.Count));
        Assert.DoesNotContain(modality.Values, v => v.Name == Modalities.CT);
        Assert.Equal(1, charts.Single(c => c.Title == DashboardCharts.ByDueState).Values.Sum(v => v.Count));

        var pipeline = Olympus_2.Models.Boards.UnitPipeline.Load(DateTime.Today);
        var listed = pipeline.SelectMany(c => c.Units).Select(u => u.Due.Unit.id).ToList();
        Assert.Contains(kept.id, listed);
        Assert.DoesNotContain(retired.id, listed);
    }

    [Fact]
    public void Duplicate_of_copies_the_make_model_and_interval_but_not_the_serial_room_or_history()
    {
        var source = new Units
        {
            id = 4, SiteID = 2, Modality = Modalities.CT, Make = "GE", Model = "Revolution", ReferenceModelID = 9, TestIntervalMonths = 6,
            SerialNumber = "SN-1", Room = "CT 1", LocalID = "CT-A", LastTested = new DateTime(2026, 1, 1), CurrentStatus = "Pass",
            PhotoPath = "x.png", Notes = "Notes", ServiceStatus = UnitServiceStatus.OutOfService
        };

        var copy = Units.DuplicateOf(source);

        Assert.Null(copy.id);
        Assert.Equal((2, Modalities.CT, "GE", "Revolution", 9, 6), (copy.SiteID!.Value, copy.Modality, copy.Make, copy.Model, copy.ReferenceModelID!.Value, copy.TestIntervalMonths!.Value));
        Assert.Null(copy.SerialNumber);
        Assert.Null(copy.Room);
        Assert.Null(copy.LocalID);
        Assert.Null(copy.LastTested);
        Assert.Null(copy.CurrentStatus);
        Assert.Null(copy.PhotoPath);
        Assert.Null(copy.Notes);
        Assert.Null(copy.ServiceStatus);
    }

    // ------------------------------------------------------------------ the Equipment Manager

    [AvaloniaFact]
    public void The_units_list_hides_retired_units_until_show_retired_is_ticked()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, kept) = db.AddSiteAndUnit("List Site", "SN-KEPT");
            var retired = AddUnit(site, "SN-GONE");
            EquipmentManager.RetireUnit(retired.id!.Value, RetiredOn, "Removed", null);

            var page = new RecordingPage();
            page.SelectSite(site.SiteID);
            Assert.True(page.SiteHasRetiredUnits);
            Assert.False(page.SelectUnit(retired.id));
            Assert.True(page.SelectUnit(kept.id));
            Assert.False(page.SelectedUnitIsRetired);

            page.ShowRetired = true;
            Assert.True(page.SelectUnit(retired.id));
            Assert.True(page.SelectedUnitIsRetired);
            Assert.True(page.SelectedUnit!.IsRetired);
            Assert.StartsWith("Retired on ", page.SelectedUnit.Lineage);
            Assert.True(page.Testing.IsUnitRetired);
            Assert.False(page.Testing.CanAddTest);
            Assert.Equal(UnitTestingViewModel.RetiredText, page.Testing.NewTestTip);

            page.ShowRetired = false;
            Assert.False(page.SelectUnit(retired.id));
            page.Reveal(site.SiteID, retired.id);   // a search result or link brings the retired units back
            Assert.True(page.ShowRetired);
            Assert.True(page.SelectedUnitIsRetired);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Retire_unit_from_the_menu_then_return_it_to_service()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, old) = db.AddSiteAndUnit("Menu Site", "SN-OLD");
            var successor = AddUnit(site, "SN-NEW");
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);
            page.SelectUnit(old.id);

            page.RetireSelectedUnitCommand.Execute(null);
            var retire = Assert.IsType<RetireUnitViewModel>(OpenDialog<RetireUnitViewModel>(host));
            Assert.Equal(new[] { RetireUnitViewModel.NoReplacement, "Siemens Ysio (S/N SN-NEW)", RetireUnitViewModel.AddReplacementLabel },
                retire.ReplacementOptions.Select(o => o.Label));
            retire.RetiredDate = null;
            retire.RetireCommand.Execute(null);
            Assert.NotNull(retire.RetiredDateError);
            Assert.False(EquipmentManager.GetUnit(old.id!.Value)!.IsRetired);

            retire.RetiredDate = RetiredOn;
            retire.Reason = "Replaced";
            retire.SelectedReplacement = retire.ReplacementOptions[1];
            retire.RetireCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var stored = EquipmentManager.GetUnit(old.id.Value)!;
            Assert.True(stored.IsRetired);
            Assert.Equal(successor.id, stored.ReplacedByUnitID);
            Assert.Contains(("Unit Manager", "Unit retired", true), page.Messages);
            Assert.False(page.SelectUnit(old.id));   // hidden now
            Assert.True(page.SelectUnit(successor.id));
            Assert.Equal("Replaces Siemens Ysio (S/N SN-OLD)", page.SelectedUnit!.Lineage);

            page.ShowRetired = true;
            page.SelectUnit(old.id);
            page.ReturnSelectedUnitToServiceCommand.Execute(null);
            Press(host, "Cancel");
            Assert.True(EquipmentManager.GetUnit(old.id.Value)!.IsRetired);
            page.ReturnSelectedUnitToServiceCommand.Execute(null);
            Press(host, "Return to Service");
            Assert.False(EquipmentManager.GetUnit(old.id.Value)!.IsRetired);
            Assert.Contains(("Unit Manager", "Unit returned to service", true), page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Add_replacement_unit_now_opens_the_editor_with_the_site_modality_and_room_and_links_the_new_unit()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Philips", Model = "DigitalDiagnost" });
            var (site, old) = db.AddSiteAndUnit("Replacement Site", "SN-OLD");
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);
            page.SelectUnit(old.id);

            page.RetireSelectedUnitCommand.Execute(null);
            var retire = Assert.IsType<RetireUnitViewModel>(OpenDialog<RetireUnitViewModel>(host));
            retire.SelectedReplacement = retire.ReplacementOptions.Single(o => o.AddsNew);
            retire.RetireCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var editor = Assert.IsType<UnitEditorViewModel>(OpenDialog<UnitEditorViewModel>(host));
            Assert.True(editor.IsNew);
            Assert.Equal("Add Replacement Unit", editor.DialogTitle);
            Assert.Equal(Modalities.XRayRoom, editor.Modality);
            Assert.Equal("3", editor.Room);
            Assert.Null(editor.SerialNumber);
            Assert.Null(EquipmentManager.GetUnit(old.id!.Value)!.ReplacedByUnitID);

            editor.Make = "Philips";
            editor.Model = "DigitalDiagnost";
            editor.SerialNumber = "SN-PHILIPS";
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(editor.ValidationMessage);

            var added = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-PHILIPS");
            Assert.Equal(added.id, EquipmentManager.GetUnit(old.id.Value)!.ReplacedByUnitID);
            Assert.Equal(site.SiteID, added.SiteID);
            Assert.Contains(("Unit Manager", "Replacement unit added", true), page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Duplicate_unit_opens_the_editor_on_a_copy_and_saves_only_on_add()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            var (site, source) = db.AddSiteAndUnit("Duplicate Site", "SN-SOURCE");
            source.TestIntervalMonths = 6;
            source.LocalID = "XR-1";
            EquipmentManager.EditUnit(source);
            var componentId = ReferenceComponents.AddComponent(new ReferenceComponent { Kind = ReferenceComponentKind.Collimator, Make = "GE", Model = "LEHR" });
            ReferenceComponents.Fit(source.id!.Value, componentId, "COL-1", "Main collimator");
            var page = new RecordingPage();
            var (window, host) = ShowDialogs(page);
            page.SelectSite(site.SiteID);
            page.SelectUnit(source.id);
            var before = EquipmentManager.GetUnits().Count;

            // Cancelled: nothing is saved.
            page.DuplicateSelectedUnitCommand.Execute(null);
            var cancelled = Assert.IsType<UnitEditorViewModel>(OpenDialog<UnitEditorViewModel>(host));
            cancelled.CancelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, EquipmentManager.GetUnits().Count);

            page.DuplicateSelectedUnitCommand.Execute(null);
            var editor = Assert.IsType<UnitEditorViewModel>(OpenDialog<UnitEditorViewModel>(host));
            Assert.True(editor.IsNew);
            Assert.Equal("Duplicate Unit", editor.DialogTitle);
            Assert.Equal((Modalities.XRayRoom, "Siemens", "Ysio"), (editor.Modality, editor.Make, editor.Model));
            Assert.Equal(6, editor.SelectedInterval!.Months);
            Assert.Null(editor.SerialNumber);
            Assert.Null(editor.Room);
            Assert.Null(editor.LocalID);

            editor.SaveCommand.Execute(null);   // the serial number is still to fill
            Assert.NotNull(editor.SerialNumberError);
            Assert.Equal(before, EquipmentManager.GetUnits().Count);

            editor.SerialNumber = "SN-COPY";
            editor.Room = "4";
            editor.SaveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(editor.ValidationMessage);

            var copy = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-COPY");
            Assert.Equal((site.SiteID, Modalities.XRayRoom, "Siemens", "Ysio", 6, "4"),
                (copy.SiteID, copy.Modality, copy.Make, copy.Model, copy.TestIntervalMonths, copy.Room));
            Assert.Null(copy.LocalID);
            Assert.Null(copy.LastTested);
            Assert.Empty(TestManager.GetSessions(copy.id!.Value));
            var fitted = Assert.Single(ReferenceComponents.GetFitted(copy.id.Value));
            Assert.Equal((componentId, "Main collimator"), (fitted.ComponentId, fitted.Label));
            Assert.Null(fitted.SerialNumber);
            Assert.Single(ReferenceComponents.GetFitted(source.id.Value));
            Assert.Contains(("Unit Manager", "Unit added", true), page.Messages);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_unit_editor_offers_retired_only_for_a_retired_unit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Editor Site", "SN-ED");
        var editor = new UnitEditorViewModel(new DialogManager(), site, unit);
        Assert.DoesNotContain(UnitServiceStatus.Retired, editor.ServiceStatusOptions);
        Assert.True(editor.CanChangeServiceStatus);

        EquipmentManager.RetireUnit(unit.id!.Value, RetiredOn, null, null);
        var retired = new UnitEditorViewModel(new DialogManager(), site, EquipmentManager.GetUnit(unit.id.Value));
        Assert.Contains(UnitServiceStatus.Retired, retired.ServiceStatusOptions);
        Assert.Equal(UnitServiceStatus.Retired, retired.ServiceStatus);
        Assert.False(retired.CanChangeServiceStatus);
    }
}
