using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One version in a version list (a suite version or a template version): its label, state and note.</summary>
public interface IVersionRow
{
    /// <summary>The stored version's id, used to tell two versions apart.</summary>
    int VersionId { get; }

    /// <summary>"Version 3" or "Draft".</summary>
    string Label { get; }

    /// <summary>Draft, Published or Retired.</summary>
    string State { get; }

    /// <summary>The change note, or the source for a draft.</summary>
    string Note { get; }

    /// <summary>"Published 12 Mar 2026" or empty; rows without a date text show nothing.</summary>
    string DateText => string.Empty;
}

/// <summary>What an export hands back: the file's bytes, a suggested file name and a notice to show after saving (may be empty).</summary>
/// <param name="Bytes">The file's content.</param>
/// <param name="FileName">The suggested file name for the save dialog.</param>
/// <param name="Notice">A sentence appended to the "Exported to ..." message, or empty.</param>
public sealed record VersionExport(byte[] Bytes, string FileName, string Notice);

/// <summary>
/// The version list shared by the Test Suites page and the Report Templates page: the versions of the selected
/// suite or template with New Draft From..., Delete Draft, Retire, Export and Compare. What differs (loading the
/// versions, creating, deleting and retiring a draft, exporting, the diff content, the texts) is supplied by the
/// derived class through the abstract and virtual members. File and confirmation dialogs are delegates set by the
/// view, so this class holds no control. Not generic, so the pane can use it as its compiled-binding data type.
/// </summary>
public abstract partial class VersionListViewModel : ViewModelBase
{
    private IVersionRow? _selectedRow;
    private IVersionRow? _compareWithRow;
    private object? _diffContent;

    /// <summary>The selected suite's or template's versions, newest first. Filled by the derived class.</summary>
    public ObservableCollection<IVersionRow> Rows { get; } = new();

    /// <summary>The selected version.</summary>
    public IVersionRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (!SetProperty(ref _selectedRow, value)) return;
            RaiseFlags();
            OnSelectedRowReplaced(value);
        }
    }

    /// <summary>The version picked as the other side of a comparison.</summary>
    public IVersionRow? CompareWithRow
    {
        get => _compareWithRow;
        set
        {
            if (!SetProperty(ref _compareWithRow, value)) return;
            RaiseFlags();
            OnCompareWithRowReplaced(value);
        }
    }

    /// <summary>The open diff's content (a view model the pane has a template for), or null.</summary>
    public object? DiffContent
    {
        get => _diffContent;
        set
        {
            if (!SetProperty(ref _diffContent, value)) return;
            OnPropertyChanged(nameof(HasDiff));
            OnDiffContentReplaced(value);
        }
    }

    /// <summary>The last message from an action, or empty.</summary>
    [ObservableProperty] private string _message = "";

    /// <summary>The name of the suite the versions belong to, shown in the screen header; empty when there is none (report templates).</summary>
    [ObservableProperty] private string? _subjectName;

    /// <summary>Back To Suite List: set only where the pane sits on a page with a back step; null hides the button.</summary>
    [ObservableProperty] private ICommand? _backCommand;

    /// <summary>The pane's title: "Suite Versions" on the Test Suites page.</summary>
    public abstract string VersionsTitle { get; }

    /// <summary>The title of the toasts shown when an action fails ("Test Suites").</summary>
    protected abstract string ActionTitle { get; }

    /// <summary>True when a test suite (or template) is selected, so its versions are shown and can be acted on.</summary>
    protected abstract bool HasOwner { get; }

    /// <summary>Asks for a path to save an export to, given a suggested file name; null when cancelled. Set by the view.</summary>
    public Func<string, Task<string?>>? PickSavePath { get; set; }

    /// <summary>Asks for a file to import; null when cancelled. Set by the view.</summary>
    public Func<Task<string?>>? PickOpenPath { get; set; }

    /// <summary>Asks a confirmation question (arguments: the text, then the label of the confirm button, which names the action); false when declined or not set. Set by the view.</summary>
    public Func<string, string, Task<bool>>? Confirm { get; set; }

    /// <summary>True when the selected version is a draft.</summary>
    public bool CanDeleteDraft => !IsStale && SelectedRow?.State == SuiteStates.Draft;

    /// <summary>True when the selected version is published.</summary>
    public bool CanRetire => !IsStale && SelectedRow?.State == SuiteStates.Published;

    /// <summary>True when the selected version can be the source of a new draft (published or retired).</summary>
    public bool CanNewDraftFrom => !IsStale && SelectedRow is not null && SelectedRow.State != SuiteStates.Draft;

    /// <summary>True when a version is selected, so it can be exported.</summary>
    public virtual bool CanExport => !IsStale && SelectedRow is not null;

    /// <summary>True when two different versions are picked.</summary>
    public bool CanCompare => !IsStale && SelectedRow is not null && CompareWithRow is not null && SelectedRow.VersionId != CompareWithRow.VersionId;

    /// <summary>True when a diff is open.</summary>
    public bool HasDiff => DiffContent is not null;

    /// <summary>True while what the lists show may be out of date (a load failed): the version commands are off. The base class is never stale.</summary>
    protected virtual bool IsStale => false;

    /// <summary>Reloads the lists, keeping the selection where it still exists.</summary>
    public abstract void Reload();

    /// <summary>True when the selected suite or template already has a draft.</summary>
    protected abstract bool OwnerHasDraft();

    /// <summary>
    /// Creates the draft from the given published or retired version; with <paramref name="replaceExisting"/> the existing draft
    /// is deleted in the same transaction, so a failure keeps it.
    /// </summary>
    protected abstract void CreateDraftFrom(IVersionRow row, bool replaceExisting);

    /// <summary>Deletes the given draft version.</summary>
    protected abstract void DeleteDraftVersion(IVersionRow row);

    /// <summary>Retires the given published version.</summary>
    protected abstract void RetireVersion(IVersionRow row);

    /// <summary>Builds the export file of the given version; runs on a thread-pool thread.</summary>
    protected abstract VersionExport BuildExport(IVersionRow row);

    /// <summary>Builds the diff content of two versions (the view model shown in the diff area).</summary>
    protected abstract object BuildDiff(IVersionRow older, IVersionRow newer);

    /// <summary>The question asked before an existing draft is replaced by a new one made from <paramref name="row"/>.</summary>
    protected virtual string ReplaceDraftQuestion(IVersionRow row) =>
        "There is already a draft. Delete it and start a new draft from " + row.Label + "?";

    /// <summary>The question asked before <paramref name="row"/> is retired.</summary>
    protected virtual string RetireQuestion(IVersionRow row) =>
        $"Retire {row.Label}? It stays readable but is never offered for new releases, and cannot be un-retired.";

    /// <summary>Called after the selected version changed and the Can... flags were raised; derived classes mirror it into their typed property.</summary>
    protected virtual void OnSelectedRowReplaced(IVersionRow? value) { }

    /// <summary>Called after the compare-with version changed and the Can... flags were raised.</summary>
    protected virtual void OnCompareWithRowReplaced(IVersionRow? value) { }

    /// <summary>Called after the diff content changed.</summary>
    protected virtual void OnDiffContentReplaced(object? value) { }

    /// <summary>Raises the change notice of every Can... flag.</summary>
    protected void RaiseFlags()
    {
        OnPropertyChanged(nameof(CanDeleteDraft));
        OnPropertyChanged(nameof(CanRetire));
        OnPropertyChanged(nameof(CanNewDraftFrom));
        OnPropertyChanged(nameof(CanExport));
        OnPropertyChanged(nameof(CanPrintBook));
        OnPropertyChanged(nameof(CanCompare));
    }

    /// <summary>
    /// Also shows a failure in <see cref="Message"/>. The designer screens have no toast host, so without this a failed
    /// action would show nothing at all.
    /// </summary>
    protected override void NotifyUser(string title, string message, bool success = true)
    {
        if (!success) Message = message;
        base.NotifyUser(title, message, success);
    }

    /// <summary>Asks <see cref="Confirm"/>; false when declined or not set.</summary>
    protected async Task<bool> AskAsync(string text, string confirmLabel) => Confirm is not null && await Confirm(text, confirmLabel);

    /// <summary>New Draft From...: copies the selected published or retired version into the draft (asks before replacing an existing draft).</summary>
    [RelayCommand]
    public async Task NewDraftFromAsync()
    {
        if (IsStale || !HasOwner || SelectedRow is not { } row || row.State == SuiteStates.Draft) return;
        var replaceExisting = OwnerHasDraft();
        if (replaceExisting && !await AskAsync(ReplaceDraftQuestion(row), "Replace Draft")) return;
        if (Try(ActionTitle, () => CreateDraftFrom(row, replaceExisting),
                failure: "The new draft could not be started, and nothing was changed. Try again in a moment."))
        {
            Message = $"Draft started from {row.Label}.";
            Reload();
        }
    }

    /// <summary>Delete Draft: deletes the selected draft version after confirmation.</summary>
    [RelayCommand]
    public async Task DeleteDraftAsync()
    {
        if (IsStale || SelectedRow is not { } row || row.State != SuiteStates.Draft) return;
        if (!await AskAsync("Delete this draft? It cannot be recovered.", "Delete Draft")) return;
        if (Try(ActionTitle, () => DeleteDraftVersion(row),
                failure: "The draft could not be deleted. It is still there. Try again in a moment."))
        {
            Message = "Draft deleted.";
            Reload();
        }
    }

    /// <summary>Retire: retires the selected published version after confirmation.</summary>
    [RelayCommand]
    public async Task RetireAsync()
    {
        if (IsStale || SelectedRow is not { } row || row.State != SuiteStates.Published) return;
        if (!await AskAsync(RetireQuestion(row), "Retire")) return;
        if (Try(ActionTitle, () => RetireVersion(row),
                failure: "The version could not be retired. It is still published. Try again in a moment."))
        {
            Message = $"{row.Label} retired.";
            Reload();
        }
    }

    /// <summary>Export: writes the selected version to a file chosen by the user.</summary>
    [RelayCommand]
    public async Task ExportAsync()
    {
        if (!HasOwner || !CanExport || SelectedRow is not { } row) return;
        await BuildAndSaveAsync(() => BuildExport(row), "The export file could not be built. Try again in a moment.");
    }

    /// <summary>True when the selected version can be printed as a procedure book (Test Suites only: a published or retired version).</summary>
    public virtual bool CanPrintBook => false;

    /// <summary>True on a list that offers Print Procedure Book.</summary>
    public virtual bool HasPrintBook => false;

    /// <summary>Builds the procedure book PDF of the given version; runs on a thread-pool thread (SUI.17).</summary>
    protected virtual VersionExport BuildBook(IVersionRow row) => throw new NotSupportedException();

    /// <summary>Print Procedure Book (SUI.17): the selected version as a formatted PDF, saved where the user chooses.</summary>
    [RelayCommand]
    public async Task PrintBookAsync()
    {
        if (!HasOwner || !CanPrintBook || SelectedRow is not { } row) return;
        await BuildAndSaveAsync(() => BuildBook(row), "The procedure book could not be made. Try again in a moment.");
    }

    /// <summary>Builds a file on the pool, asks where to save it and writes it; the outcome goes to <see cref="Message"/> or a notice.</summary>
    private async Task BuildAndSaveAsync(Func<VersionExport> build, string buildFailed)
    {
        if (PickSavePath is null) return;
        VersionExport? export = null;
        var error = await AttemptAsync(() => Task.Run(() => { export = build(); }), buildFailed);
        if (error is not null || export is null)
        {
            if (error is not null) NotifyUser(ActionTitle, error, success: false);
            return;
        }
        var path = await PickSavePath(export.FileName);
        if (string.IsNullOrWhiteSpace(path)) return;
        var bytes = export.Bytes;
        const string saveFailed = "The file could not be saved. Check that you can write to that folder, then try again.";
        try
        {
            await File.WriteAllBytesAsync(path, bytes);
            error = null;
        }
        catch (SystemException e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error($"{GetType().Name}: {saveFailed}", e);
            error = saveFailed;
        }
        if (error is not null) NotifyUser(ActionTitle, error, success: false);
        else Message = "Exported to " + Path.GetFileName(path) + "." + export.Notice;
    }

    /// <summary>Compare: opens the diff for the picked version against the selected one.</summary>
    [RelayCommand]
    public void Compare()
    {
        if (!CanCompare) return;
        var a = CompareWithRow!;
        var b = SelectedRow!;
        object? created = null;
        if (Try(ActionTitle, () => created = BuildDiff(a, b),
                failure: "The two versions could not be compared. Try again, or pick other versions."))
            DiffContent = created;
    }

    /// <summary>Closes the diff.</summary>
    [RelayCommand]
    public void CloseDiff() => DiffContent = null;
}
