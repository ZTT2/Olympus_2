using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;
using Olympus_2.Services.Privacy;

namespace Olympus_2.ViewModels;

/// <summary>
/// A file the patient-detail scan held back (B3.29): what was found, and the person's choice. Nothing of it is stored or synced until
/// they choose: Attach Redacted Copy (a new file; the original is not attached), Attach Original, or Don't Attach.
/// </summary>
public sealed partial class HeldAttachmentRow : ObservableObject
{
    private readonly AttachmentPrivacyCheck _owner;
    private string? _copyPath;

    internal HeldAttachmentRow(AttachmentPrivacyCheck owner, string path, PatientDetailScanResult result)
    {
        _owner = owner;
        Path = path;
        Result = result;
    }

    /// <summary>The file on this computer (never read into the database until a choice is made).</summary>
    public string Path { get; }

    public PatientDetailScanResult Result { get; }

    public string FileName => Result.FileName;

    /// <summary>"Patient name and MRN (page 1)".</summary>
    public string Summary => Result.Summary;

    /// <summary>The scan's own note ("Claude saw these in the picture…"), when the summary lists findings.</summary>
    public string? Note => Result.Findings.Count > 0 ? Result.Note : null;

    public bool HasNote => Note is not null;

    public bool CanRedact => Result.CanRedact;

    [ObservableProperty] private bool _isBusy;

    /// <summary>The redacted copy, written once to a temporary folder.</summary>
    internal async Task<string> CopyPathAsync()
    {
        if (_copyPath is not null && File.Exists(_copyPath)) return _copyPath;
        var name = PatientDetailRedaction.NameFor(FileName);
        var bytes = await Task.Run(() => PatientDetailRedaction.Redact(FileName, File.ReadAllBytes(Path)));
        return _copyPath = PastedImage.WriteNamed(name, bytes);
    }

    [RelayCommand]
    private Task AttachCopy() => _owner.ChooseAsync(this, AttachmentChoice.Redacted);

    [RelayCommand]
    private Task AttachOriginal() => _owner.ChooseAsync(this, AttachmentChoice.Original);

    [RelayCommand]
    private Task Leave() => _owner.ChooseAsync(this, AttachmentChoice.None);

    /// <summary>Opens the redacted copy in the computer's own viewer, to look before attaching it.</summary>
    [RelayCommand]
    private Task OpenCopy() => _owner.OpenCopyAsync(this);
}

/// <summary>What the person chose for a held file.</summary>
public enum AttachmentChoice
{
    None,
    Original,
    Redacted
}

/// <summary>
/// The patient-detail scan in front of an "attach these files" path (B3.29, shared block: any record's files). <see cref="ScreenAsync"/>
/// scans each file on this computer; clean files and files it can't read go on to be attached as before, files with patient details are
/// held in <see cref="Held"/> until the person chooses. Pictures are checked by Claude only when an administrator turned that on
/// (<see cref="ClaudeClient.ChecksAttachedPictures"/>). Never changes or drops a file by itself.
/// </summary>
public sealed partial class AttachmentPrivacyCheck : ViewModelBase
{
    private readonly Func<IReadOnlyList<string>, Task> _attach;

    /// <param name="attach">The owner's ordinary "add these files" path, for a choice made on a held file.</param>
    public AttachmentPrivacyCheck(Func<IReadOnlyList<string>, Task> attach) => _attach = attach;

    /// <summary>The Claude picture check (tests swap it); null uses <see cref="PatientDetailAssistant.CheckPictureAsync"/>.</summary>
    internal static Func<string, byte[], CancellationToken, Task<PatientDetailScanResult>>? PictureCheck { get; set; }

    /// <summary>Tests: true acts as if an administrator turned the Claude picture check on.</summary>
    internal static bool? PictureCheckOn { get; set; }

    public ObservableCollection<HeldAttachmentRow> Held { get; } = new();

    [ObservableProperty] private bool _hasHeld;

    /// <summary>Files that could not be checked ("Not checked for patient details: a scanned PDF…"), or why a choice failed.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? _note;

    public bool HasNote => !string.IsNullOrEmpty(Note);

    /// <summary>"Patient details found in 2 files. Nothing is attached until you choose."</summary>
    public string Lead => Held.Count == 1
        ? "Patient details found. This file is not attached (and not synced) until you choose."
        : $"Patient details found in {Held.Count} files. They are not attached (and not synced) until you choose.";

    /// <summary>Scans <paramref name="paths"/> and returns the ones to attach now; the others wait in <see cref="Held"/>.</summary>
    public async Task<IReadOnlyList<string>> ScreenAsync(IReadOnlyList<string> paths)
    {
        var pass = new List<string>();
        var notes = new List<string>();
        var pictures = PictureCheckOn ?? ClaudeClient.ChecksAttachedPictures;
        foreach (var path in paths)
        {
            var name = System.IO.Path.GetFileName(path);
            PatientDetailScanResult result;
            try
            {
                var data = await Task.Run(() => File.ReadAllBytes(path));
                result = await Task.Run(() => PatientDetailScan.Scan(name, data));
                if (result.Outcome == PatientDetailOutcome.NotRead && pictures && PatientDetailScan.IsPicture(name))
                    result = await CheckPictureAsync(name, data);
            }
            catch (IOException)
            {
                pass.Add(path);   // the attach path reports a file it can't read
                continue;
            }

            if (result.Outcome == PatientDetailOutcome.Found) Held.Add(new HeldAttachmentRow(this, path, result));
            else
            {
                pass.Add(path);
                if (result.Outcome == PatientDetailOutcome.NotRead && result.Note is { } note && !PatientDetailScan.IsPicture(name)) notes.Add($"{name}: {note}");
            }
        }

        Note = notes.Count > 0 ? string.Join("\n", notes) : null;
        Changed();
        return pass;
    }

    private static async Task<PatientDetailScanResult> CheckPictureAsync(string name, byte[] data)
    {
        try
        {
            return PictureCheck is { } check
                ? await check(name, data, CancellationToken.None)
                : await PatientDetailAssistant.CheckPictureAsync(name, data);
        }
        catch (Exception e) when (e is ClaudeApiException or TaskCanceledException or ArgumentException or InvalidOperationException)
        {
            LogService.Warn($"Attachment check: Claude could not check a picture ({e.GetType().Name}).");
            return new PatientDetailScanResult(name, PatientDetailOutcome.NotRead, [], false);
        }
    }

    /// <summary>Carries out the choice for a held file: attaches the copy or the original, or drops it from the list.</summary>
    internal async Task ChooseAsync(HeldAttachmentRow row, AttachmentChoice choice)
    {
        if (row.IsBusy) return;
        row.IsBusy = true;
        try
        {
            string? path = null;
            if (choice == AttachmentChoice.Redacted)
            {
                if (await AttemptAsync(async () => path = await row.CopyPathAsync(), "Olympus could not make the redacted copy. The file is not attached.") is { } error)
                {
                    Note = error;
                    return;
                }
            }
            else if (choice == AttachmentChoice.Original) path = row.Path;

            Held.Remove(row);
            Changed();
            if (path is not null) await _attach([path]);
        }
        finally
        {
            row.IsBusy = false;
        }
    }

    internal async Task OpenCopyAsync(HeldAttachmentRow row)
    {
        string? path = null;
        if (await AttemptAsync(async () => path = await row.CopyPathAsync(), "Olympus could not make the redacted copy.") is { } error)
        {
            Note = error;
            return;
        }

        if (path is not null && await LauncherService.OpenFileAsync(null, path) is not OpenFileResult.Opened)
            Note = $"The copy is saved in {System.IO.Path.GetDirectoryName(path)}.";
    }

    /// <summary>Forgets the held files (another record was chosen): none of them was attached.</summary>
    public void Clear()
    {
        Held.Clear();
        Note = null;
        Changed();
    }

    private void Changed()
    {
        HasHeld = Held.Count > 0;
        OnPropertyChanged(nameof(Lead));
    }
}
