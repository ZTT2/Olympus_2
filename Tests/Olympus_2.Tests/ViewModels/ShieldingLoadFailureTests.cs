using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Shielding page keeps what it shows when a read fails, and its marker colours follow the theme.</summary>
public class ShieldingLoadFailureTests
{
    private sealed class RestoreTheme : IDisposable
    {
        private readonly string _theme = UiScaleService.Settings.Theme;
        public void Dispose() => ThemeService.Apply(_theme);
    }

    /// <summary>Two X-ray units at one site; the first has two designs, the second none.</summary>
    private static (int FirstUnit, int SecondUnit, int FirstDesign, int SecondDesign) Seed(TestDatabase db)
    {
        var (site, first) = db.AddSiteAndUnit();
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio",
            SerialNumber = "SN-2", Room = "4", Department = "Radiology"
        });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2");
        var one = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = first.id, Name = "Design one", Revision = 1 });
        var two = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = first.id, Name = "Design two", Revision = 1 });
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = one, UnitId = first.id!.Value, Notes = "On design one" });
        return (first.id!.Value, second.id!.Value, one, two);
    }

    private static void SelectSite(ShieldingViewModel page) => page.Source.RowSelection!.SelectedIndex = new IndexPath(0);

    private static void SelectUnit(ShieldingViewModel page, int index) => page.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(index);

    [AvaloniaFact]
    public void Shielding_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        Seed(db);
        var page = new ShieldingViewModel();
        Assert.Single(page.SiteList);
        Assert.Equal(2, page.UnitList.Count);
        Assert.False(page.Loading.HasError);

        db.RenameTable("Sites", "Sites_x");
        page.LoadSourceCommand.Execute(null);

        Assert.Single(page.SiteList);
        Assert.Equal(2, page.UnitList.Count);
        Assert.True(page.Loading.HasError);

        db.RenameTable("Sites_x", "Sites");
        page.Loading.RetryCommand.Execute(null);

        Assert.Single(page.SiteList);
        Assert.Equal(2, page.UnitList.Count);
        Assert.False(page.Loading.HasError);
    }

    [AvaloniaFact]
    public void Shielding_clears_the_designs_when_another_unit_fails_to_load()
    {
        using var db = TestDatabase.Create();
        var ids = Seed(db);
        ShieldingManager.AddDesign(new ShieldingDesign { UnitID = ids.SecondUnit, Name = "Design three", Revision = 1 });
        var page = new ShieldingViewModel();
        SelectSite(page);
        SelectUnit(page, 0);
        Assert.Equal(2, page.DesignList.Count);

        db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
        SelectUnit(page, 1);

        Assert.Empty(page.DesignList);
        Assert.True(page.Loading.HasError);

        db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
        page.Loading.RetryCommand.Execute(null);

        // The failed parent (the second unit) has a design, so only a Retry that really re-ran the load shows it.
        Assert.Equal("Design three", Assert.Single(page.DesignList).Name);
        Assert.False(page.Loading.HasError);
    }

    [AvaloniaFact]
    public void Shielding_drops_a_failed_load_when_its_unit_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        var ids = Seed(db);
        ShieldingManager.AddDesign(new ShieldingDesign { UnitID = ids.SecondUnit, Name = "Design three", Revision = 1 });
        var page = new ShieldingViewModel();
        SelectSite(page);
        SelectUnit(page, 0);

        db.RenameTable("ShieldingDesigns", "ShieldingDesigns_x");
        SelectUnit(page, 1);
        Assert.True(page.Loading.HasError);

        page.SourceUnit.RowSelection!.Clear();
        Assert.False(page.Loading.HasError);   // nothing is selected, so there is nothing left to report

        db.RenameTable("ShieldingDesigns_x", "ShieldingDesigns");
        page.Loading.RetryCommand.Execute(null);
        Assert.Empty(page.DesignList);         // and Retry does not bring back the designs of a unit no longer chosen
    }

    [AvaloniaFact]
    public void Shielding_clears_the_verifications_when_another_design_fails_to_load()
    {
        using var db = TestDatabase.Create();
        var ids = Seed(db);
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = ids.SecondDesign, UnitId = ids.FirstUnit, Notes = "On design two" });
        var page = new ShieldingViewModel();
        SelectSite(page);
        SelectUnit(page, 0);
        var withVerification = page.DesignList.ToList().FindIndex(d => d.Name == "Design one");
        page.SourceDesign.RowSelection!.SelectedIndex = new IndexPath(withVerification);
        Assert.Single(page.VerificationList);

        db.RenameTable("ShieldingVerifications", "ShieldingVerifications_x");
        page.SourceDesign.RowSelection!.SelectedIndex = new IndexPath(1 - withVerification);

        Assert.Empty(page.VerificationList);
        Assert.True(page.Loading.HasError);

        db.RenameTable("ShieldingVerifications_x", "ShieldingVerifications");
        page.Loading.RetryCommand.Execute(null);

        // The failed parent (design two) has a verification, so only a Retry that really re-ran the load shows it.
        Assert.Equal("On design two", Assert.Single(page.VerificationList).Verification.Notes);
        Assert.False(page.Loading.HasError);
    }

    /// <summary>Reloads the verifications the way the editor's success callback does, asking for one to be selected.</summary>
    private static void RefreshVerifications(ShieldingViewModel page, int designId, int? select) =>
        typeof(ShieldingViewModel).GetMethod("RefreshVerifications", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(page, new object?[] { designId, select });

    private static (ShieldingViewModel Page, int Design, int First, int Second) OpenDesignWithTwoVerifications(TestDatabase db)
    {
        var ids = Seed(db);
        ShieldingVerificationManager.Save(new ShieldingVerification { DesignId = ids.FirstDesign, UnitId = ids.FirstUnit, Notes = "Second on design one" });
        var page = new ShieldingViewModel();
        SelectSite(page);
        SelectUnit(page, 0);
        page.SourceDesign.RowSelection!.SelectedIndex = new IndexPath(page.DesignList.ToList().FindIndex(d => d.Name == "Design one"));
        Assert.Equal(2, page.VerificationList.Count);
        var first = page.VerificationList[0].Verification.Id!.Value;
        var second = page.VerificationList[1].Verification.Id!.Value;
        return (page, ids.FirstDesign, first, second);
    }

    [AvaloniaFact]
    public void Shielding_retry_keeps_the_verification_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        var (page, design, first, second) = OpenDesignWithTwoVerifications(db);

        // The editor saved the first verification and asks for it to be selected; the read fails.
        db.RenameTable("ShieldingVerifications", "ShieldingVerifications_x");
        RefreshVerifications(page, design, select: first);
        Assert.True(page.Loading.HasError);
        Assert.Equal(2, page.VerificationList.Count);   // the rows stay

        // The user picks the other one, then presses Retry.
        page.SelectedVerification = page.VerificationList.Single(r => r.Verification.Id == second);
        db.RenameTable("ShieldingVerifications_x", "ShieldingVerifications");
        page.Loading.RetryCommand.Execute(null);

        Assert.False(page.Loading.HasError);
        Assert.Equal(second, page.SelectedVerification?.Verification.Id);
    }

    [AvaloniaFact]
    public void Shielding_retry_of_a_plain_reload_keeps_the_verification_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        var (page, design, first, second) = OpenDesignWithTwoVerifications(db);

        db.RenameTable("ShieldingVerifications", "ShieldingVerifications_x");
        RefreshVerifications(page, design, select: null);
        Assert.True(page.Loading.HasError);

        page.SelectedVerification = page.VerificationList.Single(r => r.Verification.Id == second);
        db.RenameTable("ShieldingVerifications_x", "ShieldingVerifications");
        page.Loading.RetryCommand.Execute(null);

        Assert.Equal(second, page.SelectedVerification?.Verification.Id);
        Assert.NotEqual(first, page.SelectedVerification?.Verification.Id);
    }

    [AvaloniaFact]
    public void Shielding_selects_the_verification_just_saved_when_the_reload_works()
    {
        using var db = TestDatabase.Create();
        var (page, design, first, second) = OpenDesignWithTwoVerifications(db);
        page.SelectedVerification = page.VerificationList.Single(r => r.Verification.Id == second);

        RefreshVerifications(page, design, select: first);

        Assert.Equal(first, page.SelectedVerification?.Verification.Id);
    }

    [AvaloniaFact]
    public void Verification_list_result_colours_follow_a_theme_change()
    {
        using var restore = new RestoreTheme();
        using var db = TestDatabase.Create();
        var window = new Window { Width = 200, Height = 200, Content = new Border() };
        window.Show();
        try
        {
            ThemeService.Apply("Dark");
            Dispatcher.UIThread.RunJobs();
            var page = new ShieldingViewModel();
            var row = new VerificationListRow(new ShieldingVerification { Result = VerificationResults.Pass });
            page.VerificationList.Add(row);
            var raised = new List<string?>();
            row.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
            var dark = ((ISolidColorBrush)row.ResultBrush).Color;

            ThemeService.Apply("Light");
            Dispatcher.UIThread.RunJobs();

            Assert.Contains(nameof(VerificationListRow.ResultBrush), raised);
            Assert.NotEqual(dark, ((ISolidColorBrush)row.ResultBrush).Color);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Marker_brushes_follow_a_theme_change()
    {
        using var restore = new RestoreTheme();
        var probe = new Border();
        var window = new Window { Width = 200, Height = 200, Content = probe };
        window.Show();
        try
        {
            ThemeService.Apply("Dark");
            Dispatcher.UIThread.RunJobs();
            var dark = ((ISolidColorBrush)FloorplanMarkerRenderer.BrushFor(FloorplanMarkerState.Pass)).Color;

            ThemeService.Apply("Light");
            Dispatcher.UIThread.RunJobs();
            Assert.True(probe.TryFindResource("ResultPassColor", probe.ActualThemeVariant, out var token));
            var light = ((ISolidColorBrush)token!).Color;
            var resolved = ((ISolidColorBrush)FloorplanMarkerRenderer.BrushFor(FloorplanMarkerState.Pass)).Color;

            Assert.NotEqual(dark, light);
            Assert.Equal(light, resolved);
        }
        finally
        {
            window.Close();
        }
    }
}
