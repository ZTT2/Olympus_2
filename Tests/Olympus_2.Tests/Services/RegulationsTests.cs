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

/// <summary>The regulations of the Resources page (D381): the built-in data, the practice's entries and tracking, and the tab.</summary>
public class RegulationsTests
{
    private const string TexasXRay = "texas/x-ray/25-tac-289-227";

    private static Regulation Own(string citation = "25 TAC 289.232", string place = "Texas", string modality = ModalityGroup.Dental) =>
        new() { Jurisdiction = place, Modality = modality, Citation = citation, Title = "Dental radiation machines" };

    private static Regulation BuiltIn(string key) => Regulations.All().Single(r => r.BuiltInKey == key);

    [Fact]
    public void The_built_in_data_has_Federal_and_every_state_with_links_and_known_modalities()
    {
        var all = RegulationLibrary.All;
        var us = RegulationLibrary.Within(RegulationLibrary.DefaultCountry);
        Assert.Equal(UsStates.All.Prepend(RegulationLibrary.Federal), us.Select(j => j.Name));
        Assert.Equal(us, all.Take(us.Count));   // the United States first
        Assert.Null(all[0].AgreementState);
        Assert.All(us.Skip(1), j => Assert.NotNull(j.AgreementState));
        Assert.All(all.Skip(us.Count), j => Assert.Null(j.AgreementState));   // an NRC agreement is American
        Assert.Equal(41, all.Count(j => j.AgreementState == true));   // the NRC's list on 2026-10-29
        Assert.All(all, j => Assert.NotEmpty(j.Programs));
        Assert.All(all.Where(j => j.AgreementState == false), j => Assert.True(j.NrcLicensesMedicalUse, j.Name));
        Assert.Equal(new[] { "Wyoming" }, all.Where(j => j is { AgreementState: true, NrcLicensesMedicalUse: true }).Select(j => j.Name));   // its agreement covers source material and mill tailings only
        Assert.All(all.SelectMany(j => j.Programs.Select(p => p.Url).Concat(j.Rules.Select(r => r.Url))), u => Assert.StartsWith("https://", u));
        Assert.All(all.SelectMany(j => j.Rules), r =>
        {
            Assert.Contains(r.Modality, RegulationLibrary.Modalities);
            Assert.False(string.IsNullOrWhiteSpace(r.Citation) || string.IsNullOrWhiteSpace(r.Title), r.Key);
        });
        var keys = all.SelectMany(j => j.Rules).Select(r => r.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(RegulationLibrary.Modalities, all[0].Rules.Select(r => r.Modality).Distinct().OrderBy(m => RegulationLibrary.Modalities.ToList().IndexOf(m)));   // Federal covers every modality
        Assert.All(all.Skip(1).Where(j => j.Rules.Count == 0), j => Assert.False(string.IsNullOrWhiteSpace(j.Note), j.Name));   // an empty page says why
        Assert.All(all.Skip(us.Count), j => Assert.All(j.Rules, r => Assert.StartsWith(j.Code.ToLowerInvariant() + "/", r.Key)));   // other countries: keyed by code
    }

    [Fact]
    public void An_own_regulation_is_added_changed_and_deleted_with_an_audit_trail()
    {
        using var db = TestDatabase.Create();
        var added = Regulations.Save(Own("  25 TAC 289.232  ") with { Url = " www.dshs.texas.gov ", EffectiveDate = new DateTime(2025, 1, 1, 9, 0, 0) });
        Assert.Equal("25 TAC 289.232", added.Citation);
        Assert.Equal(new DateTime(2025, 1, 1), added.EffectiveDate);

        Regulations.Save(added with { Title = "Dental machines", Notes = "Every four years." });
        var stored = Assert.Single(Regulations.Stored());
        Assert.Equal("Dental machines", stored.Title);
        Assert.Contains(Regulations.All(), r => r.Id == stored.Id && !r.IsBuiltIn);
        var id = added.Id!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(AuditTrail.For(Regulations.AuditEntity, id), a => a.Field == "Notes");

        Regulations.Delete(stored);
        Assert.Empty(Regulations.Stored());
        Assert.Contains(AuditTrail.For(Regulations.AuditEntity, id), a => a.Action == AuditTrail.Deleted);
        Assert.Throws<InvalidOperationException>(() => Regulations.Save(stored with { Title = "Gone" }));
    }

    [Fact]
    public void A_note_on_a_built_in_regulation_keeps_its_citation_and_one_record()
    {
        using var db = TestDatabase.Create();
        var rule = BuiltIn(TexasXRay);
        Assert.Null(rule.Id);
        Regulations.Save(rule with { Notes = "Send the EPE form.", Citation = "changed", Title = "changed", ReviewDate = DateTime.Today.AddDays(-1) });
        Regulations.Save(rule with { Notes = "Second person, same rule." });   // read before the first save: the same record

        var stored = Assert.Single(Regulations.Stored());
        Assert.Equal("25 TAC 289.227", stored.Citation);
        Assert.Equal(SyncStore.Seeded("Regulations", TexasXRay), Db.Query("SELECT Uid FROM Regulations", r => r.Str(0)).Single());
        var shown = BuiltIn(TexasXRay);
        Assert.Equal("Second person, same rule.", shown.Notes);
        Assert.Equal(rule.Title, shown.Title);
        Assert.Throws<InvalidOperationException>(() => Regulations.Delete(shown));
    }

    [Fact]
    public void Mark_as_reviewed_names_the_person_and_takes_off_a_review_date_that_has_come()
    {
        using var db = TestDatabase.Create();
        var today = new DateTime(2026, 12, 16);
        var due = Regulations.Save(Own() with { ReviewDate = today });
        Assert.True(due.IsReviewDue(today));
        GlobalConfig.currentUser = new User { UserId = 1, Username = "ada", FirstName = "Ada", LastName = "Min", AccessLevel = AccessLevels.Physicist };
        try
        {
            var done = Regulations.MarkReviewed(due, today);
            Assert.Equal((today, "Ada Min", null), (done.ReviewedDate, done.ReviewedBy, done.ReviewDate));
            var later = Regulations.MarkReviewed(Regulations.Save(done with { ReviewDate = today.AddYears(1) }), today);
            Assert.Equal(today.AddYears(1), later.ReviewDate);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_change_from_an_old_page_keeps_what_a_colleague_changed_since()
    {
        using var db = TestDatabase.Create();
        var page = BuiltIn(TexasXRay);   // read before the colleague's note arrives
        Regulations.Save(page with { Notes = "Colleague's note." });
        Regulations.MarkReviewed(page, DateTime.Today);
        Assert.Equal(("Colleague's note.", (DateTime?)DateTime.Today), (BuiltIn(TexasXRay).Notes, BuiltIn(TexasXRay).ReviewedDate));
        Regulations.Save(page with { ReviewDate = DateTime.Today.AddYears(1) }, page);
        Assert.Equal(("Colleague's note.", (DateTime?)DateTime.Today.AddYears(1)), (BuiltIn(TexasXRay).Notes, BuiltIn(TexasXRay).ReviewDate));
        Assert.Throws<InvalidOperationException>(() => Regulations.Save(page with { Notes = "Mine." }, page));   // both wrote a note
        Assert.Equal("Colleague's note.", BuiltIn(TexasXRay).Notes);
        Assert.Single(Regulations.Stored());

        var own = Regulations.Save(Own());
        Regulations.Delete(own);
        Assert.Throws<InvalidOperationException>(() => Regulations.MarkReviewed(own, DateTime.Today));
    }

    [Theory]
    [InlineData("Texas", "Dental", "", "Title", null)]
    [InlineData("Texas", "Dental", "1", "", null)]
    [InlineData("Atlantis", "Dental", "1", "Title", null)]
    [InlineData("Texas", "Telescope", "1", "Title", null)]
    [InlineData("Texas", "Dental", "1", "Title", "file:///c:/x")]
    public void A_regulation_that_is_not_complete_is_refused(string place, string modality, string citation, string title, string? url)
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() => Regulations.Save(new Regulation { Jurisdiction = place, Modality = modality, Citation = citation, Title = title, Url = url }));
    }

    [AvaloniaTheory]
    [InlineData(AccessLevels.Client)]
    [InlineData(AccessLevels.Trainee)]
    public void Only_physicists_and_administrators_change_regulations(int access)
    {
        using var db = TestDatabase.Create();
        var own = Regulations.Save(Own());
        GlobalConfig.currentUser = new User { UserId = 1, Username = "x", AccessLevel = access };
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => Regulations.Save(Own("Other")));
            Assert.Throws<UnauthorizedAccessException>(() => Regulations.Delete(own));
            var page = new ResourceViewModel { SelectedSection = 1, Regulations = { ShowsLinks = true } };
            Assert.Null(page.HeaderAddCommand);
            Assert.DoesNotContain(Regulations.All(), r => r.Id is not null);   // the practice's records stay with its staff
            Assert.All(page.Regulations.Groups.SelectMany(g => g.Rows), r => Assert.False(r.CanEdit || r.CanDelete));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task The_tab_shows_a_page_for_each_state_and_filters_by_modality()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel { SelectedSection = 1, Regulations = { ShowsLinks = true } };
        var tab = page.Regulations;
        Assert.Equal("Add Regulation", page.AddText);
        Assert.Same(tab.AddCommand, page.HeaderAddCommand);
        Assert.False(page.HasAddChoices);
        Assert.Equal(52, tab.Jurisdictions.Count);
        Assert.Equal("Federal regulations", tab.PageTitle);
        Assert.Equal(ModalityGroup.General, tab.Groups[0].Name);

        tab.Select("Minnesota");
        Assert.Equal("Minnesota regulations", tab.PageTitle);
        Assert.StartsWith("Agreement State", tab.AgreementText);
        tab.SelectedModality = ModalityGroup.CT;
        Assert.Equal("Minn. R. 4732.0860", Assert.Single(Assert.Single(tab.Groups).Rows).Citation);
        tab.SelectedModality = ModalityGroup.Ultrasound;
        Assert.True(tab.HasNoGroups);
        Assert.Contains("Ultrasound", tab.EmptyText);

        Assert.Equal("Federal regulations apply as well.", tab.ParentText);
        tab.ShowParentCommand.Execute(null);
        Assert.Equal("21 CFR Part 892", Assert.Single(Assert.Single(tab.Groups).Rows).Citation);
        string? opened = null;
        tab.Open = (_, url) => { opened = url; return Task.FromResult(true); };
        await tab.OpenLinkCommand.ExecuteAsync(tab.Groups[0].Rows[0].Regulation.Url);
        Assert.Equal("https://www.ecfr.gov/current/title-21/part-892", opened);

        page.SelectedSection = 0;
        Assert.Equal("Add Reference Model", page.AddText);
    }

    [AvaloniaFact]
    public void The_side_sheet_adds_an_own_regulation_and_notes_a_built_in_one()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel { SelectedSection = 1, Regulations = { ShowsLinks = true } };
        var tab = page.Regulations;
        tab.Select("Texas");
        tab.SelectedModality = ModalityGroup.Dental;
        tab.AddCommand.Execute(null);
        var editor = page.RegulationSheet.Editor!;
        Assert.Equal(("Texas", ModalityGroup.Dental), (editor.Jurisdiction, editor.Modality));
        editor.SaveCommand.Execute(null);
        Assert.NotNull(editor.CitationError);
        editor.Citation = "25 TAC 289.232";
        editor.RegulationTitle = "Dental";
        Assert.True(page.SheetIsDirty);
        editor.ReviewDate = DateTime.Today;
        editor.SaveCommand.Execute(null);
        Assert.False(page.RegulationSheet.IsOpen);
        var row = Assert.Single(Assert.Single(tab.Groups).Rows);
        Assert.True(row is { IsOwn: true, IsReviewDue: true, CanDelete: true });
        Assert.Equal("Texas (1 to review)", tab.SelectedJurisdiction!.Label);

        tab.SelectedModality = RegulationsViewModel.AllModalities;
        tab.EditCommand.Execute(tab.Groups.SelectMany(g => g.Rows).Single(r => r.Regulation.BuiltInKey == TexasXRay));
        Assert.True(page.RegulationSheet.Editor!.IsBuiltIn);
        page.RegulationSheet.Editor.Notes = "Our note";
        page.RegulationSheet.Editor.SaveCommand.Execute(null);
        Assert.Equal("Our note", tab.Groups.SelectMany(g => g.Rows).Single(r => r.Regulation.BuiltInKey == TexasXRay).Notes);

        tab.MarkReviewedCommand.Execute(row);
        Assert.Equal("Texas", tab.SelectedJurisdiction!.Label);
    }

    /// <summary>Pictures of the tab in both themes; set OLYMPUS_UI_SHOTS to a folder to keep them.</summary>
    [AvaloniaFact]
    public void The_tab_draws_in_both_themes()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (!string.IsNullOrWhiteSpace(folder)) Directory.CreateDirectory(folder);
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        Regulations.Save(Own() with { Requirement = "Equipment performance evaluation every four years.", ReviewDate = DateTime.Today, EffectiveDate = new DateTime(2025, 1, 1) });
        Regulations.Save(BuiltIn(TexasXRay) with { Notes = "Send the evaluation report to the site within 30 days.", ReviewedDate = DateTime.Today, ReviewedBy = "Ada Min" });
        GlobalConfig.currentUser = UserManager.GetUsers().First(u => u.Username == "Admin");
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                foreach (var shot in new[] { "library", "federal", "texas", "texas-add", "texas-notes", "wyoming" })
                {
                    var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                    var window = new Window { Width = 1600, Height = 1700, Content = new HomeView { DataContext = home } };
                    try
                    {
                        window.Show();
                        PageScreenshotTests.Settle();
                        home.GoToResourcesCommand.Execute(null);
                        PageScreenshotTests.Settle();
                        var page = Assert.IsType<ResourceViewModel>(home.CurrentView);
                        if (shot != "library") (page.SelectedSection, page.Regulations.ShowsLinks) = (1, true);
                        if (shot.StartsWith("texas", StringComparison.Ordinal)) page.Regulations.Select("Texas");
                        if (shot == "wyoming") page.Regulations.Select("Wyoming");
                        if (shot == "texas-add") page.Regulations.AddCommand.Execute(null);
                        if (shot == "texas-notes") page.Regulations.EditCommand.Execute(page.Regulations.Groups.SelectMany(g => g.Rows).Single(r => r.Regulation.BuiltInKey == TexasXRay));
                        PageScreenshotTests.Settle();
                        using var frame = window.CaptureRenderedFrame();
                        Assert.NotNull(frame);
                        if (!string.IsNullOrWhiteSpace(folder))
                            frame.Save(Path.Combine(folder, $"Regulations-{shot}-{theme.ToLowerInvariant()}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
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
