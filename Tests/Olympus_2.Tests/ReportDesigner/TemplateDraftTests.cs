using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>
/// The Report Templates page's Templates pane and draft: the template list and version list, the draft view model (Apply, Undo, Redo,
/// save on leave, access), the publish flow, and the real Templates pane and Publish dialog drawn in a headless window.
/// </summary>
public sealed class TemplateDraftTests : IDisposable
{
    private readonly TestDatabase _db;

    public TemplateDraftTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    // ------------------------------------------------------------------ helpers

    private static ReportLayout Layout(string text = "Hello")
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = text } });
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

    private (ReportTemplate Template, ReportTemplateVersion Draft) NewDraft(string name = "Custom", string scope = "Any", ReportLayout? layout = null)
    {
        var template = ReportTemplateManager.CreateTemplate(name, scope, null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout ?? Layout());
        return (template, draft);
    }

    private (ReportTemplate Template, int VersionId) NewPublished(string name = "Published", string text = "Hello")
    {
        var (template, draft) = NewDraft(name, "Any", Layout(text));
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Setup").Published);
        return (template, draft.Id);
    }

    private TemplateListViewModel NewList(bool confirm = true) =>
        new() { Confirm = (_, _) => Task.FromResult(confirm) };

    private static PublishTemplateViewModel NewPublishDialog(int draftId) =>
        new(new DialogManager(), draftId);

    private static void SignInAsPhysicist() =>
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };

    // ------------------------------------------------------------------ the template list

    [Fact]
    public void The_list_loads_the_templates_including_Standard_and_its_versions()
    {
        var vm = NewList();

        var standard = Assert.Single(vm.Templates, t => t.Name == ReportTemplateManager.StandardName);
        Assert.Equal(standard.Id, vm.SelectedTemplate!.Id);
        Assert.True(vm.HasTemplate);
        var row = Assert.Single(vm.Versions);
        Assert.Equal("Version 1", row.Label);
        Assert.Equal(SuiteStates.Published, row.State);
        Assert.Same(row, vm.SelectedVersion);
        Assert.StartsWith("Standard layout", row.Note);   // followed by "Used by N releases" when a seeded release includes it
        Assert.Equal("Template Versions", vm.VersionsTitle);
    }

    [Fact]
    public void A_version_row_adds_how_many_releases_use_it_to_its_note()
    {
        var version = new ReportTemplateVersion { Id = 5, VersionNumber = 2, State = SuiteStates.Published, ChangeNote = "Wider margins" };

        Assert.Equal("Wider margins", new TemplateVersionRow(version).Note);
        Assert.Equal("Wider margins · Used by 1 release", new TemplateVersionRow(version, 1).Note);
        Assert.Equal("Wider margins · Used by 3 releases", new TemplateVersionRow(version, 3).Note);
        Assert.Equal("Draft", new TemplateVersionRow(new ReportTemplateVersion { State = SuiteStates.Draft }).Label);
    }

    [Fact]
    public void New_creates_a_template_with_the_chosen_scope_and_selects_it()
    {
        var vm = NewList();
        vm.NewName = "  Acme CT  ";
        vm.NewScope = "CT";

        vm.NewCommand.Execute(null);

        var stored = Assert.Single(ReportTemplateManager.GetTemplates(), t => t.Name == "Acme CT");
        Assert.Equal("CT", stored.Scope);
        Assert.Equal(stored.Id, vm.SelectedTemplate!.Id);
        Assert.Equal("", vm.NewName);
        Assert.Equal("Template Acme CT created.", vm.Message);
        Assert.Empty(vm.Versions);
        Assert.Contains("Any", vm.Scopes);
        Assert.Contains("CT", vm.Scopes);
    }

    [Fact]
    public void New_refuses_an_empty_name_and_a_name_in_use_and_shows_the_message()
    {
        var vm = NewList();
        var before = ReportTemplateManager.GetTemplates().Count;

        vm.NewName = "   ";
        vm.NewCommand.Execute(null);
        Assert.Equal("Type a name for the new template.", vm.Message);

        vm.NewName = "standard";
        vm.NewCommand.Execute(null);
        Assert.Equal("There is already a test report template named standard.", vm.Message);
        Assert.Equal(before, ReportTemplateManager.GetTemplates().Count);
    }

    [Fact]
    public async Task New_Draft_From_copies_the_selected_version_into_a_draft_and_asks_before_replacing_one()
    {
        var vm = NewList();
        var standard = vm.SelectedTemplate!;
        var version1 = ReportTemplateManager.GetStandardVersion1()!;
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == version1.Id);

        await vm.NewDraftFromCommand.ExecuteAsync(null);

        var draft = Assert.Single(ReportTemplateManager.GetVersions(standard.Id), v => v.State == SuiteStates.Draft);
        Assert.Equal(version1.Id, draft.BasedOnVersionId);
        Assert.Equal("Draft started from Version 1.", vm.Message);
        Assert.Contains(vm.Versions, v => v.State == SuiteStates.Draft);

        // A second New Draft From... asks; declining keeps the draft that exists.
        vm.Confirm = (_, _) => Task.FromResult(false);
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == version1.Id);
        await vm.NewDraftFromCommand.ExecuteAsync(null);
        Assert.Equal(draft.Id, Assert.Single(ReportTemplateManager.GetVersions(standard.Id), v => v.State == SuiteStates.Draft).Id);
    }

    [Fact]
    public async Task Delete_Draft_removes_the_draft_and_is_not_offered_for_a_published_version()
    {
        var (template, versionId) = NewPublished("Has a draft");
        ReportTemplateManager.CreateDraft(template.Id, versionId);
        var vm = NewList();
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == template.Id);

        vm.SelectedVersion = vm.Versions.Single(v => v.State == SuiteStates.Published);
        Assert.False(vm.CanDeleteDraft);
        vm.SelectedVersion = vm.Versions.Single(v => v.State == SuiteStates.Draft);
        Assert.True(vm.CanDeleteDraft);

        await vm.DeleteDraftCommand.ExecuteAsync(null);

        Assert.DoesNotContain(ReportTemplateManager.GetVersions(template.Id), v => v.State == SuiteStates.Draft);
        Assert.Equal("Draft deleted.", vm.Message);
    }

    [Fact]
    public async Task Retire_retires_a_published_version_only_when_confirmed()
    {
        var (template, versionId) = NewPublished("To retire");
        var vm = NewList(confirm: false);
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == template.Id);
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == versionId);
        Assert.True(vm.CanRetire);

        await vm.RetireCommand.ExecuteAsync(null);
        Assert.Equal(SuiteStates.Published, ReportTemplateManager.GetVersion(versionId)!.State);

        vm.Confirm = (_, _) => Task.FromResult(true);
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == versionId);
        await vm.RetireCommand.ExecuteAsync(null);

        Assert.Equal(SuiteStates.Retired, ReportTemplateManager.GetVersion(versionId)!.State);
        Assert.Equal("Version 1 retired.", vm.Message);
        Assert.False(vm.CanRetire);
        Assert.True(vm.CanNewDraftFrom);
    }

    [Fact]
    public async Task A_refused_write_shows_the_managers_message()
    {
        var (template, versionId) = NewPublished("Refusals");
        ReportTemplateManager.CreateDraft(template.Id, versionId);
        var vm = NewList();
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == template.Id);

        // A second blank draft.
        vm.NewDraftCommand.Execute(null);
        Assert.Equal("This test report template already has a draft.", vm.Message);

        // A template with a published version is kept.
        await vm.DeleteTemplateCommand.ExecuteAsync(null);
        Assert.Equal("Refusals has a published or retired version, so it cannot be deleted.", vm.Message);
        Assert.NotNull(ReportTemplateManager.GetTemplate(template.Id));

        // A non-administrator is refused by the manager.
        SignInAsPhysicist();
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == versionId);
        await vm.RetireCommand.ExecuteAsync(null);
        Assert.Equal("Only an administrator can retire a template version.", vm.Message);
        Assert.Equal(SuiteStates.Published, ReportTemplateManager.GetVersion(versionId)!.State);
    }

    [Fact]
    public async Task Delete_Template_removes_a_template_with_no_published_version()
    {
        var vm = NewList();
        vm.NewName = "Scratch";
        vm.NewCommand.Execute(null);
        var scratch = vm.SelectedTemplate!;
        vm.NewDraftCommand.Execute(null);
        Assert.Single(vm.Versions);

        await vm.DeleteTemplateCommand.ExecuteAsync(null);

        Assert.Null(ReportTemplateManager.GetTemplate(scratch.Id));
        Assert.DoesNotContain(vm.Templates, t => t.Id == scratch.Id);
        Assert.Equal("Template Scratch deleted.", vm.Message);
    }

    [Fact]
    public void Compare_opens_a_diff_of_the_two_versions()
    {
        var (template, firstId) = NewPublished("Compared", "Hello");
        var second = ReportTemplateManager.CreateDraft(template.Id, firstId);
        ReportTemplateManager.SaveDraft(second.Id, Layout("Goodbye"));
        Assert.True(ReportTemplateManager.Publish(second.Id, "Reworded").Published);
        var vm = NewList();
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == template.Id);
        vm.CompareWith = vm.Versions.Single(v => v.VersionId == firstId);
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == second.Id);
        Assert.True(vm.CanCompare);

        vm.CompareCommand.Execute(null);

        Assert.NotNull(vm.Diff);
        Assert.True(vm.HasDiff);
        Assert.Equal("Version 1 to Version 2", vm.Diff!.Title);
        Assert.Equal("1 changed", vm.Diff.Summary);
        Assert.Contains(vm.Diff.Lines, l => l.Heading == "b1: props.text");
        vm.CloseDiffCommand.Execute(null);
        Assert.Null(vm.Diff);
    }

    [Fact]
    public void Compare_refuses_a_version_whose_layout_cannot_be_read_and_opens_no_diff()
    {
        var (template, firstId) = NewPublished("Unreadable compare", "Hello");
        var second = ReportTemplateManager.CreateDraft(template.Id, firstId);
        Assert.True(ReportTemplateManager.Publish(second.Id, "Next").Published);
        using (var c = _db.Open())
            Db.Execute(c, "UPDATE ReportTemplateVersions SET Layout = $l WHERE ID = $id", ("$l", "{ not json"), ("$id", second.Id));
        var vm = NewList();
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == template.Id);
        vm.CompareWith = vm.Versions.Single(v => v.VersionId == firstId);
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == second.Id);

        vm.CompareCommand.Execute(null);

        Assert.Null(vm.Diff);
        Assert.False(vm.HasDiff);
        Assert.Equal("The layout of Version 2 could not be read.", vm.Message);
    }

    [Fact]
    public void Reload_keeps_the_selection_and_tells_the_page_only_when_the_selected_version_changed()
    {
        var (template, firstId) = NewPublished("Reloaded", "Hello");
        var draft = ReportTemplateManager.CreateDraft(template.Id, firstId);
        var vm = NewList();
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == template.Id);
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == draft.Id);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Reload();

        Assert.Equal(template.Id, vm.SelectedTemplate!.Id);
        Assert.Equal(draft.Id, vm.SelectedVersion!.VersionId);
        Assert.DoesNotContain(nameof(TemplateListViewModel.SelectedVersion), raised);

        // The selected draft is gone: the selection moves and the page is told once.
        ReportTemplateManager.DeleteDraft(draft.Id);
        vm.Reload();
        Assert.Equal(firstId, vm.SelectedVersion!.VersionId);
        Assert.Single(raised, nameof(TemplateListViewModel.SelectedVersion));
    }

    // ------------------------------------------------------------------ the draft

    [Fact]
    public void Apply_Undo_and_Redo_replace_the_layout_and_tell_the_view()
    {
        var (_, draft) = NewDraft();
        var vm = new TemplateDraftViewModel(draft.Id);
        Assert.True(vm.CanEdit);
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanUndo);
        var original = vm.Layout;
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        Assert.True(vm.Apply(TextEdit(vm.Layout, "Changed")));

        Assert.Equal("Changed", TextOf(vm.Layout));
        Assert.NotSame(original, vm.Layout);
        Assert.Contains(nameof(TemplateDraftViewModel.Layout), raised);
        Assert.True(vm.IsDirty);
        Assert.True(vm.CanUndo);
        Assert.False(vm.CanRedo);
        Assert.True(vm.UndoCommand.CanExecute(null));
        Assert.Equal("Hello", TextOf(original));   // the old layout object is never changed in place

        raised.Clear();
        var applied = vm.Layout;
        vm.UndoCommand.Execute(null);
        Assert.Equal("Hello", TextOf(vm.Layout));
        Assert.NotSame(applied, vm.Layout);
        Assert.Contains(nameof(TemplateDraftViewModel.Layout), raised);
        Assert.True(vm.CanRedo);
        Assert.False(vm.CanUndo);

        raised.Clear();
        vm.RedoCommand.Execute(null);
        Assert.Equal("Changed", TextOf(vm.Layout));
        Assert.Contains(nameof(TemplateDraftViewModel.Layout), raised);
        Assert.False(vm.CanRedo);
        Assert.True(vm.CanUndo);

        // Another edit after an Undo drops the redo history.
        vm.UndoCommand.Execute(null);
        Assert.True(vm.Apply(TextEdit(vm.Layout, "Other")));
        Assert.False(vm.CanRedo);
    }

    [Fact]
    public void Apply_selects_the_block_an_edit_names_and_Undo_drops_a_selection_that_is_gone()
    {
        var (_, draft) = NewDraft();
        var vm = new TemplateDraftViewModel(draft.Id);
        var more = Copy(vm.Layout);
        more.Body.Add(new ReportBlock { Type = "text", Id = "b2", Props = new JsonObject { ["text"] = "Second" } });

        Assert.True(vm.Apply(new LayoutEdit(more, null, "b2")));
        Assert.Equal("b2", vm.SelectedBlockId);

        vm.UndoCommand.Execute(null);
        Assert.Null(vm.SelectedBlockId);
        Assert.Single(vm.Layout.Body);
    }

    [Fact]
    public void Flushing_saves_the_draft_and_an_untouched_draft_is_not_written()
    {
        var (_, draft) = NewDraft();
        var vm = new TemplateDraftViewModel(draft.Id);
        Assert.True(vm.Flush());

        Assert.True(vm.Apply(TextEdit(vm.Layout, "Changed")));
        Assert.Equal("Hello", TextOf(LayoutJson.Read(ReportTemplateManager.GetVersion(draft.Id)!.Layout).Layout!));

        Assert.True(vm.Flush());

        Assert.False(vm.IsDirty);
        Assert.Equal("", vm.SaveError);
        Assert.Equal("Changed", TextOf(LayoutJson.Read(ReportTemplateManager.GetVersion(draft.Id)!.Layout).Layout!));
    }

    [Fact]
    public void A_save_the_manager_refuses_is_reported_and_the_draft_stays_dirty()
    {
        var (_, draft) = NewDraft();
        var vm = new TemplateDraftViewModel(draft.Id);
        Assert.True(vm.Apply(TextEdit(vm.Layout, "Changed")));
        SignInAsPhysicist();

        Assert.False(vm.Flush());

        Assert.True(vm.IsDirty);
        Assert.Equal("Only an administrator can edit a draft template version.", vm.SaveError);
    }

    [Fact]
    public void An_edit_with_a_problem_changes_nothing()
    {
        var (_, draft) = NewDraft();
        var vm = new TemplateDraftViewModel(draft.Id);
        var before = vm.Layout;
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        var applied = vm.Apply(new LayoutEdit(vm.Layout, "A page break can't be placed in the header"));

        Assert.False(applied);
        Assert.Same(before, vm.Layout);
        Assert.Equal("A page break can't be placed in the header", vm.EditProblem);
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanUndo);
        Assert.DoesNotContain(nameof(TemplateDraftViewModel.Layout), raised);

        // A good edit afterwards clears the problem text.
        Assert.True(vm.Apply(TextEdit(vm.Layout, "Changed")));
        Assert.Equal("", vm.EditProblem);
    }

    [Fact]
    public void A_published_version_opens_read_only()
    {
        var (_, versionId) = NewPublished("Read only");
        var vm = new TemplateDraftViewModel(versionId);

        Assert.False(vm.IsDraft);
        Assert.False(vm.CanEdit);
        Assert.False(vm.Apply(TextEdit(vm.Layout, "Changed")));
        Assert.Equal("Hello", TextOf(vm.Layout));
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public void A_non_administrator_cannot_edit_the_draft()
    {
        var (_, draft) = NewDraft();
        SignInAsPhysicist();
        var vm = new TemplateDraftViewModel(draft.Id);

        Assert.True(vm.IsDraft);
        Assert.False(vm.CanEdit);
        Assert.False(vm.Apply(TextEdit(vm.Layout, "Changed")));
        Assert.Equal("Hello", TextOf(vm.Layout));
        Assert.False(vm.IsDirty);
        Assert.False(vm.UndoCommand.CanExecute(null));
    }

    [Fact]
    public void The_scope_decides_which_tests_and_sections_a_block_may_name()
    {
        var (_, ctDraft) = NewDraft("CT report", "CT");
        var (_, anyDraft) = NewDraft("Any report", "Any");

        var ct = new TemplateDraftViewModel(ctDraft.Id);
        var any = new TemplateDraftViewModel(anyDraft.Id);

        Assert.NotEmpty(ct.TestChoices);
        Assert.NotEmpty(ct.SectionChoices);
        Assert.All(ct.TestChoices, c => Assert.False(string.IsNullOrWhiteSpace(c.Id)));
        Assert.Empty(any.TestChoices);
        Assert.Empty(any.SectionChoices);
    }

    [Fact]
    public void The_problems_follow_the_layout_and_a_missing_test_is_a_warning_for_a_modality_and_an_error_for_Any()
    {
        var withMissingTest = Layout();
        withMissingTest.Body.Add(new ReportBlock { Type = "formula", Id = "b2", Props = new JsonObject { ["testId"] = "no-such-test" } });
        var (_, ctDraft) = NewDraft("CT missing", "CT", withMissingTest);
        var (_, anyDraft) = NewDraft("Any missing", "Any", Copy(withMissingTest));

        var ct = new TemplateDraftViewModel(ctDraft.Id);
        var any = new TemplateDraftViewModel(anyDraft.Id);

        var warning = Assert.Single(ct.Problems, p => p.Code == "R603");
        Assert.Equal(ProblemSeverity.Warning, warning.Severity);
        Assert.False(ct.HasErrors);
        var error = Assert.Single(any.Problems, p => p.Code == "R603");
        Assert.Equal(ProblemSeverity.Error, error.Severity);
        Assert.True(any.HasErrors);

        // Removing the block clears it, and Undo brings it back.
        var without = Copy(ct.Layout);
        without.Body.RemoveAll(b => b.Id == "b2");
        Assert.True(ct.Apply(new LayoutEdit(without, null)));
        Assert.DoesNotContain(ct.Problems, p => p.Code == "R603");
        ct.UndoCommand.Execute(null);
        Assert.Contains(ct.Problems, p => p.Code == "R603");
    }

    // ------------------------------------------------------------------ publish

    [Fact]
    public void Publishing_is_refused_while_the_layout_has_an_error()
    {
        var broken = Layout();
        broken.Body.Add(new ReportBlock { Type = "text", Id = "b2", Props = new JsonObject { ["text"] = "Serial {unit.serialNo}" } });
        var (_, draft) = NewDraft("Broken", "Any", broken);

        var vm = NewPublishDialog(draft.Id);
        vm.ChangeNote = "A note";

        Assert.True(vm.HasErrors);
        Assert.Contains(vm.Errors, e => e.StartsWith("R602 b2:") && e.Contains("unit.serialNo"));
        Assert.False(vm.CanPublish);
        Assert.False(vm.PublishCommand.CanExecute(null));
        var direct = ReportTemplateManager.Publish(draft.Id, "A note");
        Assert.False(direct.Published);
        Assert.Equal(SuiteStates.Draft, ReportTemplateManager.GetVersion(draft.Id)!.State);
    }

    [Fact]
    public void A_layout_that_cannot_be_read_is_not_editable_and_not_publishable()
    {
        var template = ReportTemplateManager.CreateTemplate("Unreadable", "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        using (var c = _db.Open())
            Db.Execute(c, "UPDATE ReportTemplateVersions SET Layout = $l WHERE ID = $id",
                ("$l", """{"schemaVersion":1,"body":[{"type":"summryTable","id":"b1","props":{}}]}"""), ("$id", draft.Id));

        var editor = new TemplateDraftViewModel(draft.Id);
        Assert.StartsWith("This template version could not be read:", editor.LoadError);
        Assert.False(editor.CanEdit);
        Assert.False(editor.Apply(TextEdit(Layout(), "Changed")));
        Assert.True(editor.Flush());   // nothing was changed, so nothing is written over the stored text

        var dialog = NewPublishDialog(draft.Id);
        dialog.ChangeNote = "A note";
        Assert.Contains(dialog.Errors, e => e.StartsWith("R601") && e.Contains("summryTable"));
        Assert.False(dialog.CanPublish);
    }

    [Fact]
    public void Publishing_needs_a_change_note_and_then_publishes_through_the_manager()
    {
        var (template, draft) = NewDraft("To publish");
        var vm = NewPublishDialog(draft.Id);
        Assert.False(vm.HasErrors);
        Assert.False(vm.CanPublish);
        Assert.False(vm.PublishCommand.CanExecute(null));

        vm.ChangeNote = "First version";
        Assert.True(vm.CanPublish);
        vm.PublishCommand.Execute(null);

        var published = ReportTemplateManager.GetVersion(draft.Id)!;
        Assert.Equal(SuiteStates.Published, published.State);
        Assert.Equal(1, published.VersionNumber);
        Assert.Equal("First version", published.ChangeNote);
        Assert.True(vm.HasPublished);
        Assert.Equal(1, vm.PublishedVersionNumber);
        Assert.Null(vm.ErrorMessage);
        Assert.Equal("Published To publish as version 1.", vm.ResultMessage);
        Assert.False(vm.CanPublish);
        Assert.Equal(template.Id, published.TemplateId);
    }

    [Fact]
    public void A_database_failure_while_publishing_is_shown_in_the_dialog()
    {
        var (_, draft) = NewDraft("Database failure");
        var vm = NewPublishDialog(draft.Id);
        vm.ChangeNote = "A note";
        using (var c = _db.Open())
            Db.Execute(c, "CREATE TRIGGER FailPublish BEFORE UPDATE ON ReportTemplateVersions BEGIN SELECT RAISE(ABORT, 'disk failure'); END;");

        vm.PublishCommand.Execute(null);

        Assert.Equal("The template version could not be published.", vm.ErrorMessage);
        Assert.False(vm.HasPublished);
        Assert.Equal(SuiteStates.Draft, ReportTemplateManager.GetVersion(draft.Id)!.State);
    }

    [Fact]
    public void A_refusal_from_the_manager_is_shown_in_the_dialog()
    {
        var (_, draft) = NewDraft("Refused");
        var vm = NewPublishDialog(draft.Id);
        vm.ChangeNote = "A note";
        SignInAsPhysicist();

        vm.PublishCommand.Execute(null);

        Assert.Equal("Only an administrator can publish a template version.", vm.ErrorMessage);
        Assert.False(vm.HasPublished);
        Assert.Equal(SuiteStates.Draft, ReportTemplateManager.GetVersion(draft.Id)!.State);
    }

    [Fact]
    public void The_diff_summary_is_against_the_latest_published_version()
    {
        var (template, firstId) = NewPublished("Diffed", "Hello");
        var draft = ReportTemplateManager.CreateDraft(template.Id, firstId);
        var vm = NewPublishDialog(draft.Id);
        Assert.True(vm.Diff.IsEmpty);
        Assert.Equal("No changes", vm.Diff.Summary);
        Assert.Equal("Version 1 to Draft", vm.Diff.Title);

        var changed = Copy(Layout("Reworded"));
        changed.Body.Add(new ReportBlock { Type = "text", Id = "b2", Props = new JsonObject { ["text"] = "More" } });
        changed.Page.Margins = 50;
        ReportTemplateManager.SaveDraft(draft.Id, changed);
        var reopened = NewPublishDialog(draft.Id);

        Assert.Equal("1 added, 1 changed; page: margins", reopened.Diff.Summary);
        Assert.Contains(reopened.Diff.Lines, l => l.Heading == "Block added" && l.Detail.StartsWith("b2"));
        Assert.Contains(reopened.Diff.Lines, l => l.Heading == "Page setting" && l.Detail == "margins");
    }

    [Fact]
    public void The_first_publish_is_compared_with_nothing()
    {
        var (_, draft) = NewDraft("Brand new");

        var vm = NewPublishDialog(draft.Id);

        Assert.Equal("Nothing to Draft", vm.Diff.Title);
        Assert.Contains("1 added", vm.Diff.Summary);
    }

    // ------------------------------------------------------------------ the drawn panes

    private static Window ShowIn(Control content, double width = 900, double height = 1000)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static List<string?> VisibleTexts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    private static List<string?> VisibleButtons(Visual root) =>
        root.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)
            .Select(b => b.Content as string ?? b.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text).ToList();

    [AvaloniaFact]
    public void The_Templates_pane_draws_the_templates_the_versions_and_a_diff()
    {
        var (template, firstId) = NewPublished("Drawn template", "Hello");
        var second = ReportTemplateManager.CreateDraft(template.Id, firstId);
        ReportTemplateManager.SaveDraft(second.Id, Layout("Goodbye"));
        Assert.True(ReportTemplateManager.Publish(second.Id, "Reworded").Published);
        ReportTemplateManager.CreateDraft(template.Id, second.Id);
        var vm = NewList();
        vm.SelectedTemplate = vm.Templates.Single(t => t.Id == template.Id);
        var pane = new TemplateListPane { DataContext = vm };
        var window = ShowIn(pane);
        try
        {
            Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
            var texts = VisibleTexts(pane);
            Assert.Contains(ReportTemplateManager.StandardName, texts);
            Assert.Contains("Drawn template", texts);
            Assert.Contains("Versions", texts);
            Assert.Contains("Templates", texts);
            Assert.Contains("Version 2", texts);
            Assert.Contains("Version 1", texts);
            Assert.Contains("Draft", texts);
            Assert.Contains("Reworded", texts);
            Assert.Equal(vm.Templates.Count, pane.GetVisualDescendants().OfType<ListBox>().First().ItemCount);
            Assert.Equal(vm.Versions.Count, pane.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "VersionList").ItemCount);
            Assert.Contains("3 versions", texts);
            Assert.False(pane.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "ComparisonPanel").IsEffectivelyVisible);

            // Compare draws the diff through this pane's template.
            vm.CompareWith = vm.Versions.Single(v => v.VersionId == firstId);
            vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == second.Id);
            vm.CompareCommand.Execute(null);
            Settle(window);

            var afterCompare = VisibleTexts(pane);
            Assert.Contains("Version 1 to Version 2", afterCompare);
            Assert.Contains("1 changed", afterCompare);
            Assert.Contains("b1: props.text", afterCompare);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_Templates_pane_shows_its_empty_state_when_there_are_no_templates()
    {
        var vm = NewList();
        Assert.True(vm.HasTemplates);   // Standard is seeded
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var pane = new TemplateListPane { DataContext = vm };
        var window = ShowIn(pane);
        try
        {
            var empty = pane.GetVisualDescendants().OfType<StackPanel>().Single(s => s.Name == "NoTemplatesState");
            Assert.False(empty.IsEffectivelyVisible);
            Assert.True(pane.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "TemplateList").IsEffectivelyVisible);

            vm.Templates.Clear();
            Settle(window);

            Assert.False(vm.HasTemplates);
            Assert.Contains(nameof(TemplateListViewModel.HasTemplates), raised);
            Assert.True(empty.IsEffectivelyVisible);
            Assert.Contains("No templates yet", VisibleTexts(pane));
            Assert.False(pane.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "TemplateList").IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_Templates_pane_creates_a_template_from_the_typed_name()
    {
        var vm = NewList();
        var pane = new TemplateListPane { DataContext = vm };
        var window = ShowIn(pane);
        try
        {
            // The name box and the New Template button are in the page ribbon's flyout; the list shows what the command creates.
            vm.NewName = "Typed in the box";
            vm.NewCommand.Execute(null);
            Settle(window);

            Assert.Contains(ReportTemplateManager.GetTemplates(), t => t.Name == "Typed in the box");
            Assert.Contains("Typed in the box", VisibleTexts(pane));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_Publish_dialog_draws_the_problems_the_diff_and_the_note_box()
    {
        var (template, firstId) = NewPublished("Dialog template", "Hello");
        var draft = ReportTemplateManager.CreateDraft(template.Id, firstId);
        var changed = Copy(Layout("Reworded"));
        changed.Body.Add(new ReportBlock { Type = "text", Id = "b2", Props = new JsonObject { ["text"] = "Serial {unit.serialNo}" } });
        ReportTemplateManager.SaveDraft(draft.Id, changed);
        var vm = NewPublishDialog(draft.Id);
        var view = new PublishTemplateView { DataContext = vm };
        var window = ShowIn(view);
        try
        {
            Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");
            var texts = VisibleTexts(view);
            Assert.Contains("Publish Template Version", texts);
            Assert.Contains(texts, t => t is not null && t.StartsWith("Publishing makes this draft the next published version"));   // the header's Lead
            // The body follows the suite's Publish screen: before you publish (errors), warnings, the change note, then what changes.
            Assert.Contains("Before you publish", texts);
            Assert.Contains("Fix these errors before publishing", texts);
            Assert.DoesNotContain("No errors", texts);
            Assert.Contains("Change note", texts);
            Assert.Contains(texts, t => t is not null && t.StartsWith("R602 b2:"));
            Assert.Contains("What changes", texts);
            Assert.Equal("1 added, 1 changed", vm.Diff.Summary);
            Assert.Contains("1 added, 1 changed", texts);
            Assert.Contains("Block added", texts);
            var publish = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_PrimaryButton");
            Assert.False(publish.IsEnabled);   // an error blocks publishing, note or not

            // Fix the error: the dialog is built again for the corrected draft and publishes.
            ReportTemplateManager.SaveDraft(draft.Id, Copy(Layout("Reworded")));
            var fixedVm = NewPublishDialog(draft.Id);
            view.DataContext = fixedVm;
            Settle(window);
            Assert.DoesNotContain("Fix these errors before publishing", VisibleTexts(view));
            Assert.Contains("No errors", VisibleTexts(view));
            Assert.False(publish.IsEnabled);   // no change note yet
            view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ChangeNoteBox").Text = "Reworded the report";
            Settle(window);
            Assert.True(publish.IsEnabled);

            publish.Command!.Execute(null);
            Settle(window);

            Assert.Equal(SuiteStates.Published, ReportTemplateManager.GetVersion(draft.Id)!.State);
            Assert.Contains($"Published Dialog template as version {fixedVm.PublishedVersionNumber}.", VisibleTexts(view));
            Assert.Contains("Close", VisibleButtons(view));
            Assert.DoesNotContain("Publish", VisibleButtons(view));
        }
        finally
        {
            window.Close();
        }
    }
}
