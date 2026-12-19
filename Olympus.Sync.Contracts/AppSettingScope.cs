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
        "ReferenceComponentSeedVersion", "StandardFindingsSeedCompleted", "PeerReviewRequired", "MessageAnswerDays", "RequirementDatasetVerified",
        FetalDoseWrites.PatientDetailsSettingKey   // the fetal dose request form asks for the patient only while it is on (B3.08)
    ];

    /// <summary>The Uids of <see cref="ClientKeys"/>, as the service stores them.</summary>
    public static IReadOnlyList<string> ClientUids { get; } = [.. ClientKeys.Select(k => SyncUid.Deterministic(Table, k))];
}
