namespace Olympus.Sync.Contracts;

/// <summary>
/// Which synced settings a client or trainee account pulls. Staff pull every synced key. A key that is not on the list stays with
/// staff (the calendar app registration, the reviewer rule, the planning switches), so a new setting reaches a client only when
/// somebody adds it here.
/// </summary>
public static class AppSettingScope
{
    public const string Table = "AppSettings";

    /// <summary>The default release, the seed markers (a joined database seeds nothing twice, D166) and the rules a client's pages show.</summary>
    public static IReadOnlyList<string> ClientKeys { get; } =
    [
        "DefaultReleaseID", "SuiteSeedCompleted", "PracticeDefaultsCompleted", "PracticeMakeTemplatesCompleted", "PracticeShotTableCompleted",
        "PracticeReportLayoutCompleted", "PracticeReportLeftoversCompleted", "ReportTemplateSeedCompleted", "ReferenceModelSeedVersion",
        "ReferenceComponentSeedVersion", "StandardFindingsSeedCompleted", "PeerReviewRequired", "MessageAnswerDays", "RequirementDatasetVerified"
    ];

    /// <summary>The Uids of <see cref="ClientKeys"/>, as the service stores them.</summary>
    public static IReadOnlyList<string> ClientUids { get; } = [.. ClientKeys.Select(k => SyncUid.Deterministic(Table, k))];

    /// <summary>
    /// The planning tables (Q14, Q16): leave, its note, cover for a colleague and public holidays are for staff accounts only, so a
    /// client or trainee account pulls none of them, also not a row that names it as the owner.
    /// </summary>
    public static IReadOnlyList<string> StaffOnlyTables { get; } = ["TimeOff", "TimeOffNotes", "WorkCover", "PublicHolidays"];
}
