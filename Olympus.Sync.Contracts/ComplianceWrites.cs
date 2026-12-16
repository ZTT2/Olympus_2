using System.Collections.Frozen;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The tables of the compliance and people group (QoL D4, Q41 to Q46, Q50, Q95 to Q98): their names, who may read and write them,
/// and the columns that hold a state or a done mark. The desktop and the sync service read the same lists, so a changed client build
/// can not do through sync what the desktop refuses. Every table here is staff only: a client account pulls none, and a trainee
/// account pulls none either, except the trainee's own <see cref="Logbook"/> rows.
/// </summary>
public static class ComplianceWrites
{
    public const string Credentials = "PhysicistCredentials", Education = "ContinuingEducation", ApronItems = "LeadApronItems", ApronChecks = "LeadApronChecks",
        Notices = "SafetyNotices", NoticeUnits = "SafetyNoticeUnits", Badges = "BadgeResults", Training = "TrainingRecords", FormMaps = "StateFormMaps",
        Revisions = "StandardRevisions", ReviewItems = "StandardReviewItems", Inspections = "RegulatorInspections", Citations = "InspectionCitations",
        Skills = "TeamSkills", Logbook = "LogbookEntries", Readers = "BadgeReaders";


    /// <summary>Rows that go with the account they name when it is deleted by an app that does not know them: a right, a skill, credentials and credits. A logbook does not (it stays; the account is suspended).</summary>
    public static bool GoesWithAccount(string table) => table is Readers or Skills or Credentials or Education;
    /// <summary>The tables a trainee or client account never pulls (the logbook is the trainee's own, so it is not here).</summary>
    public static IReadOnlyList<string> StaffOnlyTables { get; } =
    [
        Credentials, Education, ApronItems, ApronChecks, Notices, NoticeUnits, Badges, Training, FormMaps, Revisions, ReviewItems, Inspections, Citations, Skills, Readers
    ];

    /// <summary>The tables the compliance write check judges. <c>StateFormMaps</c> and <c>TeamSkills</c> are administrator-only tables (<see cref="AdministratorTables"/>).</summary>
    public static bool Covers(string table) => AllTables.Contains(table);

    private static readonly FrozenSet<string> AllTables =
        new[] { Credentials, Education, ApronItems, ApronChecks, Notices, NoticeUnits, Badges, Training, Revisions, ReviewItems, Inspections, Citations, Logbook }
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The columns that hold a state or a done mark, by table: the service keeps its own when an edit comes from an older version.</summary>
    public static IReadOnlyDictionary<string, string[]> StateColumns { get; } = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        [NoticeUnits] = ["MatchState", "ActionState", "ActionDate", "ActionBy"],
        [Badges] = ["ReviewState", "ReviewedBy", "ReviewedDate"],
        [ReviewItems] = ["State", "ReviewedBy", "ReviewedDate"],
        [Citations] = ["Status", "ResponseSentDate", "ClosedDate"],
        [Notices] = ["ClosedDate"],
        [ApronItems] = ["RetiredDate", "RetiredReason"]
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>The values a state column holds, by table and column (an empty or missing value is allowed where the state starts).</summary>
    public static IReadOnlyDictionary<string, string[]> Values { get; } = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        [$"{NoticeUnits}.MatchState"] = ["Matched", "Confirmed", "Excluded"],
        [$"{NoticeUnits}.ActionState"] = ["Open", "InProgress", "Done", "NotNeeded"],
        [$"{Badges}.ReviewState"] = ["", "Open", "Reviewed", "ReportedToRso"],
        [$"{ReviewItems}.State"] = ["Open", "Reviewed", "NoChange"],
        [$"{Citations}.Status"] = ["Open", "Responded", "Closed"],
        [$"{ApronChecks}.Result"] = ["Pass", "Reject"],
        [$"{ApronChecks}.Kind"] = ["Visual", "Fluoroscopic"],
        [$"{ApronItems}.Kind"] = ["Apron", "ThyroidShield", "Gloves", "Other"],
        [$"{Credentials}.Kind"] = ["BoardCertification", "StateRegistration", "Licence", "Other"]
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>The longest free text a row of these tables holds.</summary>
    public const int MaxTextLength = 4000;

    /// <summary>The largest dose in mSv a badge result holds (a typing mistake, not a dose).</summary>
    public const double MaxDoseMsv = 100000;

    /// <summary>The most hours one logbook test holds.</summary>
    public const double MaxLogbookHours = 24;

    /// <summary>True when the site's primary physicist (<c>Sites.Owner</c>, a display name) is the person named (compared as the desktop compares names: trimmed, ignoring case).</summary>
    public static bool SamePerson(string? siteOwner, string? displayName) =>
        !string.IsNullOrWhiteSpace(siteOwner) && !string.IsNullOrWhiteSpace(displayName)
        && string.Equals(siteOwner.Trim(), displayName.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The names of the tables only an administrator writes (checked on the service by <see cref="AdministratorTables"/>).</summary>
    public static bool IsAdministratorTable(string table) =>
        string.Equals(table, Skills, StringComparison.OrdinalIgnoreCase) || string.Equals(table, FormMaps, StringComparison.OrdinalIgnoreCase);
}
