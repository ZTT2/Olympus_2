using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One Draft test session of the signed-in account, as the Dashboard's My open drafts lists it: the unit, its site, the
/// test date and how many of its stored results have a result (<see cref="Done"/> of <see cref="Total"/>).
/// </summary>
/// <param name="LastEdited">When the draft was last saved (<c>TestSessions.ModifiedDate</c>); null when not recorded (DSH.12).</param>
public sealed record OpenDraft(int SessionId, int UnitId, int? SiteId, string UnitLabel, string? SiteName, DateTime TestDate,
    int Done, int Total, DateTime? LastEdited = null)
{
    /// <summary>The day the draft was last touched: its last save, else its test date.</summary>
    public DateTime LastTouched => (LastEdited is { } edited && edited.Date > TestDate.Date ? edited : TestDate).Date;

    /// <summary>"12 / 30 done"; empty when the draft has no stored results yet.</summary>
    public string ProgressText => Total == 0 ? string.Empty : string.Create(CultureInfo.CurrentCulture, $"{Done} / {Total} done");

    /// <summary>The row's second line: "Cedar Ridge · 12/1/2026 · 12 / 30 done".</summary>
    public string Detail => string.Join(" · ", new[] { SiteName, TestDate.ToString("d", CultureInfo.CurrentCulture), ProgressText.NullIfBlank() }
        .Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>
/// The Draft test sessions an account started: a test session records who started it in <c>Physicist</c> (the account's
/// display name when the test was started), so that is the link to the account. Newest test date first.
/// </summary>
public static class OpenDrafts
{
    /// <summary>The account's Draft test sessions, newest first; empty for no account or an account with no name.</summary>
    public static List<OpenDraft> For(User? user)
    {
        var name = user?.DisplayName.Trim();
        if (string.IsNullOrEmpty(name)) return new List<OpenDraft>();
        return Db.Query($"""
                         SELECT s.ID, s.UnitID, u.SiteID, u.Make, u.Model, u.Modality, si.SiteName, s.TestDate,
                                (SELECT COUNT(*) FROM TestResults r WHERE r.SessionID = s.ID AND r.Status <> $incomplete AND {TestManager.NotLeftOutByRules}),
                                (SELECT COUNT(*) FROM TestResults r WHERE r.SessionID = s.ID AND {TestManager.NotLeftOutByRules}),
                                s.ModifiedDate
                         FROM TestSessions s
                         JOIN Units u ON u.ID = s.UnitID
                         LEFT JOIN Sites si ON si.ID = u.SiteID
                         WHERE s.Status = $draft AND {LiveRecords.Unit("u")} AND TRIM(s.Physicist) = $name COLLATE NOCASE
                         ORDER BY s.TestDate DESC, s.ID DESC
                         """,
            r => new OpenDraft(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2),
                Units.MakeModelLabel(new Units { Make = r.Str(3), Model = r.Str(4), Modality = r.Str(5) }),
                r.Str(6), r.Date(7) ?? DateTime.Today, r.Int(8) ?? 0, r.Int(9) ?? 0, r.Date(10)),
            ("$draft", TestSession.Draft), ("$incomplete", TestStatus.Incomplete), ("$name", name));
    }
}
