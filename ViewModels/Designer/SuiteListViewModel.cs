using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One suite version in the version list: its label, state and note.</summary>
public sealed class SuiteVersionRow
{
    /// <summary>Wraps a suite version.</summary>
    public SuiteVersionRow(SuiteVersion version) => Version = version;

    /// <summary>The stored suite version.</summary>
    public SuiteVersion Version { get; }

    /// <summary>"Version 3" or "Draft".</summary>
    public string Label => Version.VersionNumber is { } n ? $"Version {n}" : "Draft";

    /// <summary>Draft, Published or Retired.</summary>
    public string State => Version.State;

    /// <summary>The change note, or the source for a draft.</summary>
    public string Note => Version.ChangeNote ?? Version.Source ?? "";
}

/// <summary>
/// The Suites tab's suite list and version list: New Draft From..., Delete Draft, Retire, Export, Import and Compare.
/// File and confirmation dialogs are supplied by the view as delegates, so this class holds no control.
/// </summary>
public partial class SuiteListViewModel : ViewModelBase
{
    private readonly SuiteManager _manager;

    /// <summary>Creates the list over a suite manager and loads it.</summary>
    public SuiteListViewModel(SuiteManager manager)
    {
        _manager = manager;
        Reload();
    }

    /// <summary>Every test suite, by modality.</summary>
    public ObservableCollection<TestSuite> Suites { get; } = new();

    /// <summary>The selected test suite's suite versions, newest first.</summary>
    public ObservableCollection<SuiteVersionRow> Versions { get; } = new();

    /// <summary>The selected test suite.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSuite))] private TestSuite? _selectedSuite;

    /// <summary>The selected suite version.</summary>
    [ObservableProperty] private SuiteVersionRow? _selectedVersion;

    /// <summary>The suite version picked as the other side of a comparison.</summary>
    [ObservableProperty] private SuiteVersionRow? _compareWith;

    /// <summary>The open diff dialog's content, or null.</summary>
    [ObservableProperty] private SuiteDiffViewModel? _diff;

    /// <summary>The last message from an action, or empty.</summary>
    [ObservableProperty] private string _message = "";

    /// <summary>Asks for a path to save an export to, given a suggested file name; null when cancelled. Set by the view.</summary>
    public Func<string, Task<string?>>? PickSavePath { get; set; }

    /// <summary>Asks for a file to import; null when cancelled. Set by the view.</summary>
    public Func<Task<string?>>? PickOpenPath { get; set; }

    /// <summary>Asks a yes/no question (the text is the argument); false when declined or not set. Set by the view.</summary>
    public Func<string, Task<bool>>? Confirm { get; set; }

    /// <summary>True when a test suite is selected.</summary>
    public bool HasSuite => SelectedSuite is not null;

    /// <summary>True when the selected suite version is a draft.</summary>
    public bool CanDeleteDraft => SelectedVersion?.State == SuiteStates.Draft;

    /// <summary>True when the selected suite version is published.</summary>
    public bool CanRetire => SelectedVersion?.State == SuiteStates.Published;

    /// <summary>True when the selected suite version can be the source of a new draft (published or retired).</summary>
    public bool CanNewDraftFrom => SelectedVersion is not null && SelectedVersion.State != SuiteStates.Draft;

    /// <summary>True when a suite version is selected, so it can be exported.</summary>
    public bool CanExport => SelectedVersion is not null;

    /// <summary>True when two different suite versions are picked.</summary>
    public bool CanCompare => SelectedVersion is not null && CompareWith is not null && SelectedVersion.Version.Id != CompareWith.Version.Id;

    /// <summary>True when a diff is open.</summary>
    public bool HasDiff => Diff is not null;

    /// <summary>Reloads the lists, keeping the selected suite and suite version where they still exist.</summary>
    public void Reload()
    {
        var keepSuite = SelectedSuite?.Id;
        var keepVersion = SelectedVersion?.Version.Id;
        Suites.Clear();
        foreach (var s in _manager.GetSuites()) Suites.Add(s);
        SelectedSuite = Suites.FirstOrDefault(s => s.Id == keepSuite) ?? Suites.FirstOrDefault();
        LoadVersions();
        SelectedVersion = Versions.FirstOrDefault(v => v.Version.Id == keepVersion) ?? Versions.FirstOrDefault();
    }

    partial void OnSelectedSuiteChanged(TestSuite? value)
    {
        LoadVersions();
        SelectedVersion = Versions.FirstOrDefault();
        CompareWith = null;
    }

    partial void OnSelectedVersionChanged(SuiteVersionRow? value) => RaiseFlags();

    partial void OnCompareWithChanged(SuiteVersionRow? value) => RaiseFlags();

    partial void OnDiffChanged(SuiteDiffViewModel? value) => OnPropertyChanged(nameof(HasDiff));

    private void RaiseFlags()
    {
        OnPropertyChanged(nameof(CanDeleteDraft));
        OnPropertyChanged(nameof(CanRetire));
        OnPropertyChanged(nameof(CanNewDraftFrom));
        OnPropertyChanged(nameof(CanExport));
        OnPropertyChanged(nameof(CanCompare));
    }

    private void LoadVersions()
    {
        Versions.Clear();
        if (SelectedSuite is null) return;
        foreach (var v in _manager.GetVersions(SelectedSuite.Id)) Versions.Add(new SuiteVersionRow(v));
    }

    private async Task<bool> AskAsync(string text) => Confirm is not null && await Confirm(text);

    /// <summary>New Draft From...: copies the selected published or retired suite version into the suite's draft (asks before replacing an existing draft).</summary>
    [RelayCommand]
    public async Task NewDraftFromAsync()
    {
        if (SelectedSuite is null || SelectedVersion is null || SelectedVersion.State == SuiteStates.Draft) return;
        var row = SelectedVersion;
        var suiteId = SelectedSuite.Id;
        var existing = _manager.GetDraft(suiteId);
        if (existing is not null)
        {
            if (!await AskAsync("This test suite already has a draft. Delete it and start a new draft from " + row.Label + "?")) return;
            if (!Try("Test Suites", () => _manager.DeleteDraft(existing.Id))) return;
        }
        if (Try("Test Suites", () => _manager.CreateDraft(suiteId, row.Version.Id)))
        {
            Message = $"Draft started from {row.Label}.";
            Reload();
        }
    }

    /// <summary>Delete Draft: deletes the selected draft suite version after confirmation.</summary>
    [RelayCommand]
    public async Task DeleteDraftAsync()
    {
        if (SelectedVersion is null || SelectedVersion.State != SuiteStates.Draft) return;
        var row = SelectedVersion;
        if (!await AskAsync("Delete this draft? It cannot be recovered.")) return;
        if (Try("Test Suites", () => _manager.DeleteDraft(row.Version.Id)))
        {
            Message = "Draft deleted.";
            Reload();
        }
    }

    /// <summary>Retire: retires the selected published suite version after confirmation (refused while a published release includes it).</summary>
    [RelayCommand]
    public async Task RetireAsync()
    {
        if (SelectedVersion is null || SelectedVersion.State != SuiteStates.Published) return;
        var row = SelectedVersion;
        if (!await AskAsync($"Retire {row.Label}? It stays readable for test sessions already on it but is never offered for new releases, and cannot be un-retired.")) return;
        if (Try("Test Suites", () => _manager.Retire(row.Version.Id)))
        {
            Message = $"{row.Label} retired.";
            Reload();
        }
    }

    /// <summary>Export: writes the selected suite version to a file chosen by the user.</summary>
    [RelayCommand]
    public async Task ExportAsync()
    {
        if (SelectedSuite is null || SelectedVersion is null || PickSavePath is null) return;
        var row = SelectedVersion;
        byte[] bytes = Array.Empty<byte>();
        var isZip = false;
        IReadOnlyList<string> missing = Array.Empty<string>();
        var error = await AttemptAsync(() => Task.Run(() => { bytes = _manager.ExportVersionFile(row.Version.Id, out isZip, out missing); }));
        if (error is not null) { NotifyUser("Test Suites", error, success: false); return; }
        var name = $"{SelectedSuite.Modality} {SelectedSuite.Name} {row.Label}{(isZip ? ".olympus-suite.zip" : ".olympus-suite.json")}".Replace(' ', '-');
        var path = await PickSavePath(name);
        if (string.IsNullOrWhiteSpace(path)) return;
        error = await AttemptAsync(async () => await File.WriteAllBytesAsync(path, bytes));
        if (error is not null) NotifyUser("Test Suites", error, success: false);
        else Message = "Exported to " + Path.GetFileName(path) + "." +
            (missing.Count > 0 ? $" {missing.Count} step picture(s) are missing from the Assets folder and are not in the file." : string.Empty);
    }

    /// <summary>Import: reads a file and makes it the suite's draft (asks before replacing an existing draft; an unreadable file lists its problems and nothing is imported).</summary>
    [RelayCommand]
    public async Task ImportAsync()
    {
        if (PickOpenPath is null) return;
        var path = await PickOpenPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        byte[] fileBytes;
        try
        {
            fileBytes = await File.ReadAllBytesAsync(path);
        }
        catch (IOException e)
        {
            Message = "The file could not be opened: " + e.Message;
            return;
        }
        var file = SuiteJson.ReadFile(fileBytes);
        var read = file.Result;
        if (!read.Ok)
        {
            Message = "Nothing was imported. " + string.Join(" ", read.Errors.Take(3).Select(e => $"{e.Path}: {e.Message}"));
            return;
        }
        var suite = _manager.GetSuiteByModality(read.Modality);
        var replace = false;
        if (suite is not null && _manager.GetDraft(suite.Id) is not null)
        {
            if (!await AskAsync("This test suite already has a draft. Replace it with the imported file?")) return;
            replace = true;
        }
        // Pictures are stored before the draft that names them is saved, so a saved draft never names a file that was not written.
        var pictureWarnings = new List<string>();
        if (SuiteJson.ImagesOf(read.Definition!).Count > 0)
        {
            var stored = new ImageImportResult(Array.Empty<string>(), Array.Empty<string>());
            if (!Try("Test Suites", () => stored = _manager.StoreImportedImages(read.Definition!, file.Images))) return;
            if (!stored.Ok)
            {
                Message = "Nothing was imported. " + string.Join(" ", stored.Errors.Take(3));
                return;
            }
            pictureWarnings.AddRange(stored.Warnings);
        }
        if (Try("Test Suites", () => _manager.ImportDraft(read, "Imported from " + Path.GetFileName(path), replace)))
        {
            Message = "Imported as a draft." + (pictureWarnings.Count > 0 ? " " + string.Join(" ", pictureWarnings.Take(3)) : string.Empty);
            Reload();
        }
    }

    /// <summary>Compare: opens the diff dialog for the picked suite version against the selected one.</summary>
    [RelayCommand]
    public void Compare()
    {
        if (!CanCompare) return;
        var a = CompareWith!;
        var b = SelectedVersion!;
        SuiteDiffViewModel? created = null;
        if (Try("Test Suites", () => created = new SuiteDiffViewModel(a.Label, SuiteDefinition.FromJson(a.Version.Definition),
                b.Label, SuiteDefinition.FromJson(b.Version.Definition))))
            Diff = created;
    }

    /// <summary>Closes the diff dialog.</summary>
    [RelayCommand]
    public void CloseDiff() => Diff = null;
}
