using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

/// <summary>
/// The Publish dialog of a draft suite version (spec section 5): lists the errors (which block publishing), the
/// warnings (each one acknowledged), the diff against the latest published version, and takes the change note.
/// </summary>
public sealed partial class PublishSuiteViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly SuiteManager _suites;
    private readonly int _draftId;

    /// <summary>Opens the dialog for a draft; the problems are checked the same way publishing checks them.</summary>
    public PublishSuiteViewModel(DialogManager dialog, int draftVersionId, SuiteManager? suites = null)
    {
        _dialog = dialog;
        _suites = suites ?? new SuiteManager();
        _draftId = draftVersionId;
        var draft = _suites.GetVersion(draftVersionId) ?? throw new ArgumentException("There is no such suite version.", nameof(draftVersionId));
        var definition = SuiteDefinition.FromJson(draft.Definition);
        var basedOn = _suites.GetVersion(draft.BasedOnVersionId) is { } b ? SuiteDefinition.FromJson(b.Definition) : null;
        var history = _suites.GetVersions(draft.SuiteId).Where(v => v.State != SuiteStates.Draft)
            .Select(v => SuiteDefinition.FromJson(v.Definition)).ToList();
        var previous = _suites.GetLatestPublished(draft.SuiteId);
        var previousDefinition = previous is null ? null : SuiteDefinition.FromJson(previous.Definition);
        var modality = _suites.GetSuites().FirstOrDefault(s => s.Id == draft.SuiteId)?.Modality;
        var problems = SuiteValidator.Validate(definition, basedOn, history, modality, previousDefinition);
        Errors = problems.Where(p => p.IsError).Select(p => $"{p.Code} {p.Scope}: {p.Message}").ToList();
        Warnings = problems.Where(p => p.Severity == ProblemSeverity.Warning).Select(p => new PublishWarningRow(p)).ToList();
        foreach (var w in Warnings) w.PropertyChanged += (_, _) => Refresh();
        Diff = new SuiteDiffViewModel(
            previous is null ? "Nothing" : $"Version {previous.VersionNumber}",
            previous is null ? new SuiteDefinition() : SuiteDefinition.FromJson(previous.Definition),
            "Draft", definition);
    }

    /// <summary>The errors; any one of them blocks publishing.</summary>
    public IReadOnlyList<string> Errors { get; }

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
    [NotifyCanExecuteChangedFor(nameof(PublishCommand))]
    private string _changeNote = string.Empty;

    /// <summary>The refusal text when publishing failed.</summary>
    [ObservableProperty] private string? _errorMessage;

    /// <summary>True when there are no errors, every warning is acknowledged and a change note is typed.</summary>
    public bool CanPublish => !HasErrors && Warnings.All(w => w.IsAcknowledged) && !string.IsNullOrWhiteSpace(ChangeNote);

    /// <summary>The version number the publish produced, or null while it hasn't happened.</summary>
    public int? PublishedVersionNumber { get; private set; }

    private void Refresh()
    {
        OnPropertyChanged(nameof(CanPublish));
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
            _dialog.Close(this, new CloseDialogOptions { Success = true });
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

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
