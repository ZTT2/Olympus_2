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
/// A file the patient-detail scan held back (B3.29): what was found, the name it will be attached under, and the person's choice.
/// Nothing of it is stored or synced until they choose: Attach Redacted Copy (a new file; offered only when the copy checked clean),
/// Attach Original, or Don't Attach. The row stays until the attach worked.
/// </summary>
public sealed partial class HeldAttachmentRow : ObservableObject
{
    private readonly AttachmentPrivacyCheck _owner;

    internal HeldAttachmentRow(AttachmentPrivacyCheck owner, string path, PatientDetailScanResult result, RedactedCopy? copy, int recordId)
    {
        _owner = owner;
        RecordId = recordId;
        Path = path;
        Result = result;
        Copy = copy;
        _newName = result.NameHasIdentifier ? PatientDetailScan.NeutralName(result.FileName) : result.FileName;
    }

    /// <summary>The file on this computer (never read into the database until a choice is made).</summary>
    public string Path { get; }

    /// <summary>The record the file was being attached to when it was held.</summary>
    public int RecordId { get; }

    public PatientDetailScanResult Result { get; }

    /// <summary>The redacted copy, made when the file was held; null when Olympus can't make one.</summary>
    internal RedactedCopy? Copy { get; }

    public string FileName => Result.FileName;

    /// <summary>The name the file (or its copy) is attached under: "attachment.pdf" when the original name holds a patient detail.</summary>
    [ObservableProperty] private string _newName;

    /// <summary>"Patient name and MRN (page 1)".</summary>
    public string Summary => Result.Summary;

    /// <summary>The scan's own note ("Only the first 60 of 80 pages were checked."), when the summary lists findings.</summary>
    public string? Note => Result.Findings.Count > 0 ? Result.Note : null;

    public bool HasNote => Note is not null;

    /// <summary>Why the copy is not offered ("Some patient details could not be removed from the copy.").</summary>
    public string? CopyWarning => Copy?.Warning;

    public bool HasCopyWarning => CopyWarning is not null;

    /// <summary>Attach Redacted Copy (or Attach Renamed) shows: a copy was made and checked clean.</summary>
    public bool CanAttachCopy => Copy is { Warning: null };

    /// <summary>"Attach Redacted Copy", or "Attach Renamed" when only the name held a detail (the content is the original's).</summary>
    public string CopyText => Result.ContentHasIdentifier ? "Attach Redacted Copy" : "Attach Renamed";

    /// <summary>Open Copy shows for a redacted copy (also one with a warning, to look at it); a renamed file is the original.</summary>
    public bool CanOpenCopy => Result.ContentHasIdentifier && Copy is { Data.Length: > 0 };

    [ObservableProperty] private bool _isBusy;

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
/// The patient-detail scan in front of an "attach these files" path (B3.29, shared block 97). <see cref="ScreenAsync"/> scans each file
/// on this computer; clean files and files it can't read go on to be attached as before, files with patient details (in the file or its
/// name) are held in <see cref="Held"/> until the person chooses. Pictures are checked by Claude only when an administrator turned that
/// on (<see cref="ClaudeClient.ChecksAttachedPictures"/>). Never changes or drops a file by itself. The owner calls <see cref="Clear"/>
/// when another record is shown: a scan still running for the old record then gives nothing.
/// </summary>
public sealed partial class AttachmentPrivacyCheck : ViewModelBase
{
    private readonly Func<IReadOnlyList<string>, int, Task<bool>> _attach;
    private int _generation;

    /// <param name="attach">
    /// The owner's ordinary "add these files" path, for a choice made on a held file, with the record it was held for; true when the files
    /// were added.
    /// </param>
    public AttachmentPrivacyCheck(Func<IReadOnlyList<string>, int, Task<bool>> attach) => _attach = attach;

    /// <summary>The Claude picture check (tests swap it); null uses <see cref="PatientDetailAssistant.CheckPictureAsync"/>.</summary>
    internal static Func<string, byte[], CancellationToken, Task<PatientDetailScanResult>>? PictureCheck { get; set; }

    /// <summary>Tests: true acts as if an administrator turned the Claude picture check on.</summary>
    internal static bool? PictureCheckOn { get; set; }

    public ObservableCollection<HeldAttachmentRow> Held { get; } = new();

    [ObservableProperty] private bool _hasHeld;

    /// <summary>Files that were not (fully) checked ("scan.pdf: Not checked for patient details: …"), or why a choice failed.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNote))]
    private string? _note;

    public bool HasNote => !string.IsNullOrEmpty(Note);

    /// <summary>"Patient details found in 2 files. Nothing is attached until you choose."</summary>
    public string Lead => Held.Count == 1
        ? "Patient details found. This file is not attached (and not synced) until you choose."
        : $"Patient details found in {Held.Count} files. They are not attached (and not synced) until you choose.";

    /// <summary>
    /// Scans <paramref name="paths"/> and returns the ones to attach now; the others wait in <see cref="Held"/>. A file over the size limit
    /// or one that can't be read goes straight on (the attach path says why it refuses it). Empty when <see cref="Clear"/> ran meanwhile.
    /// </summary>
    public async Task<IReadOnlyList<string>> ScreenAsync(IReadOnlyList<string> paths, int recordId)
    {
        var generation = _generation;
        var pass = new List<string>();
        var held = new List<HeldAttachmentRow>();
        var notes = new List<string>();
        var pictures = PictureCheckOn ?? ClaudeClient.ChecksAttachedPictures;
        foreach (var path in paths)
        {
            var screening = await AttachmentScreen.FileAsync(path, pictures, PictureCheck);
            if (screening.Note is { } note) notes.Add(note);
            if (screening.PassStraight) pass.Add(path);
            else held.Add(new HeldAttachmentRow(this, path, screening.Result!, screening.Copy, recordId));
        }

        if (generation != _generation) return [];   // another record is shown now
        foreach (var row in held) Held.Add(row);
        Note = notes.Count > 0 ? string.Join("\n", notes) : null;
        Changed();
        return pass;
    }

    /// <summary>The name typed for a held file, made safe and given the original's extension.</summary>
    internal static string CleanName(string? typed, string original)
    {
        var ext = System.IO.Path.GetExtension(original);
        var name = ExportNaming.CleanPart(typed, MaxNameLength);
        if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name = name[..^ext.Length];
        // room for " (redacted)" and the type within the longest name
        var stem = name.Length > MaxNameLength - RedactedSuffix.Length - ext.Length ? name[..(MaxNameLength - RedactedSuffix.Length - ext.Length)].TrimEnd(' ', '.') : name;
        return stem.Length == 0 ? PatientDetailScan.NeutralName(original) : stem + ext;
    }

    private const int MaxNameLength = 120;
    private const string RedactedSuffix = " (redacted)";

    /// <summary>Carries out the choice for a held file: attaches the copy or the original (under its new name), or drops it from the list.</summary>
    internal async Task ChooseAsync(HeldAttachmentRow row, AttachmentChoice choice)
    {
        if (row.IsBusy) return;
        row.IsBusy = true;
        try
        {
            if (choice == AttachmentChoice.None)
            {
                Remove(row);
                return;
            }

            var name = CleanName(row.NewName, row.FileName);
            if (choice == AttachmentChoice.Redacted && (row.Copy is not { Warning: null } || PatientDetailScan.NameFindings(name, row.Result.HeaderPatientName, row.Result.HeaderPatientId).Count > 0))
            {
                if (row.Copy is { Warning: null }) Note = $"The name {name} still holds a patient detail. Give the copy another name.";
                return;
            }

            string? path = null;
            if (await AttemptAsync(async () => path = choice == AttachmentChoice.Redacted
                        ? PastedImage.WriteNamed(row.Result.ContentHasIdentifier ? PatientDetailRedaction.NameFor(name) : name, row.Copy!.Data)
                        : name == row.FileName ? row.Path : PastedImage.WriteNamed(name, await File.ReadAllBytesAsync(row.Path)),
                    "Olympus could not attach the file. It is still listed here.") is { } error)
            {
                Note = error;
                return;
            }

            if (path is not null && await _attach([path], row.RecordId)) Remove(row);
        }
        finally
        {
            row.IsBusy = false;
        }
    }

    private void Remove(HeldAttachmentRow row)
    {
        Held.Remove(row);
        Changed();
    }

    internal async Task OpenCopyAsync(HeldAttachmentRow row)
    {
        if (row.Copy is not { Data.Length: > 0 } copy) return;
        string? path = null;
        OpenFileResult opened = OpenFileResult.Opened;
        if (await AttemptAsync(async () =>
            {
                path = PastedImage.WriteNamed(PatientDetailRedaction.NameFor(CleanName(row.NewName, row.FileName)), copy.Data);
                opened = await LauncherService.OpenFileAsync(null, path);
            }, "Olympus could not open the copy.") is { } error)
            Note = error;
        else if (opened is not OpenFileResult.Opened)
            Note = $"The copy is saved in {System.IO.Path.GetDirectoryName(path)}.";
    }

    /// <summary>Forgets the held files (another record was chosen): none of them was attached, and a scan still running gives nothing.</summary>
    public void Clear()
    {
        _generation++;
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
