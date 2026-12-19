using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>What Administration › Practice reads when it opens (ADM-09).</summary>
public sealed record AdminPracticeData(Dictionary<string, int> Intervals, Dictionary<string, int> UnitsOnStandardInterval,
    IReadOnlyDictionary<string, IReadOnlyList<double>> Levels, PeerReviewRule PeerReview)
{
    /// <summary>The reviewer rule "Who reviews" (D326): Self-approval, Peer review or Senior reviewers.</summary>
    public ReviewerRule Reviewers { get; init; }

    /// <summary>The sites' own notification levels (DOS.11), by site ID then exam type.</summary>
    public IReadOnlyDictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>> SiteLevels { get; init; } =
        new Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>>();

    /// <summary>The sites the site levels can be set for, by name.</summary>
    public IReadOnlyList<Sites> LevelSites { get; init; } = Array.Empty<Sites>();

    /// <summary>Publishing a suite needs a second administrator (SUI.13).</summary>
    public bool SuiteApproval { get; init; }
    public bool FetalPatientDetails { get; init; }

    /// <summary>The units, for a Detector and Tube Fields row per make (Q13), and the fields set so far.</summary>
    public IReadOnlyList<Units> Units { get; init; } = Array.Empty<Units>();
    public IReadOnlyDictionary<string, Olympus_2.Services.Dicom.MakePartTags> PartTags { get; init; } = Olympus_2.Services.Dicom.DevicePartTags.Parse(null);
}

/// <summary>What Administration › Maintenance reads when it opens (ADM-09).</summary>
public sealed record AdminMaintenanceData(string Size, IReadOnlyList<SystemCount> Counts)
{
    /// <summary>The health check's facts (ADM.13); null when they were not read.</summary>
    public HealthFacts? Health { get; init; }

    /// <summary>The recent errors from the log (ADM.14).</summary>
    public List<LogError> Errors { get; init; } = new();
}

/// <summary>
/// Administration's tabs grouped by job (ADM-01): Accounts, Practice, Backups and recovery, Security, Multi-user Sync and
/// Maintenance. Only the accounts are read when the page opens; every other tab is read the first time it is opened and kept
/// for the visit (ADM-09, <see cref="LazyTab{T}"/>). The page header's one Primary button follows the open tab (ADM-10).
/// </summary>
public partial class AdminViewModel
{
    public const int AccountsTab = 0, PracticeTab = 1, BackupsTab = 2, SecurityTab = 3, SyncTab = 4, MaintenanceTab = 5, PermissionsTab = 6;

    /// <summary>The page header's lead.</summary>
    public const string Lead = "Accounts, backups and the practice's settings. Only administrators see this page.";

    public LazyTab<AdminPracticeData> PracticeContent { get; private set; } = null!;
    public LazyTab<IReadOnlyList<BackupInfo>> BackupsContent { get; private set; } = null!;
    public LazyTab<int?> SecurityContent { get; private set; } = null!;
    public LazyTab<bool> SyncContent { get; private set; } = null!;
    public LazyTab<AdminMaintenanceData> MaintenanceContent { get; private set; } = null!;

    /// <summary>The tabs' contents by index (Accounts has none: it is read when the page opens).</summary>
    public LazyTabs Tabs { get; private set; } = null!;

    /// <summary>Administration › Security › Audit trail (ADM-05).</summary>
    public AdminAuditTrailViewModel AuditTrail { get; private set; } = null!;

    /// <summary>Administration › Security › Sign-in History (ADM.09).</summary>
    public AdminSignInHistoryViewModel SignInHistory { get; private set; } = null!;

    /// <summary>ADM.09: an account's ⋯ › Sign-in History opens the Security tab with that account's attempts.</summary>
    [RelayCommand]
    private async Task ShowSignInHistory(User? user)
    {
        if ((user ?? SelectedUser)?.Username is not { } username) return;
        await OpenTabAsync(SecurityTab);
        await SignInHistory.ShowAccountAsync(username);
    }

    private void CreateTabs()
    {
        PracticeContent = new LazyTab<AdminPracticeData>(Loading, "the practice settings", ReadPractice, ApplyPractice);
        BackupsContent = new LazyTab<IReadOnlyList<BackupInfo>>(Loading, "the backups", () => BackupService.GetBackups(), ApplyBackups);
        SecurityContent = new LazyTab<int?>(Loading, "the idle lock setting", IdleLock.ReadSetting, minutes =>
        {
            ApplyIdleLock(minutes);
            _ = AuditTrail.LoadAsync();
            SignInHistory.SetAccounts(Users.Select(u => u.Username));
            _ = SignInHistory.LoadAsync();
        });
        SyncContent = new LazyTab<bool>(Loading, "the sync settings", () => true, _ =>
        {
            MultiUserSync.Load();
            UpdateProtectionTiles();
        });
        MaintenanceContent = new LazyTab<AdminMaintenanceData>(Loading, "the database information", ReadMaintenance, data =>
        {
            DatabaseSize = data.Size;
            Counts = data.Counts;
            PracticesOnComputer.Load();
            ProblemReports.Load();
            if (data.Health is { } health) ApplyHealth(health, data.Errors);
        });
        Tabs = new LazyTabs(null, PracticeContent, BackupsContent, SecurityContent, SyncContent, MaintenanceContent);
        AuditTrail = new AdminAuditTrailViewModel(Loading, (title, message, success) => NotifyUser(title, message, success));
        SignInHistory = new AdminSignInHistoryViewModel(Loading);
    }

    /// <summary>The open tab (bound to the tab control): opening a tab reads it if it is due.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderPrimaryText), nameof(HeaderPrimaryIcon), nameof(HeaderPrimaryCommand), nameof(HeaderPrimaryKey),
        nameof(HeaderPrimaryTip))]
    private int _selectedTab = AccountsTab;

    partial void OnSelectedTabChanged(int value)
    {
        if (IsAuthorised) _ = Tabs.OpenAsync(value);
    }

    /// <summary>Opens a tab and waits for its content (tests, and the protection summary's Set Up…).</summary>
    internal Task OpenTabAsync(int tab)
    {
        SelectedTab = tab;
        return Tabs.OpenAsync(tab);
    }

    // The header's one Primary follows the tab: Add Account on Accounts, Back Up Now on Backups and recovery, none elsewhere.
    public string? HeaderPrimaryText => SelectedTab switch { AccountsTab => "Add Account", BackupsTab => "Back Up Now", _ => null };
    public LucideIconKind HeaderPrimaryIcon => SelectedTab == BackupsTab ? LucideIconKind.DatabaseBackup : LucideIconKind.Plus;
    public ICommand? HeaderPrimaryCommand => SelectedTab switch { AccountsTab => AddUserCommand, BackupsTab => BackupNowCommand, _ => null };
    public string? HeaderPrimaryKey => SelectedTab == AccountsTab ? "Create" : null;
    public string? HeaderPrimaryTip => SelectedTab == BackupsTab ? "Save a copy in the Backups folder now (kept until you delete it)" : null;

    /// <summary>The protection summary's Sync tile when this computer does not sync: opens the Multi-user Sync tab.</summary>
    [RelayCommand]
    private void OpenSyncTab() => SelectedTab = SyncTab;

    // ------------------------------------------------------------- reads (off the UI thread) and applies

    /// <summary>Detector and Tube Fields on the Practice tab (Q13).</summary>
    public DevicePartFieldsViewModel DevicePartFields { get; } = new();

    /// <summary>Benchmark Commons on the Practice tab (B3.34).</summary>
    public BenchmarkCommonsSettingsViewModel BenchmarkCommons { get; } = new();

    private static AdminPracticeData ReadPractice()
    {
        var units = SitesAndUnits.Read().Units;
        var onStandard = units.Where(u => !u.IsRetired && u.TestIntervalMonths is null && !string.IsNullOrEmpty(u.Modality))
            .GroupBy(u => u.Modality!).ToDictionary(g => g.Key, g => g.Count());
        return new AdminPracticeData(TestSchedule.GetIntervals(), onStandard, DoseNotificationLevels.GetAll(), TestReviews.ReadRule())
        {
            Reviewers = TestReviews.ReadReviewerRule(),
            Units = units,
            PartTags = Olympus_2.Services.Dicom.DevicePartTags.Load(),
            SuiteApproval = Olympus_2.Models.Testing.Suites.SuiteApprovals.IsRequired(),
            FetalPatientDetails = FetalDoseRequests.PatientDetailsOn,
            SiteLevels = DoseNotificationLevels.GetSiteLevels(),
            LevelSites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
        };
    }

    private void ApplyPractice(AdminPracticeData data)
    {
        Intervals.ReplaceAll(data.Intervals.OrderBy(i => Array.IndexOf(Modalities.All, i.Key))
            .Select(i => new ModalityIntervalRow(i.Key, i.Value, data.UnitsOnStandardInterval.GetValueOrDefault(i.Key), OnIntervalChanged)));
        RefreshIntervalPreset();
        NotificationLevels.ReplaceAll(DoseNotificationLevels.Quantities
            .Select(q => new NotificationLevelsRow(q, data.Levels.TryGetValue(q.ExamType, out var l) ? l : Array.Empty<double>(), SaveNotificationLevels)));
        ApplySiteLevels(data);
        ApplyPeerReview(data.PeerReview, data.Reviewers, data.SuiteApproval);
        ApplyFetalDose(data.FetalPatientDetails);
        DevicePartFields.Show(data.Units, data.PartTags);
        PracticeBrand.Load();
        PlanningSettings.Load();
        BenchmarkCommons.Load();
    }

    private AdminMaintenanceData ReadMaintenance()
    {
        var info = new FileInfo(DatabasePath);
        var size = info.Exists ? FormatSize(info.Length) : "Not created yet";
        var counts = new List<SystemCount>();
        foreach (var (label, table) in new[]
                 {
                     ("Sites", "Sites"), ("Units", "Units"), ("Shielding designs", "ShieldingDesigns"),
                     ("Reference models", "ReferenceUnitModels"), ("Resources", "Resources"), ("Test sessions", "TestSessions"),
                     ("User accounts", "Users")
                 })
            counts.Add(new SystemCount(label, CountRows(table)));
        var (facts, errors) = ReadHealth(checkIntegrityNow: false, _checkedThisVisit, _checkedIntegrity);
        return new AdminMaintenanceData(size, counts) { Health = facts, Errors = errors };
    }

    // "—" when the table isn't there yet or can't be counted right now (busy or damaged), so one table never hides the rest.
    private static string CountRows(string table) =>
        Db.TryCountRows(table, out var count) ? count.ToString("N0", CultureInfo.CurrentCulture) : "—";
}
