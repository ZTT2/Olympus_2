using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Publish dialog of a draft template version (spec sections 6 and 7.3): lists the errors (which block publishing) and the warnings, the
/// changes against the latest published template version of the same template, and takes the change note. Publishing goes through
/// <see cref="ReportTemplateManager.Publish"/>, which checks again, numbers the template version and records the audit entry. After a
/// successful publish the dialog stays open showing the number and offers Close; the page reloads when it closes with success.
/// </summary>
public sealed partial class PublishTemplateViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _draftId;
    private readonly ReportLayout? _layout;
    private readonly string _scope;

    /// <summary>Opens the dialog for a draft; the problems are checked the same way publishing checks them (plus warnings for the scope's suite).</summary>
    /// <param name="dialog">The dialog manager the dialog closes through.</param>
    /// <param name="draftVersionId">The draft template version's id; it must be saved before the dialog opens.</param>
    public PublishTemplateViewModel(DialogManager dialog, int draftVersionId)
    {
        _dialog = dialog;
        _draftId = draftVersionId;
        var draft = ReportTemplateManager.GetVersion(draftVersionId) ?? throw new ArgumentException("There is no such template version.", nameof(draftVersionId));
        var template = ReportTemplateManager.GetTemplate(draft.TemplateId);
        TemplateName = template?.Name ?? "Template";
        var scope = template?.Scope ?? "Any";

        var read = LayoutJson.Read(draft.Layout);
        var layout = read.Layout ?? new ReportLayout();
        _layout = read.Layout;
        _scope = scope;
        var errors = new List<string>();
        var warnings = new List<string>();
        if (read.Layout is null)
        {
            errors.AddRange(read.Errors.Select(e => $"{e.Code} {e.Path}: {e.Message}"));
            if (errors.Count == 0) errors.Add("R600 The layout could not be read.");
        }
        else
        {
            var suite = TemplateDraftViewModel.ResolveSuite(scope);
            var problems = TemplateValidator.Validate(layout, scope, suite, new TemplateChecks(ImageExists: new ContentImageStore("ReportTemplates/images").Exists));
            foreach (var p in problems)
            {
                if (p.Severity == ProblemSeverity.Error) errors.Add(p.Text);
                else warnings.Add(p.Text);
            }
        }
        Errors = errors;
        Warnings = warnings;

        var previous = ReportTemplateManager.GetVersions(draft.TemplateId)
            .Where(v => v.State == SuiteStates.Published && v.VersionNumber is not null)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefault();
        var previousLayout = previous is null ? new ReportLayout() : LayoutJson.Read(previous.Layout).Layout ?? new ReportLayout();
        Diff = new TemplateDiffViewModel(previous is null ? "Nothing" : $"Version {previous.VersionNumber}", previousLayout, "Draft", layout);
        WhereUsedText = WhereUsed(previous?.VersionNumber,
            previous is not null && TemplateListViewModel.ReleaseUse().TryGetValue(previous.Id, out var names) ? names : new List<string>());
    }

    /// <summary>
    /// Where it is used (RPT-09): the releases that use the version this draft follows, so publishing shows its reach. They keep that
    /// version until the new one is chosen for them on the Releases tab of Test Suites.
    /// </summary>
    public string WhereUsedText { get; }

    /// <summary>The "Where it is used" line for the published version a draft follows (null for a template's first version) and its releases.</summary>
    public static string WhereUsed(int? previousNumber, IReadOnlyList<string> releases) =>
        previousNumber is not { } number ? "This is the template's first version: no release uses it yet."
        : releases.Count == 0 ? $"No release uses version {number}."
        : $"Version {number} is used by {string.Join(", ", releases)}. Those releases keep version {number} until you choose the new version for them on the Releases tab of Test Suites.";

    /// <summary>The template's name.</summary>
    public string TemplateName { get; }

    /// <summary>The errors; any one of them blocks publishing.</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>The warnings; they do not block publishing.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The changes against the latest published template version (or against an empty template for the first one).</summary>
    public TemplateDiffViewModel Diff { get; }

    /// <summary>True when there is at least one error.</summary>
    public bool HasErrors => Errors.Count > 0;

    /// <summary>True when there is at least one warning.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>The change note recorded on the published template version.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPublish))]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand))]
    private string _changeNote = string.Empty;

    /// <summary>The refusal text when publishing failed.</summary>
    [ObservableProperty] private string? _errorMessage;

    /// <summary>True when there are no errors, a change note is typed and the draft is not published yet.</summary>
    public bool CanPublish => !HasPublished && !HasErrors && !string.IsNullOrWhiteSpace(ChangeNote);

    /// <summary>The version number the publish produced, or null while it hasn't happened.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ResultMessage))] private int? _publishedVersionNumber;

    /// <summary>True once the draft is published; the dialog then shows Close instead of Publish.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPublish))]
    [NotifyPropertyChangedFor(nameof(ResultMessage))]
    [NotifyPropertyChangedFor(nameof(PrimaryCommand))]
    [NotifyPropertyChangedFor(nameof(CancelText))]
    [NotifyCanExecuteChangedFor(nameof(PublishCommand))]
    private bool _hasPublished;

    /// <summary>What the footer's main button and Ctrl+S run: Publish, and nothing once the draft is published (the footer then offers Close only).</summary>
    public ICommand? PrimaryCommand => HasPublished ? null : PublishCommand;

    /// <summary>The footer's dismiss label: Cancel before the publish, Close after it.</summary>
    public string CancelText => HasPublished ? "Close" : "Cancel";

    /// <summary>What the publish did, such as "Published Standard 2 as version 2."; empty before it happens.</summary>
    public string ResultMessage => HasPublished ? $"Published {TemplateName} as version {PublishedVersionNumber}." : string.Empty;

    [RelayCommand(CanExecute = nameof(CanPublish))]
    private void Publish()
    {
        try
        {
            var result = ReportTemplateManager.Publish(_draftId, ChangeNote);
            if (!result.Published)
            {
                ErrorMessage = "The draft could not be published: " +
                               string.Join("; ", result.Problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Text));
                return;
            }
            PublishedVersionNumber = ReportTemplateManager.GetVersion(_draftId)?.VersionNumber;
            ErrorMessage = null;
            HasPublished = true;
        }
        catch (TemplateLifecycleException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (System.Data.Common.DbException ex)
        {
            LogService.Error("A template version could not be published", ex);
            ErrorMessage = UserMessages.For(ex, "The template version could not be published.");
        }
    }

    /// <summary>Cancel before publishing, or Close after it: closes the dialog; after a publish it closes with success so the page reloads.</summary>
    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = HasPublished });
}
