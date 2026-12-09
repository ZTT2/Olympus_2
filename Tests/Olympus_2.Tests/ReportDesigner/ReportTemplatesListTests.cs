using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>
/// The Report Templates page's list mode and the parts of the UI/UX unification around the designer (RPT-02, RPT-03, RPT-07, RPT-09,
/// RPT-10): the grouped list with Used by, opening and deleting from a row, the New template side sheet, list results as toasts and
/// the one Sample select.
/// </summary>
public sealed class ReportTemplatesListTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly List<Window> _windows = new();
    private readonly List<ReportTemplatesViewModel> _pages = new();

    public ReportTemplatesListTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        foreach (var window in _windows) window.Close();
        foreach (var page in _pages) page.Dispose();
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private ReportTemplatesViewModel NewPage()
    {
        var page = new ReportTemplatesViewModel { List = { Confirm = (_, _) => Task.FromResult(true) } };
        _pages.Add(page);
        return page;
    }

    private static ReportLayout Layout(string text)
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
        return layout;
    }

    private static int NewPublished(string name, string text)
    {
        var template = ReportTemplateManager.CreateTemplate(name, "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, Layout(text));
        Assert.True(ReportTemplateManager.Publish(draft.Id, "First").Published);
        return draft.Id;
    }

    [AvaloniaFact]
    public void The_list_groups_each_templates_versions_under_it_with_state_and_opens_none_until_asked()
    {
        var published = NewPublished("Grouped", "Hello");
        var template = ReportTemplateManager.GetVersion(published)!.TemplateId;
        var draft = ReportTemplateManager.CreateDraft(template, published);
        var page = NewPage();

        Assert.False(page.HasDesigner);
        var group = page.List.Groups.Single(g => g.Name == "Grouped");
        Assert.Equal(new[] { "Draft", "v1" }, group.Versions.Select(v => v.ShortLabel));
        Assert.Equal(new[] { Olympus_2.Controls.StatusBadgeCell.Info, Olympus_2.Controls.StatusBadgeCell.Ok }, group.Versions.Select(v => v.StateTone));
        Assert.True(group.HasDraft);
        Assert.Equal("2 versions", group.CountText);
        Assert.Contains(page.List.Groups, g => g.Name == ReportTemplateManager.StandardName);
        Assert.StartsWith($"{page.List.Groups.Count} templates · ", page.List.GroupsCountText);

        page.OpenVersionCommand.Execute(group.Versions[0]);
        Assert.True(page.HasDesigner);
        Assert.Equal(draft.Id, page.Designer!.Draft.VersionId);
        Assert.Equal("Draft", page.OpenStateText);
        Assert.True(page.OpenIsDraft);
    }

    [Fact]
    public void The_Used_by_line_names_the_releases_and_counts_the_rest()
    {
        var version = new ReportTemplateVersion { State = SuiteStates.Published, VersionNumber = 2, ChangeNote = "Wider" };
        Assert.Equal(string.Empty, new TemplateVersionRow(version).UsedByText);
        Assert.False(new TemplateVersionRow(version).IsUsed);
        Assert.Equal("Used by 2 releases", new TemplateVersionRow(version, 2).UsedByText);
        Assert.Equal("Used by Release 2026-Q4 (CT)", new TemplateVersionRow(version, new[] { "Release 2026-Q4 (CT)" }).UsedByText);
        Assert.Equal("Used by A, B +1 more", new TemplateVersionRow(version, new[] { "A", "B", "C" }).UsedByText);
        Assert.Equal("Wider · Used by 3 releases", new TemplateVersionRow(version, new[] { "A", "B", "C" }).Note);
        Assert.Equal("Wider", new TemplateVersionRow(version).Detail);
    }

    [AvaloniaFact]
    public async Task Deleting_a_draft_row_asks_then_deletes_it_and_says_so_in_a_toast()
    {
        var published = NewPublished("Has draft", "Hello");
        var template = ReportTemplateManager.GetVersion(published)!.TemplateId;
        var draft = ReportTemplateManager.CreateDraft(template, published);
        var page = NewPage();
        var toasts = new List<string>();
        void OnInfo(string title, string message, Action? open) => toasts.Add(message);
        UserNotices.InfoRaised += OnInfo;
        try
        {
            var row = page.List.Groups.Single(g => g.Name == "Has draft").Versions[0];
            await page.DeleteDraftRowCommand.ExecuteAsync(row);
        }
        finally
        {
            UserNotices.InfoRaised -= OnInfo;
        }

        Assert.Null(ReportTemplateManager.GetVersion(draft.Id));
        Assert.Single(page.List.Groups.Single(g => g.Name == "Has draft").Versions);
        Assert.Contains("Draft deleted.", toasts);
    }

    [AvaloniaFact]
    public async Task New_draft_from_a_published_row_starts_the_draft_and_opens_it()
    {
        var published = NewPublished("Copy me", "Original text");
        var page = NewPage();
        var row = page.List.Groups.Single(g => g.Name == "Copy me").Versions.Single();

        await page.NewDraftFromRowCommand.ExecuteAsync(row);

        Assert.True(page.HasDesigner);
        Assert.True(page.Designer!.CanEdit);
        Assert.Equal("Original text", page.Designer.Draft.Layout.Body[0].Str("text"));
        Assert.NotEqual(published, page.Designer.Draft.VersionId);
    }

    [AvaloniaFact]
    public async Task The_New_template_sheet_starts_from_Standard_or_a_version_and_opens_the_draft()
    {
        var published = NewPublished("Source", "Copied text");
        var page = NewPage();

        page.NewTemplateCommand.Execute(null);
        Assert.True(page.Sheet.IsOpen);
        var editor = page.Sheet.Editor!;
        Assert.Contains(editor.Sources, s => s.VersionId == published && s.Label == "Source v1");
        Assert.True(editor.FromStandard);

        // An empty name is refused in the sheet.
        await editor.CreateCommand.ExecuteAsync(null);
        Assert.Equal("Type a name for the new template.", editor.ValidationMessage);
        Assert.True(page.Sheet.IsOpen);

        // From Standard: the draft has the Standard layout and opens in the designer.
        editor.Name = "From standard";
        editor.Scope = "CT";
        await editor.CreateCommand.ExecuteAsync(null);
        Assert.False(page.Sheet.IsOpen);
        Assert.True(page.HasDesigner);
        Assert.Equal("From standard", page.OpenTemplateName);
        Assert.Equal("CT", ReportTemplateManager.GetTemplateByName("From standard")!.Scope);
        var standard = LayoutJson.Read(ReportTemplateManager.GetStandardVersion1()!.Layout).Layout!;
        Assert.Equal(standard.Body.Count, page.Designer!.Draft.Layout.Body.Count);

        // From an existing version: the blocks of that version.
        page.BackCommand.Execute(null);
        page.NewTemplateCommand.Execute(null);
        editor = page.Sheet.Editor!;
        editor.Name = "From a version";
        editor.FromVersion = true;
        editor.FromStandard = false;
        editor.Source = editor.Sources.Single(s => s.VersionId == published);
        await editor.CreateCommand.ExecuteAsync(null);
        Assert.Equal("From a version", page.OpenTemplateName);
        Assert.Equal("Copied text", page.Designer!.Draft.Layout.Body[0].Str("text"));
    }

    [AvaloniaFact]
    public void The_Sample_select_sets_the_modality_and_the_scenario_together()
    {
        var page = NewPage();
        page.OpenVersionCommand.Execute(page.List.Groups.Single(g => g.Name == ReportTemplateManager.StandardName).Versions[^1]);
        var designer = page.Designer!;

        Assert.Equal(Modalities.All.Count() * 4, designer.SampleChoices.Count);
        Assert.Equal($"Sample: {designer.SampleModality} · Typical", designer.SelectedSample!.Label);

        var choice = designer.SampleChoices.First(c => c.Scenario == SampleScenario.LongText && c.Modality != designer.SampleModality);
        designer.SelectedSample = choice;
        Assert.Equal(choice.Modality, designer.SampleModality);
        Assert.True(designer.IsLongText);
        Assert.Same(choice, designer.SelectedSample);
    }

    [AvaloniaFact]
    public void The_drawn_list_opens_a_version_on_Enter_and_shows_the_designer_in_the_frame()
    {
        NewPublished("Drawn", "Hello");
        var page = NewPage();
        var window = new Window { Width = 1600, Height = 900, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var view = window.GetVisualDescendants().OfType<ReportTemplatesView>().Single();
        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Drawn", texts);
        Assert.Contains("v1", texts);
        Assert.Contains("Published", texts);

        var row = view.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("VersionRow") && b.DataContext is TemplateVersionRow { Version.VersionNumber: 1 } r
                                                                          && page.List.Groups.Single(g => g.Name == "Drawn").Versions.Contains(r));
        row.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Dispatcher.UIThread.RunJobs();

        Assert.True(page.HasDesigner);
        Assert.Equal("Drawn", page.OpenTemplateName);
        Assert.True(view.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "DesignerFrame").IsEffectivelyVisible);
    }

    [Fact]
    public void The_publish_sheet_says_which_releases_use_the_version_the_draft_follows()
    {
        Assert.Equal("This is the template's first version: no release uses it yet.", PublishTemplateViewModel.WhereUsed(null, Array.Empty<string>()));
        Assert.Equal("No release uses version 2.", PublishTemplateViewModel.WhereUsed(2, Array.Empty<string>()));
        var used = PublishTemplateViewModel.WhereUsed(3, new[] { "Release 2026-Q4 (CT)" });
        Assert.StartsWith("Version 3 is used by Release 2026-Q4 (CT).", used);
        Assert.Contains("keep version 3", used);
    }
}
