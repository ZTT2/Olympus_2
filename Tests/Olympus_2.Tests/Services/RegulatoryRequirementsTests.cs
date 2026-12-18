using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Ui;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Services;

/// <summary>The table of regulatory requirements (D382): the built-in data, what administrators change, and the Requirements view of the Regulations tab.</summary>
public class RegulatoryRequirementsTests
{
    private const string FluoroRate = "federal/21-cfr-1020.32-d-2-ii";

    private static RegulatoryRequirement Own(string citation = "Policy 12", string place = "Texas", string modality = ModalityGroup.CT) =>
        new() { Jurisdiction = place, Modality = modality, Topic = "Testing and QC", Requirement = "Water phantom test", Limit = "5 HU", Frequency = "Daily", Citation = citation };

    private static RegulatoryRequirement BuiltIn(string key = FluoroRate) => RegulatoryRequirements.All().Single(r => r.BuiltInKey == key);

    private static void As(int access, Action check)
    {
        GlobalConfig.currentUser = new User { UserId = 1, Username = "x", AccessLevel = access };
        try { check(); }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void Every_built_in_requirement_is_complete_and_has_its_own_key()
    {
        var all = RequirementLibrary.All;
        Assert.Equal(RegulationLibrary.Federal, all[0].Jurisdiction);
        Assert.Equal(all.Count, all.Select(s => s.Jurisdiction).Distinct().Count());
        Assert.All(all, s =>
        {
            Assert.NotNull(RegulationLibrary.Find(s.Jurisdiction));
            Assert.InRange(s.Read, new DateTime(2026, 12, 1), DateTime.Today.AddDays(1));
            Assert.All(s.Rows, r =>
            {
                Assert.Null(RegulatoryRequirements.Problem(new RegulatoryRequirement
                {
                    Jurisdiction = s.Jurisdiction, Modality = r.Modality, Topic = r.Topic, Requirement = r.Requirement, Limit = r.Limit, Frequency = r.Frequency,
                    Citation = r.Citation, Url = r.Url
                }));
                Assert.False(string.IsNullOrWhiteSpace(r.Url), r.Key);
                // A key starts with the jurisdiction: its name in the United States (released so, D382), its code elsewhere.
                Assert.StartsWith((s.Code.StartsWith("US", StringComparison.Ordinal) ? s.Jurisdiction.ToLowerInvariant().Replace(' ', '-') : s.Code.ToLowerInvariant()) + "/", r.Key);
            });
        });
        var keys = all.SelectMany(s => s.Rows).Select(r => r.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void An_own_requirement_is_added_changed_and_deleted_with_an_audit_trail()
    {
        using var db = TestDatabase.Create();
        var added = RegulatoryRequirements.Save(Own("  Policy 12  "));
        Assert.Equal(("Policy 12", RequirementStatus.Own), (added.Citation, added.Status));
        var changed = RegulatoryRequirements.Save(added with { Limit = "4 HU" });
        Assert.Equal("4 HU", Assert.Single(RegulatoryRequirements.Stored()).Limit);
        var id = added.Id!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(AuditTrail.For(RegulatoryRequirements.AuditEntity, id), a => a.Field == "LimitText");

        Assert.Throws<InvalidOperationException>(() => RegulatoryRequirements.Save(added with { Limit = "3 HU" }));   // opened before the change
        Assert.Throws<InvalidOperationException>(() => RegulatoryRequirements.Remove(added));
        RegulatoryRequirements.Remove(changed);
        Assert.Empty(RegulatoryRequirements.Stored());
        Assert.Contains(AuditTrail.For(RegulatoryRequirements.AuditEntity, id), a => a.Action == AuditTrail.Deleted);
        Assert.Throws<InvalidOperationException>(() => RegulatoryRequirements.Save(changed with { Limit = "2 HU" }));
    }

    [Fact]
    public void A_built_in_requirement_is_changed_removed_and_restored_on_one_record()
    {
        using var db = TestDatabase.Create();
        var original = BuiltIn();
        Assert.Equal((null, RequirementStatus.BuiltIn), (original.Id, original.Status));
        RegulatoryRequirements.Save(original with { Limit = "Our limit" });
        Assert.Equal(("Our limit", RequirementStatus.Changed), (BuiltIn().Limit, BuiltIn().Status));
        var id = BuiltIn().Id!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var entry = Assert.Single(AuditTrail.For(RegulatoryRequirements.AuditEntity, id), a => a.Field == "LimitText");   // the first edit too says what it changed
        Assert.Equal((original.Limit, "Our limit"), (entry.OldValue, entry.NewValue));
        Assert.Equal(SyncStore.Seeded("RegulatoryRequirements", FluoroRate), Db.Query("SELECT Uid FROM RegulatoryRequirements", r => r.Str(0)).Single());

        Assert.Throws<InvalidOperationException>(() => RegulatoryRequirements.Remove(original));   // a colleague's edit is not lost without a word
        RegulatoryRequirements.Remove(BuiltIn());
        Assert.Equal((original.Limit, RequirementStatus.Removed), (BuiltIn().Limit, BuiltIn().Status));
        RegulatoryRequirements.Restore(BuiltIn());
        Assert.Equal(original, BuiltIn() with { Id = null, Stamp = null });
        Assert.Single(RegulatoryRequirements.Stored());
    }

    [Theory]
    [InlineData("Texas", "CT", "Testing and QC", "", "1", null)]
    [InlineData("Texas", "CT", "Testing and QC", "Test", "", null)]
    [InlineData("Atlantis", "CT", "Testing and QC", "Test", "1", null)]
    [InlineData("Texas", "Telescope", "Testing and QC", "Test", "1", null)]
    [InlineData("Texas", "CT", "Gossip", "Test", "1", null)]
    [InlineData("Texas", "CT", "Testing and QC", "Test", "1", "file:///c:/x")]
    public void A_requirement_that_is_not_complete_is_refused(string place, string modality, string topic, string text, string citation, string? url)
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() => RegulatoryRequirements.Save(
            new RegulatoryRequirement { Jurisdiction = place, Modality = modality, Topic = topic, Requirement = text, Citation = citation, Url = url }));
    }

    [Fact]
    public void A_text_that_is_too_long_is_refused()
    {
        var own = Own("Policy 12");
        Assert.Null(RegulatoryRequirements.Problem(own));
        Assert.NotNull(RegulatoryRequirements.Problem(own with { Requirement = new string('x', RegulatoryRequirements.MaxRequirement + 1) }));
        Assert.NotNull(RegulatoryRequirements.Problem(own with { Limit = new string('x', RegulatoryRequirements.MaxLimit + 1) }));
        Assert.NotNull(RegulatoryRequirements.Problem(own with { Citation = new string('x', RegulatoryRequirements.MaxShortText + 1) }));
    }

    [AvaloniaTheory]
    [InlineData(AccessLevels.Client, false)]
    [InlineData(AccessLevels.Trainee, false)]
    [InlineData(AccessLevels.Physicist, true)]
    public void Only_administrators_change_the_table(int access, bool seesPracticeRows)
    {
        using var db = TestDatabase.Create();
        var own = RegulatoryRequirements.Save(Own());
        RegulatoryRequirements.Remove(BuiltIn());
        As(access, () =>
        {
            Assert.Throws<UnauthorizedAccessException>(() => RegulatoryRequirements.Save(Own("Other")));
            Assert.Throws<UnauthorizedAccessException>(() => RegulatoryRequirements.Remove(own));
            Assert.Throws<UnauthorizedAccessException>(() => RegulatoryRequirements.Restore(BuiltIn()));
            Assert.Equal(seesPracticeRows, RegulatoryRequirements.All().Any(r => r.Status == RequirementStatus.Own));
            Assert.Equal(seesPracticeRows ? RequirementStatus.Removed : RequirementStatus.BuiltIn, BuiltIn().Status);
            var page = new ResourceViewModel { SelectedSection = 1 };
            var table = page.Regulations.Requirements;
            Assert.Null(page.HeaderAddCommand);
            Assert.False(table.CanChange);
            Assert.Null(table.Filters.Chip(RegulatoryRequirementsViewModel.RemovedKey));
            table.Source.RowSelection!.SelectedIndex = new IndexPath(0);
            Assert.NotNull(table.Selected);
            Assert.False(table.CanEditSelected || table.CanRemove || table.CanRestore);
            table.EditCommand.Execute(null);
            table.AddCommand.Execute(null);
            Assert.False(page.RequirementSheet.IsOpen);
        });
    }

    private static IReadOnlyList<RegulatoryRequirement> Rows(RegulatoryRequirementsViewModel table) => table.Source.Items.ToList();

    [AvaloniaFact]
    public async Task The_table_searches_and_filters_without_a_network()
    {
        using var db = TestDatabase.Create();
        RegulatoryRequirements.Save(Own());
        var page = new ResourceViewModel { SelectedSection = 1 };
        var table = page.Regulations.Requirements;
        Assert.True(page.Regulations.ShowsRequirements);
        Assert.Equal(RegulatoryRequirements.All().Count(r => RegulationLibrary.NationalOf(r.Jurisdiction)?.Code == "US"), Rows(table).Count);   // the United States first

        table.Filters.SearchText = "air kerma rate";
        Assert.NotEmpty(Rows(table));
        Assert.True(Rows(table).Count < RegulatoryRequirements.All().Count);
        table.Filters.Chip(RegulatoryRequirementsViewModel.ModalityKey)!.Choose(ModalityGroup.Fluoroscopy);
        Assert.Contains(Rows(table), r => r.BuiltInKey == FluoroRate);
        Assert.All(Rows(table), r => Assert.Equal(ModalityGroup.Fluoroscopy, r.Modality));
        table.Filters.SearchText = "no such words anywhere";
        Assert.True(table.HasNoRows);
        Assert.Contains("Change the search", table.EmptyText);

        table.Filters.ClearAll();
        table.Select("Texas");
        Assert.Contains(Rows(table), r => r.Jurisdiction == "Texas");
        Assert.Contains(Rows(table), r => r.Jurisdiction == RegulationLibrary.Federal);   // federal rules apply in a state too
        table.Filters.Chip(RegulatoryRequirementsViewModel.ParentKey)!.IsActive = false;
        Assert.All(Rows(table), r => Assert.Equal("Texas", r.Jurisdiction));

        page.Regulations.ShowsLinks = true;   // the same state in the other view
        Assert.Equal("Texas regulations", page.Regulations.PageTitle);
        Assert.Equal("Add Regulation", page.AddText);
        page.Regulations.ShowsRequirements = true;
        Assert.Equal("Add Requirement", page.AddText);

        table.Filters.ClearAll();
        Assert.Null(table.Filters.Chip(RegulatoryRequirementsViewModel.ParentKey));
        string? opened = null;
        table.Open = (_, url) => { opened = url; return Task.FromResult(true); };
        table.Source.RowSelection!.SelectedIndex = new IndexPath(Rows(table).ToList().FindIndex(r => r.BuiltInKey == FluoroRate));
        await table.OpenLinkCommand.ExecuteAsync(null);
        Assert.Equal("https://www.ecfr.gov/current/title-21/section-1020.32#p-1020.32(d)(2)(ii)", opened);
    }

    [AvaloniaFact]
    public void Another_country_shows_in_both_views_with_the_European_Union_as_well()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel { SelectedSection = 1 };
        var tab = page.Regulations;
        var table = tab.Requirements;
        Assert.Equal(("US", "United States"), (tab.SelectedCountry.Code, tab.SelectedCountry.Name));
        Assert.Equal(new[] { "CN", "DE", "EU", "FR", "GB", "IT", "JP", "KR", "ES" }.Order(), tab.Countries.Skip(1).Select(c => c.Code).Order());

        tab.SelectedCountry = tab.Countries.Single(c => c.Code == "DE");
        Assert.Equal("DE", table.Country);
        Assert.Contains(Rows(table), r => r.Jurisdiction == "Germany");
        Assert.Contains(Rows(table), r => r.Jurisdiction == "European Union");   // the EU's rules apply in Germany too
        Assert.DoesNotContain(Rows(table), r => r.Jurisdiction == RegulationLibrary.Federal);
        Assert.Equal("European Union as well", table.Filters.Chip(RegulatoryRequirementsViewModel.ParentKey)!.Label);
        table.Filters.Chip(RegulatoryRequirementsViewModel.ParentKey)!.IsActive = false;
        Assert.All(Rows(table), r => Assert.Equal("Germany", r.Jurisdiction));
        Assert.Contains("read at the source", table.SourceText);

        tab.ShowsLinks = true;
        Assert.Equal("Germany regulations", tab.PageTitle);
        Assert.False(tab.HasRegions);
        Assert.Equal(string.Empty, tab.AgreementText);
        Assert.Equal("European Union regulations apply as well.", tab.ParentText);
        Assert.NotEmpty(tab.Groups);
        tab.ShowParentCommand.Execute(null);
        Assert.Equal(("EU", "European Union regulations"), (tab.SelectedCountry.Code, tab.PageTitle));
        Assert.False(tab.HasParent);

        tab.Select("Texas");   // a state brings its country back
        Assert.Equal("US", tab.SelectedCountry.Code);
        Assert.True(tab.HasRegions);
        Assert.Equal("Texas regulations", tab.PageTitle);
        tab.ShowsRequirements = true;
        Assert.Equal("US", table.Country);
        Assert.Contains(Rows(table), r => r.Jurisdiction == "Texas");
    }

    [AvaloniaFact]
    public void An_administrator_adds_edits_removes_and_restores_on_the_page()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel { SelectedSection = 1 };
        var table = page.Regulations.Requirements;
        table.Select("Texas");
        Assert.Same(table.AddCommand, page.HeaderAddCommand);
        table.AddCommand.Execute(null);
        var editor = page.RequirementSheet.Editor!;
        Assert.Equal("Texas", editor.Jurisdiction);
        editor.SaveCommand.Execute(null);
        Assert.NotNull(editor.RequirementError);
        editor.Requirement = "Water phantom test";
        editor.SaveCommand.Execute(null);
        Assert.NotNull(editor.CitationError);
        editor.Citation = "Policy 12";
        Assert.True(page.SheetIsDirty);
        editor.SaveCommand.Execute(null);
        Assert.False(page.RequirementSheet.IsOpen);
        Assert.Equal(("Policy 12", RequirementStatus.Own), (table.Selected!.Citation, table.Selected.Status));

        table.Filters.ClearAll();
        Select(table, FluoroRate);
        table.EditCommand.Execute(null);
        Assert.False(table.ShowsTools);
        page.RequirementSheet.Editor!.Limit = "Our limit";
        page.RequirementSheet.Editor.SaveCommand.Execute(null);
        Assert.Equal(("Our limit", RequirementStatus.Changed), (table.Selected!.Limit, table.Selected.Status));
        Assert.True(table.CanRestore && table.ShowsTools);

        table.RemoveCommand.Execute(null);
        Assert.DoesNotContain(Rows(table), r => r.BuiltInKey == FluoroRate);
        var removed = table.Filters.Chip(RegulatoryRequirementsViewModel.RemovedKey)!;
        removed.IsActive = true;
        Assert.Equal(FluoroRate, Assert.Single(Rows(table)).BuiltInKey);
        Select(table, FluoroRate);
        Assert.False(table.CanEditSelected);
        table.RestoreCommand.Execute(null);
        Assert.Null(table.Filters.Chip(RegulatoryRequirementsViewModel.RemovedKey));
        Assert.Contains(Rows(table), r => r.BuiltInKey == FluoroRate && r.Status == RequirementStatus.BuiltIn);
    }

    private static void Select(RegulatoryRequirementsViewModel table, string key) =>
        table.Source.RowSelection!.SelectedIndex = new IndexPath(Rows(table).ToList().FindIndex(r => r.BuiltInKey == key));

    /// <summary>Pictures of the table in both themes; set OLYMPUS_UI_SHOTS to a folder to keep them.</summary>
    [AvaloniaFact]
    public void The_table_draws_in_both_themes()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (!string.IsNullOrWhiteSpace(folder)) Directory.CreateDirectory(folder);
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        RegulatoryRequirements.Save(Own(place: RegulationLibrary.Federal, modality: ModalityGroup.General));
        RegulatoryRequirements.Save(BuiltIn() with { Limit = "80 mGy/min, the practice's own limit" });
        RegulatoryRequirements.Remove(BuiltIn("federal/10-cfr-20.1207"));
        GlobalConfig.currentUser = UserManager.GetUsers().First(u => u.Username == "Admin");
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                foreach (var shot in new[] { "all", "fluoroscopy", "edit", "removed", "nothing", "small" })
                {
                    var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                    var window = new Window { Width = shot == "small" ? 1100 : 1600, Height = shot == "small" ? 700 : 1000, Content = new HomeView { DataContext = home } };
                    try
                    {
                        window.Show();
                        PageScreenshotTests.Settle();
                        home.GoToResourcesCommand.Execute(null);
                        PageScreenshotTests.Settle();
                        var page = Assert.IsType<ResourceViewModel>(home.CurrentView);
                        page.SelectedSection = 1;
                        var table = page.Regulations.Requirements;
                        if (shot is "fluoroscopy" or "edit") table.Filters.Chip(RegulatoryRequirementsViewModel.ModalityKey)!.Choose(ModalityGroup.Fluoroscopy);
                        if (shot == "removed") table.Filters.Chip(RegulatoryRequirementsViewModel.RemovedKey)!.IsActive = true;
                        if (shot == "nothing") table.Filters.SearchText = "no such words anywhere";
                        if (shot is "fluoroscopy" or "edit") Select(table, FluoroRate);
                        if (shot == "edit") table.EditCommand.Execute(null);
                        PageScreenshotTests.Settle();
                        using var frame = window.CaptureRenderedFrame();
                        Assert.NotNull(frame);
                        if (!string.IsNullOrWhiteSpace(folder))
                            frame.Save(Path.Combine(folder, $"Requirements-{shot}-{theme.ToLowerInvariant()}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                    }
                    finally
                    {
                        window.Close();
                        (home.CurrentView as IDisposable)?.Dispose();
                    }
                }
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }
    }
}
