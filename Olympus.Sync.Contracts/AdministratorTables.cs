using System.Collections.Frozen;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The practice settings only an administrator may change (D297): the tables whose every save on the desktop calls
/// <c>ClientAccess.EnsureAdministrator</c> (or an administrator check of its own), and the one synced setting key with the
/// same rule. The sync service refuses a change or delete of these from any other account (<c>forbidden</c>), so a changed
/// client build can't do through sync what the desktop refuses. Taking a locked record back to an unlocked state
/// (<see cref="Unlocks"/>, an Approved shielding design back to Draft) is administrator-only too. A table added to the
/// desktop's administrator-only saves goes in this list.
/// </summary>
public static class AdministratorTables
{
    /// <summary>Whole record tables (their aggregate children go with them).</summary>
    public static FrozenSet<string> Tables { get; } = new[]
    {
        "PublicHolidays", "TeamSkills", "StateFormMaps", "BadgeReaders", "PracticeBrand", "DoseNotificationLevels", "DoseSiteNotificationLevels", "TestSuites", "TestSuiteVersions", "Releases", "ReportTemplates",
        "ReportTemplateVersions", "ReportSnippets", "TestLibrary", "TaskBoards", "TaskBoardColumns", "TaskBoardRules", "PracticeNotices", "RegulatoryRequirements", "OnCallRota", "RetentionRules", "LegalHolds"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// <c>AppSettings</c> keys only an administrator sets (the practice default release; peer review before signing, D306; the reviewer rule, D326; the
    /// practice's answer time for messages, D309; the calendar app registration, BRD.19; second-admin suite approval, SUI.13; the requirement dataset verification, SUI.04; the DICOM fields of detector and tube serials, Q13; the settings of money, D3).
    /// </summary>
    public static FrozenSet<string> SettingKeys { get; } =
        new[]
        {
            "PublicHolidaysEnabled", "PublicHolidayRegion", "VisitForecastEnabled",   // Q14, Q67
            "BadgeInvestigationLevels", "CeCreditsPerCbtItem",   // Q45, Q41
            "NmWipeActionLevels",   // B3.16: the practice's suggested wipe-test action levels
            ExpiringLinks.SettingKey,   // Q87, Q91
            FetalDoseWrites.PatientDetailsSettingKey,   // B3.08, D384
            "DefaultReleaseID", "PeerReviewRequired", ReviewWrites.ReviewerRuleKey, "MessageAnswerDays", "SuitePublishApproval", "RequirementDatasetVerified", "DevicePartTags",
            "CalendarMicrosoftClientId", "CalendarMicrosoftTenant", "CalendarGoogleClientId", "CalendarGoogleClientSecret", "CalendarRedirectUri"
        }.Concat(MoneyTables.SettingKeys).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>True when only an administrator may change or delete this row. A keyed setting travels without its key, under
    /// the key's deterministic Uid, so the setting is recognised by <paramref name="uid"/>.</summary>
    public static bool Covers(TableDef table, string uid) =>
        Tables.Contains(table.Name) || (string.Equals(table.Name, "AppSettings", StringComparison.OrdinalIgnoreCase) && SettingUids.Contains(uid));

    private static readonly FrozenSet<string> SettingUids = SettingKeys.Select(k => SyncUid.Deterministic("AppSettings", k)).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>True when the change takes a locked record (its table's lock predicate) back to an unlocked state.</summary>
    public static bool Unlocks(TableDef table, JsonObject merged, JsonObject? storedPayload) =>
        table.Lock is not null && storedPayload is not null
        && ConflictResolver.IsLocked(table, storedPayload) && !ConflictResolver.IsLocked(table, merged);
}
