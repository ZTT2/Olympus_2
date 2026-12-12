using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The open draft of a test report template, for the report designer: it holds the layout in a
/// <see cref="DraftEditorViewModel{T}"/> (Undo, Redo, autosave and save on leave, as the test designer's draft), applies the edits the
/// <see cref="LayoutEditor"/> returns, and lists the validator's problems. It also tells the canvas, the palette and the properties pane
/// which suite tests and sections the template's scope can name (<see cref="ILayoutHost"/>). It holds no Avalonia type.
/// </summary>
public sealed partial class TemplateDraftViewModel : ViewModelBase, ILayoutHost
{
    private readonly ContentImageStore _images = new("ReportTemplates/images");
    private readonly ResolvedSuite? _suite;
    private ReportLayout _layout;
    private string? _selectedBlockId;

    /// <summary>
    /// Makes the timer a draft autosaves on. The desktop app sets it at start-up to a dispatcher-backed timer; null (the default)
    /// means no autosave, so tests never wait.
    /// </summary>
    public static Func<IDraftTimer?>? TimerFactory { get; set; }

    /// <summary>Opens the draft (or, read-only, a published or retired template version) of a template.</summary>
    /// <param name="versionId">The template version's id.</param>
    public TemplateDraftViewModel(int versionId)
    {
        var version = ReportTemplateManager.GetVersion(versionId) ?? throw new ArgumentException("There is no such template version.", nameof(versionId));
        var template = ReportTemplateManager.GetTemplate(version.TemplateId);
        VersionId = versionId;
        TemplateId = version.TemplateId;
        TemplateName = template?.Name ?? "Template";
        Scope = template?.Scope ?? "Any";
        IsDraft = version.State == SuiteStates.Draft;
        var read = LayoutJson.Read(version.Layout);
        if (read.Layout is null)
            LoadError = "This template version could not be read: " + string.Join("; ", read.Errors.Take(3).Select(e => $"{e.Path}: {e.Message}"));
        var working = read.Layout ?? new ReportLayout();
        _layout = Clone(working);
        Core = new DraftEditorViewModel<ReportLayout>(working, LayoutJson.Canonical, Restore,
            l => Attempt(() => ReportTemplateManager.SaveDraft(VersionId, l), "The draft could not be saved."), null, TimerFactory?.Invoke());
        Core.PropertyChanged += OnCoreChanged;
        Core.Restored += OnCoreRestored;
        _suite = ResolveSuite(Scope);
        TestChoices = _suite is null
            ? Array.Empty<TestChoice>()
            : _suite.Tests.Select(t => new TestChoice(t.Test.Id, t.Test.Name)).ToList();
        SectionChoices = _suite is null
            ? Array.Empty<string>()
            : _suite.Tests.Select(t => t.Test.Section).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Revalidate();
    }

    /// <summary>The template version being edited.</summary>
    public int VersionId { get; }

    /// <summary>The test report template it belongs to.</summary>
    public int TemplateId { get; }

    /// <summary>The template's name.</summary>
    public string TemplateName { get; }

    /// <summary>The template's scope: "Any" or a modality.</summary>
    public string Scope { get; }

    /// <summary>The latest published suite of the scope's modality, resolved for no make; null for scope Any or when there is none.</summary>
    internal ResolvedSuite? Suite => _suite;

    /// <summary>True when the opened template version is a draft (a published or retired one is shown read-only).</summary>
    public bool IsDraft { get; }

    /// <summary>Why the stored layout could not be read, or empty. A template version that could not be read cannot be edited.</summary>
    public string LoadError { get; } = string.Empty;

    /// <summary>The draft editing core: the working copy, the unsaved-changes flag, Undo and Redo, and the autosave.</summary>
    public DraftEditorViewModel<ReportLayout> Core { get; }

    /// <summary>The layout being edited: a new object after every applied edit, Undo and Redo, never changed in place.</summary>
    public ReportLayout Layout => _layout;

    /// <summary>The id of the selected block, or null when nothing is selected.</summary>
    public string? SelectedBlockId
    {
        get => _selectedBlockId;
        set => SetProperty(ref _selectedBlockId, value);
    }

    /// <summary>True when the draft can be edited: it is a draft that could be read, and the user is an administrator.</summary>
    public bool CanEdit => IsDraft && LoadError.Length == 0 && IsAdministrator;

    private static bool IsAdministrator => GlobalConfig.currentUser is not { IsAdministrator: false };

    /// <summary>The suite tests the template's scope can name: those of its published suite; empty for scope Any or when the suite is not set up.</summary>
    public IReadOnlyList<TestChoice> TestChoices { get; }

    /// <summary>The suite sections the template's scope can name; empty for scope Any or when the suite is not set up.</summary>
    public IReadOnlyList<string> SectionChoices { get; }

    /// <summary>The current problems of the layout, errors first. R603 for a test or section the suite lacks is a warning here.</summary>
    public BulkObservableCollection<TemplateProblem> Problems { get; } = new();

    /// <summary>True when at least one problem is an error (publishing would be refused).</summary>
    public bool HasErrors => Problems.Any(p => p.Severity == ProblemSeverity.Error);

    /// <summary>True when the draft has edits not yet saved.</summary>
    public bool IsDirty => Core.IsDirty;

    /// <summary>Shown when saving failed; empty otherwise.</summary>
    public string SaveError => Core.SaveError;

    /// <summary>True when there is an edit to undo and the draft can be edited.</summary>
    public bool CanUndo => CanEdit && Core.CanUndo;

    /// <summary>True when there is an undone edit to redo and the draft can be edited.</summary>
    public bool CanRedo => CanEdit && Core.CanRedo;

    /// <summary>The published suite of a modality scope, resolved for no make and model; null for scope Any or when there is none.</summary>
    public static ResolvedSuite? ResolveSuite(string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope) || string.Equals(scope, "Any", StringComparison.OrdinalIgnoreCase) || ReportKinds.IsKind(scope)) return null;
        try
        {
            var suite = SuiteManager.GetSuiteByModality(scope);
            var version = suite is null ? null : SuiteManager.GetLatestPublished(suite.Id);
            return version is null ? null : SuiteResolver.Resolve(SuiteDefinition.FromJson(version.Definition), null, null);
        }
        catch (System.Data.Common.DbException e)
        {
            LogService.Warn("The suite of a report template's scope could not be resolved", e);
            return null;
        }
        catch (System.Text.Json.JsonException e)
        {
            LogService.Warn("The suite of a report template's scope could not be resolved", e);
            return null;
        }
        catch (InvalidOperationException e)
        {
            LogService.Warn("The suite of a report template's scope could not be resolved", e);
            return null;
        }
        catch (ArgumentException e)
        {
            LogService.Warn("The suite of a report template's scope could not be resolved", e);
            return null;
        }
    }

    /// <summary>
    /// Applies the result of a <see cref="LayoutEditor"/> call to the draft: false (nothing changes)
    /// when the edit carries a problem or the draft cannot be edited; otherwise the layout is replaced, Undo and autosave see it,
    /// the problems are checked again and a block the edit inserted or moved is selected. Each edit is its own Undo step.
    /// </summary>
    /// <param name="edit">The edit to apply.</param>
    public bool Apply(LayoutEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (edit.Problem is not null || !CanEdit) return false;
        var next = edit.Layout;
        // The working copy gets its own copy, so what the canvas holds is never the object the editor keeps.
        var copy = Clone(next);
        var working = Core.Working;
        working.Page = copy.Page;
        working.Styles = copy.Styles;
        working.Header = copy.Header;
        working.Body = copy.Body;
        working.Footer = copy.Footer;
        _layout = next;
        Core.Edited();
        if (edit.BlockId is { } id) SelectedBlockId = id;
        else if (SelectedBlockId is { } selected && !HasBlock(next, selected)) SelectedBlockId = null;
        Revalidate();
        OnPropertyChanged(nameof(Layout));
        return true;
    }

    /// <summary>Undo: goes back to the layout before the last edit.</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => Core.Undo();

    /// <summary>Redo: reapplies the layout that Undo left.</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => Core.Redo();

    /// <summary>Saves the draft when it has unsaved edits (save on leave); true when it is saved afterwards, false when the save was refused (<see cref="SaveError"/> says why).</summary>
    public bool Flush() => Core.Flush();

    /// <summary>Stops the autosave timer; the page calls it when it closes the draft.</summary>
    public void Stop() => Core.Stop();

    private void OnCoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DraftEditorViewModel<ReportLayout>.IsDirty):
                OnPropertyChanged(nameof(IsDirty));
                break;
            case nameof(DraftEditorViewModel<ReportLayout>.SaveError):
                OnPropertyChanged(nameof(SaveError));
                break;
            case nameof(DraftEditorViewModel<ReportLayout>.CanUndo):
                OnPropertyChanged(nameof(CanUndo));
                UndoCommand.NotifyCanExecuteChanged();
                break;
            case nameof(DraftEditorViewModel<ReportLayout>.CanRedo):
                OnPropertyChanged(nameof(CanRedo));
                RedoCommand.NotifyCanExecuteChanged();
                break;
        }
    }

    /// <summary>After Undo or Redo: takes the restored layout, drops a selection that no longer exists and checks the problems again.</summary>
    private void OnCoreRestored(object? sender, EventArgs e)
    {
        _layout = Clone(Core.Working);
        if (SelectedBlockId is { } selected && !HasBlock(_layout, selected)) SelectedBlockId = null;
        Revalidate();
        OnPropertyChanged(nameof(Layout));
    }

    private void Revalidate()
    {
        // The validator returns its findings as values and does not throw.
        var problems = TemplateValidator.Validate(_layout, Scope, _suite, new TemplateChecks(ImageExists: _images.Exists));
        Problems.ReplaceAll(problems.Where(p => p.Severity == ProblemSeverity.Error).Concat(problems.Where(p => p.Severity != ProblemSeverity.Error)));
        OnPropertyChanged(nameof(HasErrors));
    }

    private static ReportLayout Restore(string snapshot) => LayoutJson.Read(snapshot).Layout ?? new ReportLayout();

    private static ReportLayout Clone(ReportLayout layout) => Restore(LayoutJson.Canonical(layout));

    private static bool HasBlock(ReportLayout layout, string id) =>
        Contains(layout.Header, id) || Contains(layout.Body, id) || Contains(layout.Footer, id);

    private static bool Contains(IEnumerable<ReportBlock> blocks, string id) =>
        blocks.Any(b => b.Id == id || (b.Children?.Any(column => Contains(column, id)) ?? false));
}
