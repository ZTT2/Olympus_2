using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One warning in the publish dialog; the administrator ticks it to acknowledge it.</summary>
public sealed partial class PublishWarningRow : ObservableObject
{
    /// <summary>Creates the row for a warning problem.</summary>
    public PublishWarningRow(SuiteProblem problem) => Problem = problem;

    /// <summary>The warning.</summary>
    public SuiteProblem Problem { get; }

    /// <summary>The warning code, such as W502.</summary>
    public string Code => Problem.Code;

    /// <summary>The line shown next to the checkbox.</summary>
    public string Text => $"{Problem.Code} {Problem.Scope}: {Problem.Message}";

    /// <summary>True once the administrator has acknowledged this warning.</summary>
    [ObservableProperty] private bool _isAcknowledged;
}

/// <summary>One entry of the Add To Release list in the publish dialog: a draft release, or "Create next release".</summary>
public sealed class ReleaseChoice
{
    /// <summary>Creates an entry for a draft release.</summary>
    public ReleaseChoice(Release release)
    {
        Release = release;
        Display = release.Name;
    }

    private ReleaseChoice(string display)
    {
        Display = display;
    }

    /// <summary>The entry that makes the next draft release (the release itself is made when Add To Release is clicked).</summary>
    public static ReleaseChoice CreateNext(string name) => new($"Create next release ({name})");

    /// <summary>The draft release; null for the "Create next release" entry.</summary>
    public Release? Release { get; }

    /// <summary>The text shown in the list.</summary>
    public string Display { get; }

    /// <summary>True for the "Create next release" entry.</summary>
    public bool IsCreateNext => Release is null;

    /// <inheritdoc />
    public override string ToString() => Display;
}

/// <summary>One error of the Publish screen: the problem code (shown as a chip) and the rest of the text.</summary>
public sealed record PublishErrorRow(string Code, string Text);

/// <summary>
/// The Publish dialog of a draft suite version (spec section 5): lists the errors (which block publishing), the
/// warnings (each one acknowledged), the diff against the latest published version, and takes the change note. After a
/// successful publish the dialog stays open and offers Add To Release: put the new suite version into a draft release (or
/// a new one). Nothing is added to a release unless the administrator clicks Add To Release.
/// </summary>
public sealed partial class PublishSuiteViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly Action<bool>? _close;
    private readonly SuiteManager _suites;
    private readonly ReleaseManager _releases;
    private readonly int _draftId;
    private readonly string _modality;
    private readonly string _suiteName;
    private ReleaseChoice? _createNextChoice;

    /// <summary>Opens the dialog for a draft; the problems are checked the same way publishing checks them.</summary>
    public PublishSuiteViewModel(DialogManager dialog, int draftVersionId, SuiteManager? suites = null, ReleaseManager? releases = null)
        : this(null, dialog, draftVersionId, suites, releases)
    {
    }

    /// <summary>Opens the Publish screen's content for a draft; <paramref name="close"/> runs (with true after a publish) when Cancel or Close is clicked.</summary>
    public PublishSuiteViewModel(Action<bool> close, int draftVersionId, SuiteManager? suites = null, ReleaseManager? releases = null)
        : this(close, null, draftVersionId, suites, releases)
    {
    }

    private PublishSuiteViewModel(Action<bool>? close, DialogManager? dialog, int draftVersionId, SuiteManager? suites, ReleaseManager? releases)
    {
        _close = close;
        _dialog = dialog;
        _suites = suites ?? new SuiteManager();
        _releases = releases ?? new ReleaseManager();
        _draftId = draftVersionId;
        var draft = _suites.GetVersion(draftVersionId) ?? throw new ArgumentException("There is no such suite version.", nameof(draftVersionId));
        var definition = SuiteDefinition.FromJson(draft.Definition);
        var basedOn = _suites.GetVersion(draft.BasedOnVersionId) is { } b ? SuiteDefinition.FromJson(b.Definition) : null;
        var history = _suites.GetVersions(draft.SuiteId).Where(v => v.State != SuiteStates.Draft)
            .Select(v => SuiteDefinition.FromJson(v.Definition)).ToList();
        var previous = _suites.GetLatestPublished(draft.SuiteId);
        var previousDefinition = previous is null ? null : SuiteDefinition.FromJson(previous.Definition);
        var suite = _suites.GetSuites().FirstOrDefault(s => s.Id == draft.SuiteId);
        var modality = suite?.Modality;
        _modality = Modalities.Normalize(modality) ?? modality ?? string.Empty;
        _suiteName = string.IsNullOrWhiteSpace(suite?.Name) ? "Test suite" : suite.Name;
        var problems = SuiteValidator.Validate(definition, basedOn, history, modality, previousDefinition, SuiteManager.StepImageExists, forPublish: true);
        Errors = problems.Where(p => p.IsError).Select(p => $"{p.Code} {p.Scope}: {p.Message}").ToList();
        ErrorRows = problems.Where(p => p.IsError).Select(p => new PublishErrorRow(p.Code, $"{p.Scope}: {p.Message}")).ToList();
        Warnings = problems.Where(p => p.Severity == ProblemSeverity.Warning).Select(p => new PublishWarningRow(p)).ToList();
        NextVersionNumber = (_suites.GetVersions(draft.SuiteId).Max(v => v.VersionNumber) ?? 0) + 1;
        foreach (var w in Warnings) w.PropertyChanged += (_, _) => Refresh();
        Diff = new SuiteDiffViewModel(
            previous is null ? "Nothing" : $"Version {previous.VersionNumber}",
            previous is null ? new SuiteDefinition() : SuiteDefinition.FromJson(previous.Definition),
            "Draft", definition);
    }

    /// <summary>The errors; any one of them blocks publishing.</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>The errors with their code split off, for the Before You Publish section.</summary>
    public IReadOnlyList<PublishErrorRow> ErrorRows { get; }

    /// <summary>The version number the draft gets when published (the highest version number plus one).</summary>
    public int NextVersionNumber { get; }

    /// <summary>The screen title, "Publish Version N".</summary>
    public string Title => $"Publish Version {NextVersionNumber}";

    /// <summary>"1 error blocks publishing" or "3 errors block publishing".</summary>
    public string ErrorCountText => Errors.Count == 1 ? "1 error blocks publishing" : $"{Errors.Count} errors block publishing";

    /// <summary>What is still missing before Publish works; empty when nothing blocks it.</summary>
    public string BlockedHint
    {
        get
        {
            if (HasPublished) return string.Empty;
            var parts = new List<string>();
            if (HasErrors) parts.Add(Errors.Count == 1 ? "Fix 1 error" : $"Fix {Errors.Count} errors");
            var open = Warnings.Count(w => !w.IsAcknowledged);
            if (open > 0) parts.Add(open == 1 ? "acknowledge the warning" : $"acknowledge the {open} warnings");
            if (string.IsNullOrWhiteSpace(ChangeNote)) parts.Add("write a change note");
            if (parts.Count == 0) return string.Empty;
            var text = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
            return text + " to publish.";
        }
    }

    /// <summary>True while Publish is blocked and the footer hint is shown.</summary>
    public bool HasBlockedHint => BlockedHint.Length > 0;

    /// <summary>The warnings, each with an acknowledge checkbox.</summary>
    public IReadOnlyList<PublishWarningRow> Warnings { get; }

    /// <summary>The diff against the latest published version (or against an empty suite for the first one).</summary>
    public SuiteDiffViewModel Diff { get; }

    /// <summary>True when there is at least one error.</summary>
    public bool HasErrors => Errors.Count > 0;

    /// <summary>True when there is at least one warning.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>The change note recorded on the published version.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPublish))]
    [NotifyPropertyChangedFor(nameof(BlockedHint))]
    [NotifyPropertyChangedFor(nameof(HasBlockedHint))]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand))]
    private string _changeNote = string.Empty;

    /// <summary>The refusal text when publishing failed.</summary>
    [ObservableProperty] private string? _errorMessage;

    /// <summary>True when there are no errors, every warning is acknowledged, a change note is typed and the draft is not published yet.</summary>
    public bool CanPublish => !HasPublished && !HasErrors && Warnings.All(w => w.IsAcknowledged) && !string.IsNullOrWhiteSpace(ChangeNote);

    /// <summary>The version number the publish produced, or null while it hasn't happened.</summary>
    public int? PublishedVersionNumber { get; private set; }

    /// <summary>True once the draft is published; the dialog then shows Add To Release.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPublish))]
    [NotifyPropertyChangedFor(nameof(BlockedHint))]
    [NotifyPropertyChangedFor(nameof(HasBlockedHint))]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddToReleaseCommand))]
    private bool _hasPublished;

    private void Refresh()
    {
        OnPropertyChanged(nameof(CanPublish));
        OnPropertyChanged(nameof(BlockedHint));
        OnPropertyChanged(nameof(HasBlockedHint));
        PublishCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanPublish))]
    private void Publish()
    {
        try
        {
            var codes = Warnings.Select(w => w.Code).Distinct().ToList();
            var result = _suites.Publish(_draftId, ChangeNote, codes);
            if (!result.Published)
            {
                ErrorMessage = "The draft could not be published: " + string.Join("; ", result.Problems.Where(p => p.IsError).Select(p => p.Code));
                return;
            }
            PublishedVersionNumber = result.VersionNumber;
            ErrorMessage = null;
            LoadReleaseChoices();
            HasPublished = true;
        }
        catch (SuiteLifecycleException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>Cancel before publishing, or Close after it: closes the dialog; after a publish it closes with success so the page reloads.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (_close is { } close) close(HasPublished);
        else _dialog?.Close(this, new CloseDialogOptions { Success = HasPublished });
    }

    // ------------------------------------------------------------------ Add To Release

    /// <summary>The draft releases, then the "Create next release" entry; shown after a publish.</summary>
    public ObservableCollection<ReleaseChoice> AvailableDraftReleases { get; } = new();

    /// <summary>The entry chosen in the list; Add To Release needs one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CreateNextRelease))]
    [NotifyCanExecuteChangedFor(nameof(AddToReleaseCommand))]
    private ReleaseChoice? _selectedRelease;

    /// <summary>True when the "Create next release" entry is chosen; setting it true chooses that entry.</summary>
    public bool CreateNextRelease
    {
        get => SelectedRelease is { IsCreateNext: true };
        set
        {
            if (value) SelectedRelease = _createNextChoice;
            else if (CreateNextRelease) SelectedRelease = AvailableDraftReleases.FirstOrDefault(c => !c.IsCreateNext);
        }
    }

    /// <summary>What Add To Release did: the release the version went into, or why it could not; empty before the click.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasReleaseNotice))] private string _releaseNotice = string.Empty;

    /// <summary>True when <see cref="ReleaseNotice"/> has text.</summary>
    public bool HasReleaseNotice => ReleaseNotice.Length > 0;

    /// <summary>True once the version was added to a release; Add To Release is then done.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddToReleaseCommand))] private bool _isAddedToRelease;

    private void LoadReleaseChoices()
    {
        var keep = SelectedRelease?.Release?.Id;
        AvailableDraftReleases.Clear();
        List<Release> drafts;
        try { drafts = _releases.GetReleases().Where(r => r.State == SuiteStates.Draft).ToList(); }
        catch (Microsoft.Data.Sqlite.SqliteException) { drafts = new List<Release>(); }
        foreach (var release in drafts) AvailableDraftReleases.Add(new ReleaseChoice(release));
        _createNextChoice = ReleaseChoice.CreateNext(NextReleaseName());
        AvailableDraftReleases.Add(_createNextChoice);
        SelectedRelease = (keep is { } kept ? AvailableDraftReleases.FirstOrDefault(c => c.Release?.Id == kept) : null) ?? AvailableDraftReleases[0];
    }

    /// <summary>The name of the next release: "Release 3" when there are two releases, counting up until the name is free.</summary>
    private string NextReleaseName()
    {
        List<Release> all;
        try { all = _releases.GetReleases(); }
        catch (Microsoft.Data.Sqlite.SqliteException) { all = new List<Release>(); }
        var n = all.Count + 1;
        while (all.Any(r => string.Equals(r.Name, $"Release {n}", StringComparison.OrdinalIgnoreCase))) n++;
        return $"Release {n}";
    }

    private bool CanAddToRelease() => HasPublished && !IsAddedToRelease && SelectedRelease is not null;

    /// <summary>
    /// Add To Release: puts the version just published into the chosen draft release (replacing its item of the same modality, keeping its other
    /// items, notes and report template), or into a new draft release named like the next number (a copy of the practice default release when
    /// there is one). Nothing is added unless this is clicked.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddToRelease))]
    private void AddToRelease()
    {
        if (SelectedRelease is not { } choice) return;
        if (string.IsNullOrEmpty(_modality))
        {
            ReleaseNotice = "The suite could not be found, so its version cannot be added to a release.";
            return;
        }
        Release? created = null;
        try
        {
            var target = choice.IsCreateNext
                ? created = _releases.CreateDraftRelease(NextReleaseName(), null, _releases.DefaultRelease()?.Id)
                : choice.Release!;
            var existing = _releases.GetItems(target.Id);
            var items = existing.Where(i => !string.Equals(Modalities.Normalize(i.Modality), _modality, StringComparison.Ordinal)).ToList();
            items.Add(new ReleaseItem { ReleaseId = target.Id, Modality = _modality, SuiteVersionId = _draftId, TemplateVersionID = existing.FirstOrDefault(i => string.Equals(Modalities.Normalize(i.Modality), _modality, StringComparison.Ordinal))?.TemplateVersionID });
            _releases.SaveDraftRelease(target.Id, target.Name, target.Notes, target.ReportTemplate, items);
            IsAddedToRelease = true;
            ReleaseNotice = $"Added {_suiteName} version {PublishedVersionNumber} to the draft release '{target.Name}'.";
            LoadReleaseChoices();
            SelectedRelease = AvailableDraftReleases.FirstOrDefault(c => c.Release?.Id == target.Id) ?? SelectedRelease;
        }
        catch (SuiteLifecycleException ex)
        {
            ReleaseNotice = ex.Message;
            DiscardCreated(created);
        }
        catch (UnauthorizedAccessException ex)
        {
            ReleaseNotice = ex.Message;
            DiscardCreated(created);
        }
        catch (ArgumentException ex)
        {
            ReleaseNotice = ex.Message;
            DiscardCreated(created);
        }
    }

    /// <summary>Removes a draft release this click created when filling it failed, so a retry does not leave an empty one behind.</summary>
    private void DiscardCreated(Release? created)
    {
        if (created is null) return;
        try { _releases.DeleteDraftRelease(created.Id); }
        catch (SuiteLifecycleException) { /* Leave it: the notice already says what went wrong. */ }
        catch (UnauthorizedAccessException) { /* Same. */ }
    }
}
