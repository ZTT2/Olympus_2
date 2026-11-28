using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>WP-50 sweep of review slice A20: the small bugs of the Testing tab, the user editor and the unit editor that a test could reproduce.</summary>
public class SweepA20Tests
{
    private static UnitTestingViewModel Open(Units unit, Sites site, List<string> toasts)
    {
        var testing = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, message, _) => toasts.Add(message));
        testing.Load(unit, site);
        return testing;
    }

    // A20-12: a refresh after Mark Sent kept neither the selected test nor the Internal Copy tick.
    [AvaloniaFact]
    public void A_refresh_after_Mark_Sent_keeps_the_selected_test_and_the_Internal_Copy_tick()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var siteId = TestingTestData.AddSite("Refresh Site");
            var unit = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-REF", null);
            var session = TestingTestData.CompleteSession(unit, DateTime.Today.AddDays(-2));
            TestManager.Sign(session.Id!.Value, "Tester", "PhD");
            var testing = Open(EquipmentManager.GetUnit(unit.id!.Value)!, EquipmentManager.GetSite(siteId)!, new List<string>());
            testing.SelectedSession = testing.Sessions.Single();
            testing.InternalCopy = true;

            testing.MarkSentCommand.Execute(null);

            Assert.Equal(session.Id, testing.SelectedSession?.Id);
            Assert.NotNull(testing.SelectedSession!.Delivery);        // the reloaded row, not the old object
            Assert.True(testing.InternalCopy);
            Assert.True(testing.CanMarkAcknowledged);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // A20-12: switching to another unit still clears the tick and the selection.
    [AvaloniaFact]
    public void Loading_another_unit_still_clears_the_Internal_Copy_tick_and_the_selection()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var siteId = TestingTestData.AddSite("Switch Site");
            var one = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-ONE", null);
            var two = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-TWO", null);
            TestingTestData.CompleteSession(one, DateTime.Today.AddDays(-2));
            var site = EquipmentManager.GetSite(siteId)!;
            var testing = Open(EquipmentManager.GetUnit(one.id!.Value)!, site, new List<string>());
            testing.SelectedSession = testing.Sessions.Single();
            testing.InternalCopy = true;

            testing.Load(EquipmentManager.GetUnit(two.id!.Value)!, site);

            Assert.Null(testing.SelectedSession);
            Assert.False(testing.InternalCopy);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // A20-11: Export Report on a test that was deleted meanwhile did nothing at all.
    [AvaloniaFact]
    public async Task Export_Report_says_so_when_the_test_no_longer_exists()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var siteId = TestingTestData.AddSite("Export Site");
            var unit = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", "SN-EXP", null);
            var session = TestingTestData.CompleteSession(unit, DateTime.Today.AddDays(-2));
            var toasts = new List<string>();
            var testing = Open(EquipmentManager.GetUnit(unit.id!.Value)!, EquipmentManager.GetSite(siteId)!, toasts);
            testing.SelectedSession = testing.Sessions.Single();
            TestManager.DeleteSession(session.Id!.Value);

            await testing.ExportReportCommand.ExecuteAsync(null);

            Assert.Equal(new[] { "The test no longer exists." }, toasts);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // A20-13: a theme change rebuilt the history and trend charts but not the deviation chart of the comparison tab.
    [AvaloniaFact]
    public void A_theme_change_redraws_the_deviation_chart_of_the_comparison_tab()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var siteA = TestingTestData.AddSite("Theme Site A");
        var siteB = TestingTestData.AddSite("Theme Site B");
        var model = TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");
        var unit = TestingTestData.AddUnit(siteA, Modalities.CT, "GE", "Revolution", "CT-A", model);
        var other = TestingTestData.AddUnit(siteB, Modalities.CT, "GE", "Revolution", "CT-B", model);
        TestingTestData.CompleteSession(unit, new DateTime(2026, 6, 1), scale: 1.05);
        TestingTestData.CompleteSession(other, new DateTime(2026, 6, 1), scale: 0.95);
        var testing = Open(unit, EquipmentManager.GetSite(siteA)!, new List<string>());
        testing.ActiveTab = UnitTestingViewModel.ComparisonTab;
        var before = testing.DeviationSeries;
        Assert.NotEmpty(before);

        testing.RedrawChartsForTheme();

        Assert.NotSame(before, testing.DeviationSeries);
        Assert.NotEmpty(testing.DeviationSeries);
    }

    // A20-21: a failed read of the release pin threw out of the constructor, so the dialog never opened.
    [AvaloniaFact]
    public void The_account_editor_opens_and_shows_an_error_when_the_release_pin_cannot_be_read()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        try
        {
            SignInAsAdmin(db);
            var userId = UserManager.AddUser(new User { Username = "pinned", FirstName = "Pia", AccessLevel = AccessLevels.Physicist }, "first-pass");
            var user = UserManager.GetUsers().Single(u => u.UserId == userId);
            DeleteChecks.Run(db, "ALTER TABLE UserReleasePins RENAME COLUMN PinnedBy TO PinnedByX");   // the pin's read now fails

            var editor = new UserEditorViewModel(new DialogManager(), user);

            Assert.True(editor.Loading.HasError);
            Assert.Equal(UserEditorViewModel.NoReleasePinText, editor.ReleasePinName);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // A20-21: the failed pin read is visible in the dialog, not only in the view model.
    [AvaloniaFact]
    public void The_account_dialog_shows_the_load_error_banner_when_the_release_pin_cannot_be_read()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        try
        {
            SignInAsAdmin(db);
            var userId = UserManager.AddUser(new User { Username = "pinned2", FirstName = "Pia", AccessLevel = AccessLevels.Physicist }, "first-pass");
            var user = UserManager.GetUsers().Single(u => u.UserId == userId);
            DeleteChecks.Run(db, "ALTER TABLE UserReleasePins RENAME COLUMN PinnedBy TO PinnedByX");
            var view = new Olympus_2.Views.UserEditorView { DataContext = new UserEditorViewModel(new DialogManager(), user) };
            var window = Olympus_2.Tests.TestSupport.TestWindows.Show(view, 1000, 800);

            Assert.Contains(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Olympus_2.Controls.LoadErrorBanner>(), b => b.IsVisible);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // A20-24: choosing another unit photo left the previous bitmap undisposed.
    [AvaloniaFact]
    public void A_replaced_unit_photo_is_disposed_and_the_same_photo_again_is_kept()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new UnitEditorViewModel(new DialogManager(), site, unit);
        var first = NewBitmap();
        var second = NewBitmap();
        editor.SetPhoto(first);
        editor.SetPhoto(first);   // the same picture again: kept
        first.Lock().Dispose();

        editor.SetPhoto(second);

        Assert.Same(second, editor.Photo);
        Assert.ThrowsAny<ObjectDisposedException>(() => first.Lock());
        second.Lock().Dispose();
    }

    private static WriteableBitmap NewBitmap() =>
        new(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
}
