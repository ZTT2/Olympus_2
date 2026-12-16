using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Sync Conflicts card of Multi-user Sync (OLY-19 §8.5, §8.6; 3b W5), in Administration and in a physicist's Settings: every
/// kind (lost; rejected, still linked among them; could not be read; kept; kept, restored; kept, then deleted; too large), a
/// physicist's own and an administrator's all (<see cref="SyncConflictList"/>). <i>Keep</i> dismisses any of them; <i>Use This
/// Version</i> sends a lost change again (<see cref="SyncConflictActions.UseThisVersion"/>, after a yes); <i>Rename</i> renames a
/// site or unit held back as a duplicate; <i>Save Photo</i> saves a photo that a signature kept off its test to a file. Holds no reference to its page (D52): values and delegates come in.
/// </summary>
public sealed partial class SyncConflictsViewModel : ViewModelBase
{
    private const string Title = "Sync conflicts";
    private readonly Action<string, string, bool> _notify;
    private readonly Func<User?> _user;
    private readonly Func<string> _connectionString;
    private readonly Func<string> _assetsRoot;
    private readonly Func<Action<string, string, string, Action>> _confirm;

    /// <param name="confirm">The page's confirmation (title, message, action label, what to do on yes), read when needed.</param>
    public SyncConflictsViewModel(Action<string, string, bool> notify, Func<User?> user, Func<string> connectionString, Func<string> assetsRoot,
        Func<Action<string, string, string, Action>> confirm)
    {
        _notify = notify;
        _user = user;
        _connectionString = connectionString;
        _assetsRoot = assetsRoot;
        _confirm = confirm;
    }

    public ObservableCollection<SyncConflictRow> Rows { get; } = new();

    [ObservableProperty] private bool _hasRows;

    /// <summary>What the card says above the list (whose conflicts, or that there are none).</summary>
    [ObservableProperty] private string _intro = string.Empty;

    /// <summary>Reads the conflicts again: when the card loads, after each run and after each action here.</summary>
    public void Load()
    {
        var user = _user();
        var isAdmin = user?.IsAdministrator == true;
        Rows.Clear();
        foreach (var entry in SyncConflictList.For(_connectionString(), user?.Username, isAdmin))
            Rows.Add(new SyncConflictRow(entry, TimeZoneInfo.Local, showAccount: isAdmin));
        HasRows = Rows.Count > 0;
        Intro = (HasRows, isAdmin) switch
        {
            (false, _) => "No sync conflicts. A change another computer saved first, or one the sync service refused, shows here.",
            (true, true) => "Changes on this computer, by every account, that lost to another computer's or that the sync service refused.",
            _ => "Your changes on this computer that lost to another computer's or that the sync service refused."
        };
    }

    private void Changed()
    {
        Load();
        AppSync.NotifyStatusChanged();
    }

    /// <summary><i>Keep</i>: the conflict leaves the list; the record stays as it is here.</summary>
    [RelayCommand]
    private void Keep(SyncConflictRow? row)
    {
        if (row is null) return;
        if (!SyncConflictList.Dismiss(_connectionString(), row.Entry.Uid))
            _notify(Title, "The conflict could not be removed from the list.", false);
        Changed();
    }

    /// <summary>Test seam: the save dialog (title, file name, type, bytes); the path, or null when the user cancelled.</summary>
    internal Func<string, string, FilePickerFileType, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } =
        (title, name, type, bytes) => ExportService.SaveAsync(null, title, name, type, bytes);

    /// <summary><i>Save Photo…</i>: the photo that a signed test did not take goes to a file, and then the conflict leaves the list.</summary>
    [RelayCommand]
    private async Task SavePhoto(SyncConflictRow? row)
    {
        if (row is not { CanSaveFile: true }) return;
        string? saved = null;
        var problem = await AttemptAsync(async () =>
        {
            if (SyncConflictActions.FileOf(_connectionString(), row.Entry) is not { } file) throw new InvalidOperationException("The photo is no longer on this computer.");
            var type = new FilePickerFileType("Photo or file") { Patterns = ["*" + Path.GetExtension(file.Name)] };
            saved = await SaveFile("Save Photo", file.Name, type, () => Task.FromResult(file.Data));
        }, "The photo could not be saved.");
        if (problem is not null) _notify(Title, problem, false);
        if (saved is null || problem is not null) return;   // cancelled: it stays on the list
        _notify(Title, $"Saved as {Path.GetFileName(saved)}.", true);
        Keep(row);
    }

    /// <summary><i>Use This Version</i>: after a yes, this computer's version is put back and sent as the newest change.</summary>
    [RelayCommand]
    private void UseThisVersion(SyncConflictRow? row)
    {
        if (row is not { CanUseThisVersion: true }) return;
        _confirm()("Use your version?",
            row.UseThisVersionQuestion, "Use This Version", () =>
            {
                if (SyncConflictActions.UseThisVersion(_connectionString(), _assetsRoot(), row.Entry, _user()?.Username) is { } problem)
                    _notify(Title, problem, false);
                else
                    _notify(Title, $"{row.Title} is back to your version; it is sent at the next sync.", true);
                Changed();
            });
    }

    /// <summary><i>Rename</i>: the duplicate site or unit gets the name typed in its row; the edit sends it again.</summary>
    [RelayCommand]
    private void Rename(SyncConflictRow? row)
    {
        if (row is not { CanRename: true }) return;
        if (SyncConflictActions.Rename(_connectionString(), row.Entry, row.NewName) is { } problem)
        {
            _notify(Title, problem, false);
            return;
        }

        _notify(Title, $"Renamed to {row.NewName.Trim()}; it is sent at the next sync.", true);
        Changed();
    }
}

/// <summary>One sync conflict, in the Sync Conflicts card and the status indicator's flyout.</summary>
public sealed partial class SyncConflictRow : ObservableObject
{
    public SyncConflictRow(SyncConflictEntry entry, TimeZoneInfo zone, bool showAccount)
    {
        Entry = entry;
        var (name, changed) = SyncConflictList.Summary(entry);
        Title = name is null ? RecordKind(entry.TableName) : $"{RecordKind(entry.TableName)} {name}";
        ChangedFields = changed.Count == 0 ? string.Empty : "Different here: " + string.Join(", ", changed);
        var when = TimeZoneInfo.ConvertTime(entry.CreatedAt, zone).ToString("g", CultureInfo.CurrentCulture);
        When = showAccount && entry.Account is { Length: > 0 } account ? $"{when} · {account}" : when;
        _newName = name ?? string.Empty;
    }

    public SyncConflictEntry Entry { get; }

    /// <summary>"Unit SN-1", "Site North Clinic", "Test session".</summary>
    public string Title { get; }

    /// <summary>"Lost", "Rejected", "Kept, restored" (glossary: Sync conflict).</summary>
    public string KindLabel => Entry.Kind switch
    {
        ChangeStatus.Lost => "Lost",
        ChangeStatus.Rejected when Entry.Reason == ChangeReason.StillLinked => "Rejected, still linked",
        ChangeStatus.Rejected when Entry.Reason == ChangeReason.Duplicate => "Duplicate",
        ChangeStatus.Rejected => "Rejected",
        "invalid" => "Could not be read",
        "kept" => "Kept",
        "kept, restored" => "Kept, restored",
        "kept, then deleted" => "Kept, then deleted",
        "too large" => "Too large",
        var other => other
    };

    /// <summary>What happened, in a sentence.</summary>
    public string Explanation => Entry.Kind switch
    {
        ChangeStatus.Lost when Entry.Reason == PassedRows.LeftOutReason =>
            "Not sent: rows you added to a list of this record, which another account's sync had left incomplete here. Use This Version sends them.",
        ChangeStatus.Lost => "Another computer saved a later change, so its version is the one kept everywhere.",
        ChangeStatus.Rejected when MergeRefusals.Explanation(Entry) is { } merge => merge,
        ChangeStatus.Rejected when SiteGroupRefusals.Explanation(Entry) is { } place => place,
        ChangeStatus.Rejected => Entry.Reason switch
        {
            ChangeReason.Duplicate when FinalState == MoneyDocuments.Void && SyncConflictList.RowOf(Entry.ServerPayload) is { } kept && MoneyDocuments.StateOf(kept) == MoneyDocuments.Issued =>
                "Not voided: another invoice bills the visits of the invoice that this credit note corrects. The credit note is issued again on this computer. To void it, void the other invoice first.",
            ChangeReason.Duplicate or ChangeReason.NumberTooHigh when FinalState == MoneyDocuments.Void =>
                "The sync service refused the number of this document. The document is void and stays on this computer only. There is nothing to correct: choose Keep to take this line off the list.",
            ChangeReason.Duplicate or ChangeReason.NumberTooHigh when FinalState is not null =>
                "The sync service refused the number of this quote. The quote has its answer and stays on this computer only. Make a new quote with the same lines, issue it and record the answer there. If you record it as accepted, its tasks are made again: delete the first ones.",
            ChangeReason.Duplicate when MoneyDocuments.Covers(Entry.TableName) =>
                "Another document on the sync service has this number, or bills the same visit. On the Agreements page, take it back to a draft and correct it; it gets a new number when you issue it.",
            ChangeReason.NumberTooHigh =>
                "Its number is far above the last one on the sync service. On the Agreements page, take it back to a draft; it gets a new number when you issue it.",
            ChangeReason.Duplicate when CanRename => "Another record on the sync service already has this name. Rename this one to send it.",
            ChangeReason.Duplicate => "Another record on the sync service already has this name. Rename it where it is edited, then sync.",
            ChangeReason.StillLinked => "Not deleted: another record still points to it.",
            ChangeReason.ImportUsed => "Not undone: something uses its tests (a signed test, a follow-up, a retest, an image, a sent report, a file or a comment). The whole import is back.",
            ChangeReason.SignedConflict when Entry.TableName == "RecordAttachments" =>
                "Not filed: another computer signed the test first. The photo is only on this computer: save it to a file, or keep it here.",
            ChangeReason.SignedConflict => "It was signed on another computer, so this change was not taken.",
            ChangeReason.AmendmentConflict => "It was amended on another computer first, so this change was not taken.",
            ChangeReason.SignedDelete => "Not deleted: it holds a signed record.",
            ChangeReason.StaleDelete => "Not deleted: another computer added to it since.",
            ChangeReason.AppendOnly => "A published version can't be changed.",
            ChangeReason.Forbidden => "This account may not change it.",
            ChangeReason.UpgradeRequired => "It needs a newer Olympus on this computer to sync. After the update, open it and save it again to send it.",
            ChangeReason.SeedConflict => "Every computer makes this built-in record for itself; this change was not taken.",
            { Length: > 0 } reason => "The sync service refused it: " + reason + ".",
            _ => "The sync service refused it."
        },
        "invalid" => "A change from the sync service could not be read here and was skipped.",
        "kept" => "Deleted on another computer, but kept here because a record under it has a change still to send.",
        "kept, restored" => "Kept here, and sending its change put it back for everyone.",
        "kept, then deleted" => "Kept here until its change was sent, then deleted as the other computer asked.",
        _ => Entry.Reason ?? string.Empty
    };

    /// <summary>The state of a refused quote or invoice that can not go back to a draft any more (void, accepted, declined, withdrawn), else null.</summary>
    private string? FinalState => MoneyDocuments.Covers(Entry.TableName) && SyncConflictList.RowOf(Entry.LocalPayload) is { } row
        && MoneyDocuments.StateOf(row) is { } state and not (MoneyDocuments.Issued or MoneyDocuments.Draft) ? state : null;

    /// <summary>"Different here: Notes, Room" for a lost change, else empty.</summary>
    public string ChangedFields { get; }

    public bool HasChangedFields => ChangedFields.Length > 0;

    /// <summary>When it happened (and, for an administrator, whose change it was).</summary>
    public string When { get; }

    public bool CanUseThisVersion => SyncConflictActions.CanUseThisVersion(Entry);

    /// <summary>What Use This Version asks first.</summary>
    public string UseThisVersionQuestion =>
        $"{Title} goes back to the version you saved here, and the next sync sends it to every computer as the newest change. The other computer's version is replaced." + SiteGroupRefusals.PlaceStays(Entry);

    public bool CanRename => SyncConflictActions.CanRename(Entry);

    public bool CanSaveFile => SyncConflictActions.CanSaveFile(Entry);

    /// <summary>The sync status flyout's Open (SHL-06): a site or unit, while the shell can open the Site Workspace.</summary>
    public bool CanOpen => SyncConflictRecord.CanOpen(Entry) && Services.SiteWorkspaceNavigator.IsAvailable;

    /// <summary>The new site name or serial number typed for <i>Rename</i>.</summary>
    [ObservableProperty] private string _newName;

    public string NewNameLabel => Entry.TableName == "Sites" ? "New site name" : "New serial number";

    private static string RecordKind(string table) => table switch
    {
        "Sites" => "Site",
        "HealthSystems" => "Site group",
        SiteGroupImageRules.Table => "Picture of a site group",
        EngineerFixes.Table => "Service engineer's answer",
        "RecordAttachments" => "Photo or file",
        "Units" => "Unit",
        "TestSessions" => "Test session",
        "ShieldingDesigns" => "Shielding design",
        "ShieldingVerifications" => "Shielding verification",
        "Users" => "Account",
        "CalendarTasks" => "Task",
        "Resources" => "Resource",
        "TestSuites" => "Test suite",
        "ReportTemplates" => "Report template",
        _ => string.Concat(table.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString())).TrimEnd('s')
    };
}
