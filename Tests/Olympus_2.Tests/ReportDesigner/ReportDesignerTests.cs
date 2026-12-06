using System.ComponentModel;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Reporting;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>
/// The assembled Report Templates page (Stage D, D3.12): the page and designer view models (one shared draft behind the palette, canvas,
/// properties pane and preview; read-only published versions; Undo, Redo, Save, Publish, save on leave and on exit; access) and the real
/// <see cref="ReportTemplatesView"/> drawn in a headless window, with its shortcuts.
/// </summary>
public sealed partial class ReportDesignerTests : IDisposable
{
    private static readonly byte[] FakePdf = Encoding.ASCII.GetBytes("%PDF-fake");

    private readonly TestDatabase _db;
    private readonly List<Window> _windows = new();
    private readonly List<ReportTemplatesViewModel> _pages = new();

    public ReportDesignerTests()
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

    // ------------------------------------------------------------------ helpers

    private static ReportLayout Layout(string text = "Hello")
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
        layout.Body.Add(new ReportBlock { Type = "summaryTable", Id = "b2" });
        return layout;
    }

    private static ReportLayout Copy(ReportLayout layout) => LayoutJson.Read(LayoutJson.Canonical(layout)).Layout!;

    /// <summary>An edit as <see cref="LayoutEditor"/> returns it: a changed copy with block b1's text replaced.</summary>
    private static LayoutEdit TextEdit(ReportLayout current, string text)
    {
        var copy = Copy(current);
        copy.Body[0].Props["text"] = text;
        return new LayoutEdit(copy, null);
    }

    private static string TextOf(ReportLayout layout) => layout.Body[0].Str("text") ?? "";

    private ReportLayout StoredLayout(int versionId) => LayoutJson.Read(ReportTemplateManager.GetVersion(versionId)!.Layout).Layout!;

    private (ReportTemplate Template, ReportTemplateVersion Draft) NewDraft(string name = "Custom", ReportLayout? layout = null)
    {
        var template = ReportTemplateManager.CreateTemplate(name, "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout ?? Layout());
        return (template, draft);
    }

    private static PreviewSessionChoice Choice(int id, string label, int day) => new(id, label, new DateTime(2026, 3, day));

    /// <summary>Preview steps that need no stored test session: one listed session, the sample report context, a fake PDF.</summary>
    private static ReportPreviewSeams Seams() => new()
    {
        ListSessions = _ => new[] { Choice(1, "Riverside Imaging · Acme RX-100 · 2026-03-02", 2) },
        BuildContext = (_, _, _) => Task.FromResult(ReportTestContext.Sample()),
        Render = (_, _, _, _) => Task.FromResult(FakePdf),
        PageTexts = _ => new[] { "@@b1@@ first page", "@@b2@@ second page" },
        CreateViewer = _ => null
    };

    private ReportTemplatesViewModel NewPage()
    {
        var page = new ReportTemplatesViewModel(Seams());
        _pages.Add(page);
        return page;
    }

    /// <summary>The page with the given template's only template version selected.</summary>
    private ReportTemplatesViewModel OpenPage(string templateName)
    {
        var page = NewPage();
        page.List.SelectedTemplate = page.List.Templates.Single(t => t.Name == templateName);
        page.List.SelectedVersion = page.List.Versions.First();
        return page;
    }

    private (Window Window, ReportTemplatesView View) Show(ReportTemplatesViewModel page, double width = 1600, double height = 900)
    {
        var window = new Window { Width = width, Height = height, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return (window, window.GetVisualDescendants().OfType<ReportTemplatesView>().Single());
    }

    private static void SignInAsPhysicist() =>
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };

    private static List<string?> Labels(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static string TextLabel => BlockCatalogue.Find("text")!.Label;

    // ------------------------------------------------------------------ the page and its designer

    [AvaloniaFact]
    public void The_page_opens_on_the_default_managers_and_shows_the_Standard_template_read_only()
    {
        using var page = new ReportTemplatesViewModel();

        Assert.Equal("Report Templates", page.Title);
        Assert.Equal(ReportTemplateManager.StandardName, page.List.SelectedTemplate!.Name);
        Assert.True(page.HasDesigner);
        Assert.True(page.IsReadOnly);
        Assert.False(page.Designer!.CanEdit);
        Assert.False(page.PublishCommand.CanExecute(null));
        Assert.StartsWith("Published versions can't be edited", page.ReadOnlyNote);
    }

    [AvaloniaFact]
    public void A_non_administrator_cannot_edit_or_publish_on_the_page()
    {
        var (_, draft) = NewDraft();
        SignInAsPhysicist();
        Assert.False(HomeViewModel.CanOpenAdmin);
        var page = OpenPage("Custom");

        var designer = page.Designer!;
        Assert.Equal(draft.Id, designer.Draft.VersionId);
        Assert.False(designer.CanEdit);
        Assert.False(page.PublishCommand.CanExecute(null));
        Assert.False(designer.SaveCommand.CanExecute(null));
        Assert.False(designer.Palette.InsertAfterSelected(designer.Palette.Entries.Single(e => e.Id == "heading")));
        Assert.Equal("Hello", TextOf(designer.Draft.Layout));
        Assert.Equal(2, designer.Draft.Layout.Body.Count);
        Assert.True(ReportTemplatesViewModel.FlushOpenDraft());   // nothing edited, nothing to refuse
    }

    [AvaloniaFact]
    public void Selecting_a_draft_opens_one_designer_whose_panes_all_work_on_the_same_draft()
    {
        var (_, draft) = NewDraft();
        var page = OpenPage("Custom");

        var designer = page.Designer!;
        Assert.True(page.HasDesigner);
        Assert.False(page.IsReadOnly);
        Assert.Equal(draft.Id, designer.Draft.VersionId);
        Assert.Equal("Custom · Draft", designer.Title);
        Assert.True(designer.CanEdit);
        Assert.True(page.PublishCommand.CanExecute(null));

        // palette and draft: an insert goes into the one draft's layout
        var heading = designer.Palette.Entries.Single(e => e.Id == "heading");
        designer.Draft.SelectedBlockId = "b1";
        Assert.True(designer.Palette.InsertAfterSelected(heading));
        Assert.Equal(new[] { "text", "heading", "summaryTable" }, designer.Draft.Layout.Body.Select(b => b.Type));
        Assert.Equal(designer.Draft.Layout.Body[1].Id, designer.Draft.SelectedBlockId);

        // properties: they follow the draft's selection
        Assert.Equal(BlockCatalogue.Find("heading")!.Label, designer.Properties.Title);
        designer.Draft.SelectedBlockId = "b1";
        Assert.Equal(TextLabel, designer.Properties.Title);
        designer.Draft.SelectedBlockId = null;
        Assert.Equal(BlockPropertiesViewModel.PageAndStyleTitle, designer.Properties.Title);

        // preview: the draft's scope and the same draft behind it
        Assert.Single(designer.Preview.Sessions);
    }

    [AvaloniaFact]
    public void Reloading_the_list_keeps_the_open_designer_and_its_Undo_history()
    {
        var (template, draft) = NewDraft("Reload keeps");
        var page = OpenPage("Reload keeps");
        Show(page);
        var designer = page.Designer!;
        Assert.True(designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Changed")));
        Assert.True(designer.Draft.CanUndo);

        page.List.Reload();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(designer, page.Designer);
        Assert.True(page.Designer!.Draft.CanUndo);
        Assert.Equal(draft.Id, page.List.SelectedVersion!.VersionId);
        Assert.Equal(template.Id, page.List.SelectedTemplate!.Id);
    }

    [AvaloniaFact]
    public void A_published_version_opens_read_only_with_no_editable_designer()
    {
        var (template, draft) = NewDraft("Frozen");
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Setup").Published);
        var page = OpenPage("Frozen");

        var designer = page.Designer!;
        Assert.Equal(draft.Id, designer.Draft.VersionId);
        Assert.False(designer.Draft.CanEdit);
        Assert.False(designer.CanEdit);
        Assert.True(page.IsReadOnly);
        Assert.Equal("Frozen · Read-only version", designer.Title);
        Assert.False(page.PublishCommand.CanExecute(null));
        Assert.False(designer.Palette.InsertAfterSelected(designer.Palette.Entries.First()));
        Assert.False(designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Nope")));
        Assert.Equal("Hello", TextOf(StoredLayout(draft.Id)));
        Assert.Equal(template.Id, designer.Draft.TemplateId);
    }

    [AvaloniaFact]
    public void Selecting_nothing_closes_the_designer()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var designer = page.Designer!;

        page.List.SelectedVersion = null;

        Assert.Null(page.Designer);
        Assert.False(page.HasDesigner);
        Assert.False(page.PublishCommand.CanExecute(null));
        Assert.StartsWith("Select a template version", page.EmptyText);
        Assert.NotNull(designer);
    }

    [AvaloniaFact]
    public async Task The_facts_page_map_and_stale_flag_pass_through_with_change_notices_and_an_edit_marks_the_markers_stale()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var designer = page.Designer!;
        var raised = new List<string?>();
        designer.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        await designer.Preview.FactsTask;
        Assert.Equal(3, designer.Facts!.TestCount);

        await designer.Preview.RefreshAsync();
        Assert.NotNull(designer.PageMap);
        Assert.Same(designer.Preview.PageMap, designer.PageMap);
        Assert.Contains(nameof(ReportDesignerViewModel.PageMap), raised);
        Assert.False(designer.MarkersStale);

        Assert.True(designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Changed")));
        Assert.True(designer.MarkersStale);
        Assert.Contains(nameof(ReportDesignerViewModel.MarkersStale), raised);

        await designer.Preview.RefreshAsync();
        Assert.False(designer.MarkersStale);
    }

    [AvaloniaFact]
    public void Undo_Redo_and_Save_commands_work_on_the_draft_and_the_status_follows()
    {
        var (_, draft) = NewDraft();
        var page = OpenPage("Custom");
        var designer = page.Designer!;
        Assert.False(designer.UndoCommand.CanExecute(null));
        Assert.Equal("Saved", designer.SaveStatus);

        designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Changed"));
        Assert.True(designer.UndoCommand.CanExecute(null));
        Assert.False(designer.RedoCommand.CanExecute(null));
        Assert.Equal("Unsaved changes", designer.SaveStatus);

        designer.UndoCommand.Execute(null);
        Assert.Equal("Hello", TextOf(designer.Draft.Layout));
        Assert.True(designer.RedoCommand.CanExecute(null));
        designer.RedoCommand.Execute(null);
        Assert.Equal("Changed", TextOf(designer.Draft.Layout));

        designer.SaveCommand.Execute(null);
        Assert.Equal("Saved", designer.SaveStatus);
        Assert.Equal("Changed", TextOf(StoredLayout(draft.Id)));
    }

    [AvaloniaFact]
    public void AddPageCommand_adds_a_page_break_at_the_end_selects_it_and_Undo_takes_it_back()
    {
        NewDraft();
        var designer = OpenPage("Custom").Designer!;
        Assert.True(designer.AddPageCommand.CanExecute(null));
        designer.AddPageCommand.Execute(null);

        Assert.Equal(new[] { "text", "summaryTable", "pageBreak" }, designer.Draft.Layout.Body.Select(b => b.Type));
        Assert.Equal(designer.Draft.Layout.Body[^1].Id, designer.Draft.SelectedBlockId);

        designer.UndoCommand.Execute(null);
        Assert.Equal(2, designer.Draft.Layout.Body.Count);
    }

    [AvaloniaFact]
    public void A_refusal_message_is_cleared_by_the_next_edit_and_by_a_new_selection()
    {
        NewDraft();
        var designer = OpenPage("Custom").Designer!;

        designer.Message = "A page break can't be placed in the header";
        designer.AddPageCommand.Execute(null);
        Assert.Equal(string.Empty, designer.Message);

        designer.Message = "A page break can't be placed in the header";
        Assert.True(designer.HasMessage);
        designer.Draft.SelectedBlockId = designer.Draft.Layout.Body[0].Id;
        Assert.Equal(string.Empty, designer.Message);
        Assert.False(designer.HasMessage);
    }

    [AvaloniaFact]
    public void AddPageCommand_is_off_on_a_read_only_version()
    {
        NewDraft();
        SignInAsPhysicist();

        Assert.False(OpenPage("Custom").Designer!.AddPageCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void The_problems_line_counts_errors_and_warnings_and_Publish_is_refused_while_there_are_errors()
    {
        var layout = Layout();
        layout.Body[0].When = "(((";
        var (_, draft) = NewDraft("Broken", layout);
        var page = OpenPage("Broken");
        var designer = page.Designer!;

        Assert.True(designer.Draft.HasErrors);
        Assert.True(designer.HasErrors);
        Assert.Contains("error", designer.Problems);
        Assert.NotEqual(string.Empty, designer.ProblemDetails);

        page.PublishCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("The draft has 1 error. Fix it before publishing.", page.List.Message);
        Assert.Equal(SuiteStates.Draft, ReportTemplateManager.GetVersion(draft.Id)!.State);

        // fixing it clears the line
        layout = Copy(designer.Draft.Layout);
        layout.Body[0].When = null;
        Assert.True(designer.Draft.Apply(new LayoutEdit(layout, null)));
        Assert.False(designer.HasErrors);
        Assert.Equal("No problems", designer.Problems);
    }

    [AvaloniaFact]
    public void Publish_opens_the_registered_dialog_and_after_publishing_the_list_reloads_on_the_read_only_version()
    {
        var (_, draft) = NewDraft("Ready");
        var page = OpenPage("Ready");
        var (window, _) = Show(page);

        page.PublishCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var dialog = window.GetVisualDescendants().OfType<PublishTemplateView>().Select(v => v.DataContext).OfType<PublishTemplateViewModel>().Single();
        Assert.Equal("Ready", dialog.TemplateName);

        dialog.ChangeNote = "First release";
        dialog.PublishCommand.Execute(null);
        Assert.NotNull(dialog.PublishedVersionNumber);
        Assert.NotNull(page.Designer);   // the dialog is still open, nothing reloaded yet
        dialog.CancelCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(SuiteStates.Published, ReportTemplateManager.GetVersion(draft.Id)!.State);
        Assert.StartsWith("Published as version", page.List.Message);
        Assert.Equal(draft.Id, page.List.SelectedVersion!.VersionId);
        Assert.Equal(draft.Id, page.Designer!.Draft.VersionId);
        Assert.True(page.IsReadOnly);
        Assert.False(page.PublishCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Selecting_another_version_saves_the_open_draft_first()
    {
        var (_, first) = NewDraft("Alpha");
        NewDraft("Beta");
        var page = OpenPage("Alpha");
        Assert.True(page.Designer!.Draft.Apply(TextEdit(page.Designer.Draft.Layout, "Edited in Alpha")));
        Assert.Equal("Hello", TextOf(StoredLayout(first.Id)));   // not saved yet (no autosave timer in tests)
        var old = page.Designer;

        page.List.SelectedTemplate = page.List.Templates.Single(t => t.Name == "Beta");

        Assert.Equal("Edited in Alpha", TextOf(StoredLayout(first.Id)));
        Assert.NotSame(old, page.Designer);
        Assert.Equal("Beta · Draft", page.Designer!.Title);
        Assert.Equal("Hello", TextOf(page.Designer.Draft.Layout));
    }

    [AvaloniaFact]
    public void A_refused_save_keeps_the_draft_open_when_another_version_is_selected()
    {
        var (_, first) = NewDraft("Alpha");
        NewDraft("Beta");
        var page = OpenPage("Alpha");
        var open = page.Designer!;
        open.Draft.Apply(TextEdit(open.Draft.Layout, "Unsaved"));
        SignInAsPhysicist();   // the save is now refused

        page.List.SelectedTemplate = page.List.Templates.Single(t => t.Name == "Beta");

        Assert.Same(open, page.Designer);   // not closed, so the edit is not lost
        Assert.Equal(first.Id, open.Draft.VersionId);
        Assert.Equal("Only an administrator can edit a draft template version.", open.SaveStatus);
        Assert.Equal("Hello", TextOf(StoredLayout(first.Id)));

        string? notice = null;
        void Catch(string _, string message) => notice = message;
        Olympus_2.Services.UserNotices.Raised += Catch;
        try { page.Dispose(); }
        finally { Olympus_2.Services.UserNotices.Raised -= Catch; }
        Assert.Contains("could not be saved", page.LeaveNotice);
        Assert.Equal(page.LeaveNotice, notice);
    }

    [AvaloniaFact]
    public void A_refused_save_puts_the_template_and_version_selection_back_on_the_open_draft()
    {
        var (alpha, first) = NewDraft("Alpha");
        NewDraft("Beta");
        var page = OpenPage("Alpha");
        page.Designer!.Draft.Apply(TextEdit(page.Designer.Draft.Layout, "Unsaved"));
        SignInAsPhysicist();   // the save is now refused

        page.List.SelectedTemplate = page.List.Templates.Single(t => t.Name == "Beta");

        Assert.Equal(alpha.Id, page.List.SelectedTemplate?.Id);   // the list still shows the template the designer holds
        Assert.Equal(first.Id, page.List.SelectedVersion?.Version.Id);
        Assert.Equal(SuiteStates.Draft, page.OpenState);
    }

    [AvaloniaFact]
    public void FlushOpenDraft_saves_the_open_draft_and_Dispose_saves_and_forgets_the_page()
    {
        var (_, draft) = NewDraft();
        var page = OpenPage("Custom");
        page.Designer!.Draft.Apply(TextEdit(page.Designer.Draft.Layout, "On exit"));
        Assert.Equal("Hello", TextOf(StoredLayout(draft.Id)));

        Assert.True(ReportTemplatesViewModel.FlushOpenDraft());
        Assert.Equal("On exit", TextOf(StoredLayout(draft.Id)));

        page.Designer.Draft.Apply(TextEdit(page.Designer.Draft.Layout, "On leave"));
        page.Dispose();
        Assert.Equal("On leave", TextOf(StoredLayout(draft.Id)));
        Assert.True(ReportTemplatesViewModel.FlushOpenDraft());   // no page open now
    }

    // ------------------------------------------------------------------ the real view

    [AvaloniaFact]
    public async Task The_whole_page_draws_the_template_list_palette_canvas_properties_and_preview_on_one_draft()
    {
        var (_, draft) = NewDraft();
        var page = OpenPage("Custom");
        var (window, view) = Show(page);
        await page.Designer!.Preview.FactsTask;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"page bounds {view.Bounds}");
        Assert.True(Named<Control>(view, "DesignerArea").IsEffectivelyVisible);
        Assert.False(Named<Control>(view, "EmptyState").IsEffectivelyVisible);
        var labels = Labels(view);
        Assert.Contains("Report Templates", labels);   // the page title
        Assert.Contains("Templates", labels);          // the left column
        Assert.Contains("Versions", labels);
        Assert.Equal("Custom", Named<TextBlock>(view, "DesignerTitle").Text);
        Assert.True(Named<Control>(view, "ProblemsBadgePass").IsEffectivelyVisible);   // the header badges
        Assert.Contains("Blocks", labels);             // the palette
        Assert.Contains("Presets", labels);
        foreach (var entry in page.Designer.Palette.Entries.Take(3)) Assert.Contains(entry.Label, labels);
        Assert.Contains("Design", labels);              // the two tabs
        Assert.Contains("Preview", labels);
        Assert.Contains("Page and style", labels);     // the properties pane with nothing selected
        Assert.Equal("Saved", Named<TextBlock>(view, "SaveStatusText").Text);
        Assert.True(Named<Button>(view, "UndoButton").IsVisible);   // the page ribbon
        Assert.True(Named<Button>(view, "PublishButton").IsEffectivelyEnabled);

        // the canvas draws the draft's blocks on paper, as pictures made by the real renderer with the sample data (D288)
        var canvas = Named<BlockCanvas>(view, "DesignCanvas");
        Assert.True(canvas.Bounds.Width > 0 && canvas.Bounds.Height > 0, $"canvas bounds {canvas.Bounds}");
        Assert.Same(page.Designer.Draft, canvas.Host);
        Assert.Equal(new[] { "b1", "b2" }, canvas.CardIds);
        Assert.True(canvas.IsPaper);
        Assert.NotNull(page.Designer.Sample);
        Assert.Contains("Page 1", Labels(canvas));
        Assert.NotNull(window.CaptureRenderedFrame());

        // a palette insert shows on the canvas
        designerInsert(page, "heading");
        Assert.Equal(3, canvas.CardIds.Count);
        Assert.Contains(Labels(canvas), l => l!.StartsWith(BlockCatalogue.Find("heading")!.Label));
        Assert.Equal(canvas.CardIds[1], page.Designer.Draft.SelectedBlockId);

        // selecting a block fills the properties pane's title
        page.Designer.Draft.SelectedBlockId = "b1";
        Dispatcher.UIThread.RunJobs();
        var properties = Named<BlockPropertiesPane>(view, "PropertiesPane");
        Assert.Equal(TextLabel, Named<TextBlock>(properties, "TitleText").Text);
        Assert.Contains(properties.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains("FieldLabel") && t.IsEffectivelyVisible);

        // the edit marks the markers stale after a refresh
        await page.Designer.Preview.RefreshAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.False(canvas.MarkersStale);
        page.Designer.Draft.Apply(TextEdit(page.Designer.Draft.Layout, "Again"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(canvas.MarkersStale);
        Assert.NotEqual(0, draft.Id);
    }

    private static void designerInsert(ReportTemplatesViewModel page, string type)
    {
        page.Designer!.Draft.SelectedBlockId = "b1";
        Assert.True(page.Designer.Palette.InsertAfterSelected(page.Designer.Palette.Entries.Single(e => e.Id == type)));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_read_only_version_draws_the_note_and_hides_the_editing_buttons()
    {
        var page = NewPage();   // opens on Standard
        var (_, view) = Show(page);

        Assert.True(Named<TextBlock>(view, "ReadOnlyText").IsEffectivelyVisible);
        Assert.False(Named<Button>(view, "UndoButton").IsEffectivelyEnabled);   // the ribbon stays, its edit buttons are off
        Assert.False(Named<Button>(view, "PublishButton").IsEffectivelyEnabled);
        Assert.Equal("Standard", Named<TextBlock>(view, "DesignerTitle").Text);
        Assert.False(Named<Control>(view, "ProblemsBadgePass").IsEffectivelyVisible);
        Assert.True(Named<BlockCanvas>(view, "DesignCanvas").CardIds.Count > 0);
    }

    [AvaloniaFact]
    public void The_empty_state_shows_when_no_version_is_selected()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var (_, view) = Show(page);

        page.List.SelectedVersion = null;
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<Control>(view, "EmptyState").IsEffectivelyVisible);
        Assert.False(Named<Control>(view, "DesignerArea").IsEffectivelyVisible);
        Assert.Contains(page.EmptyText, Labels(view));
    }

    /// <summary>Every command the page bound before the phase 4 redesign (grep of the original ReportTemplatesView.axaml): each stays bound.</summary>
    private static readonly string[] BoundCommands =
    {
        "List.NewCommand", "List.ImportCommand", "List.DeleteTemplateCommand", "List.NewDraftCommand", "List.NewDraftFromCommand",
        "List.CompareCommand", "List.ExportCommand", "List.RetireCommand", "List.DeleteDraftCommand", "Designer.UndoCommand",
        "Designer.RedoCommand", "Designer.AddPageCommand", "DuplicateBlockCommand", "RemoveBlockCommand", "PublishCommand",
    };

    private static string PageSource()
    {
        return File.ReadAllText(Path.Combine(RepoRoot.Find(), "Views", "ReportTemplatesView.axaml"));
    }

    [AvaloniaFact]
    public void With_no_template_open_the_Edit_group_is_off_and_Publish_is_the_one_Primary_action()
    {
        NewDraft();
        var page = OpenPage("Custom");
        page.List.SelectedVersion = null;
        var (_, view) = Show(page);
        Assert.False(page.HasDesigner);

        // The header has the title and its one-line lead.
        var header = Named<Border>(view, "PageHeader");
        Assert.Contains("ScreenHeader", header.Classes);
        Assert.Contains("Report Templates", Labels(header));
        Assert.True(Named<TextBlock>(view, "PageLead").IsEffectivelyVisible);

        // Every Edit-group button is off without an open template version, and so is Publish.
        var editButtons = Named<RibbonGroup>(view, "EditGroup").GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(new[] { "UndoButton", "RedoButton", "AddPageButton", "DuplicateBlockButton", "RemoveBlockButton" }, editButtons.Select(b => b.Name));
        Assert.All(editButtons, b => Assert.False(b.IsEffectivelyEnabled, $"{b.Name} is enabled with no template open"));
        Assert.False(Named<Button>(view, "PublishButton").IsEffectivelyEnabled);
        Assert.True(Named<Button>(view, "ImportTemplateButton").IsEffectivelyEnabled);   // the Template group stays on

        // Publish is the only Primary button in the header and the ribbon (New Template is Outline).
        var primaries = new Visual[] { header, Named<Border>(view, "PageRibbon") }
            .SelectMany(v => v.GetVisualDescendants().OfType<Button>()).Where(b => b.Classes.Contains("Primary")).Select(b => b.Name).ToArray();
        Assert.Equal(new[] { "PublishButton" }, primaries);
        Assert.Contains("Outline", Named<Button>(view, "NewTemplateButton").Classes);

        // Opening a version turns the Edit group on.
        page.List.SelectedVersion = page.List.Versions.First();
        Dispatcher.UIThread.RunJobs();
        Assert.True(page.HasDesigner);
        Assert.True(Named<RibbonGroup>(view, "EditGroup").IsEffectivelyEnabled);
        Assert.True(Named<Button>(view, "PublishButton").IsEffectivelyEnabled);
    }

    [Fact]
    public void Every_command_the_page_bound_before_the_redesign_is_still_bound()
    {
        var source = PageSource();
        foreach (var command in BoundCommands)
            Assert.Contains($"Command=\"{{Binding {command}}}\"", source);
    }

    [AvaloniaFact]
    public void A_refused_canvas_edit_shows_in_the_designer_message_line()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var (_, view) = Show(page);
        var canvas = Named<BlockCanvas>(view, "DesignCanvas");

        // the canvas reports a refusal through its event; the page puts it on the designer
        var raise = typeof(BlockCanvas).GetField(nameof(BlockCanvas.EditRefused), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var handlers = (Action<string>?)raise!.GetValue(canvas);
        handlers!("A page break can't be placed in the header");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("A page break can't be placed in the header", page.Designer!.Message);
        Assert.True(page.Designer.HasMessage);
        Assert.True(Named<TextBlock>(view, "DesignerMessage").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void The_ribbon_Duplicate_and_Remove_work_on_the_selected_block_and_are_off_without_one()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var draft = page.Designer!.Draft;
        Assert.Equal(SuiteStates.Draft, page.OpenState);
        Assert.Equal("Custom", page.OpenTemplateName);

        draft.SelectedBlockId = null;
        Assert.False(page.DuplicateBlockCommand.CanExecute(null));
        Assert.False(page.RemoveBlockCommand.CanExecute(null));

        draft.SelectedBlockId = "b1";
        Assert.True(page.DuplicateBlockCommand.CanExecute(null));
        page.DuplicateBlockCommand.Execute(null);
        Assert.Equal(3, draft.Layout.Body.Count);
        Assert.NotEqual("b1", draft.SelectedBlockId);   // the copy is selected

        var copy = draft.SelectedBlockId!;
        page.RemoveBlockCommand.Execute(null);
        Assert.Equal(2, draft.Layout.Body.Count);
        Assert.DoesNotContain(draft.Layout.Body, b => b.Id == copy);
        Assert.False(page.RemoveBlockCommand.CanExecute(null));   // nothing is selected after a remove
    }

    [AvaloniaFact]
    public void The_list_counts_and_the_empty_text_follow_the_selection()
    {
        NewDraft();
        var page = OpenPage("Custom");

        Assert.True(page.List.HasVersions);
        Assert.Equal("1 version", page.List.VersionsCountText);
        Assert.Equal($"{page.List.Templates.Count} templates", page.List.TemplatesCountText);

        page.List.SelectedTemplate = null;
        Assert.Empty(page.List.Versions);
        Assert.False(page.List.HasVersions);
        Assert.Equal("0 versions", page.List.VersionsCountText);
        Assert.Equal("Select a template to see its versions.", page.List.NoVersionsText);
    }

    [AvaloniaFact]
    public void The_ribbon_Duplicate_and_Remove_are_off_for_a_read_only_version()
    {
        var page = NewPage();   // opens on Standard, which is published
        page.Designer!.Draft.SelectedBlockId = page.Designer.Draft.Layout.Body[0].Id;

        Assert.Equal(SuiteStates.Published, page.OpenState);
        Assert.False(page.DuplicateBlockCommand.CanExecute(null));
        Assert.False(page.RemoveBlockCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void The_ribbon_buttons_follow_the_selection_and_the_Preview_tab_shows_the_report_area()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var (window, view) = Show(page);
        var tabs = Named<TabControl>(view, "DesignerTabs");

        Assert.Equal(new[] { "New Template", "Import…", "Delete Template", "New Draft", "New Draft From…", "Compare…", "Export…", "Retire", "Delete Draft", "Undo", "Redo", "Add Page", "Duplicate", "Remove", "Publish" },
            view.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("RibbonButton"))
                .Select(b => b.GetVisualDescendants().OfType<TextBlock>().Single().Text).ToArray());
        Assert.False(Named<Button>(view, "DuplicateBlockButton").IsEffectivelyEnabled);
        page.Designer!.Draft.SelectedBlockId = "b1";
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<Button>(view, "DuplicateBlockButton").IsEffectivelyEnabled);
        Assert.True(Named<Button>(view, "RemoveBlockButton").IsEffectivelyEnabled);

        // Design is the first tab; the preview pane is not drawn until the Preview tab is chosen, and then it has the room of the tab.
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.True(Named<BlockCanvas>(view, "DesignCanvas").IsEffectivelyVisible);
        tabs.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var preview = Named<ReportPreviewPane>(view, "PreviewPane");
        Assert.True(preview.IsEffectivelyVisible);
        Assert.Contains("Test session", Labels(preview));
        Assert.Contains("Choose a test session and select Refresh Preview to see the report.", Labels(preview));
        Assert.True(preview.Bounds.Height > 400 && preview.Bounds.Width > 600, $"preview bounds {preview.Bounds}");
    }

    private static KeyEventArgs Press(Control target, Key key, KeyModifiers modifiers)
    {
        var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        target.RaiseEvent(e);
        Dispatcher.UIThread.RunJobs();
        return e;
    }

    [AvaloniaFact]
    public void Ctrl_Z_Ctrl_Y_and_Ctrl_S_work_from_the_keyboard_even_inside_a_text_box()
    {
        var (_, draft) = NewDraft();
        var page = OpenPage("Custom");
        var (_, view) = Show(page);
        var designer = page.Designer!;
        designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Typed"));
        var box = view.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);

        Assert.True(Press(box, Key.Z, KeyModifiers.Control).Handled);
        Assert.Equal("Hello", TextOf(designer.Draft.Layout));

        Assert.True(Press(box, Key.Y, KeyModifiers.Control).Handled);
        Assert.Equal("Typed", TextOf(designer.Draft.Layout));

        Assert.True(Press(box, Key.S, KeyModifiers.Control).Handled);
        Assert.Equal("Saved", designer.SaveStatus);
        Assert.Equal("Typed", TextOf(StoredLayout(draft.Id)));
    }

    [AvaloniaFact]
    public void Ctrl_P_opens_the_Publish_dialog_and_the_shortcuts_are_ignored_while_it_is_open()
    {
        var (_, draft) = NewDraft();
        var page = OpenPage("Custom");
        var (window, view) = Show(page);
        var designer = page.Designer!;
        designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Typed"));

        Assert.True(Press(Named<BlockCanvas>(view, "DesignCanvas"), Key.P, KeyModifiers.Control).Handled);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Single(window.GetVisualDescendants().OfType<PublishTemplateView>());
        Assert.Equal("Typed", TextOf(StoredLayout(draft.Id)));   // Publish saved the draft first

        designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Behind the dialog"));
        var undo = Press(Named<BlockCanvas>(view, "DesignCanvas"), Key.Z, KeyModifiers.Control);
        Assert.False(undo.Handled);
        Assert.Equal("Behind the dialog", TextOf(designer.Draft.Layout));
    }

    [AvaloniaFact]
    public void The_shortcuts_do_nothing_without_an_open_version()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var (_, view) = Show(page);
        page.List.SelectedVersion = null;
        Dispatcher.UIThread.RunJobs();

        Assert.False(Press(view, Key.Z, KeyModifiers.Control).Handled);
        Assert.False(Press(view, Key.P, KeyModifiers.Control).Handled);
    }

    [AvaloniaFact]
    public void A_shortcut_is_handled_only_when_its_command_can_run()
    {
        NewDraft();
        var page = OpenPage("Custom");
        var (_, view) = Show(page);
        var designer = page.Designer!;

        // Nothing edited: Ctrl+S and Ctrl+P are handled exactly when the command can execute (Run's contract).
        var canSave = designer.SaveCommand.CanExecute(null);
        Assert.Equal(canSave, Press(view, Key.S, KeyModifiers.Control).Handled);
        designer.Draft.Apply(TextEdit(designer.Draft.Layout, "Typed"));
        var canSaveNow = designer.SaveCommand.CanExecute(null);
        Assert.True(canSaveNow);
        Assert.True(Press(view, Key.S, KeyModifiers.Control).Handled);
    }
}
