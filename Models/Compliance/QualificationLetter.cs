using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Compliance;

/// <summary>One physicist on a qualification letter: the credentials as they stand on the letter's day and the continuing education of the year.</summary>
public sealed record QualificationPerson(int UserId, string Name, IReadOnlyList<CredentialRow> Credentials, CeSummary Education)
{
    /// <summary>Board certifications first, then state registrations and licences, then the rest; each by title.</summary>
    public IReadOnlyList<CredentialRow> Ordered => Credentials
        .OrderBy(c => c.Kind switch { "BoardCertification" => 0, "StateRegistration" => 1, "Licence" => 2, _ => 3 })
        .ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    public bool HasCredentials => Credentials.Count > 0;
}

/// <summary>A physicist the letter may name, and whether the site's tests of the year name them (they are chosen by default).</summary>
public sealed record QualificationCandidate(int UserId, string Name, bool TestedHere);

/// <summary>Everything the qualification letter of one site and year says (B3.05); the PDF is drawn from it by <c>QualificationLetterSheet</c>.</summary>
public sealed record QualificationLetter(string Site, int Year, DateTime Day, IReadOnlyList<QualificationPerson> People, string PreparedBy)
{
    public string Title => $"Physicist qualifications, {Site}, {Year}";

    /// <summary>The credentials that are expired on the letter's day (the letter says so; it never hides one).</summary>
    public int ExpiredCount => People.Sum(p => p.Credentials.Count(c => c.StatusOn(Day) == CredentialStatus.Expired));
}

/// <summary>
/// The physicist qualification letter pack (B3.05): per site and year, each physicist's board certification, state registrations and licences and their
/// continuing education total, read from the credentials tracker (Q41), for an accreditation or MQSA file. A person reads their own credentials; only an
/// administrator reads a colleague's, so the letter names only the people the signed-in account may read. The letter is a document the physicist saves;
/// nothing is stored and nothing is sent.
/// </summary>
public static class QualificationLetters
{
    /// <summary>The people the letter may name for <paramref name="viewer"/>, those whose tests at the site in the year are named first.</summary>
    public static List<QualificationCandidate> Candidates(User? viewer, int siteId, int year)
    {
        if (!Credentials.Holds(viewer)) return [];
        var users = viewer!.IsAdministrator ? UserManager.GetUsers().Where(Credentials.Holds).ToList() : [viewer];
        var names = TesterNames(siteId, year);
        return users.Where(u => u.UserId is not null)
            .Select(u => new QualificationCandidate(u.UserId!.Value, u.DisplayName, names.Any(n => Names(n, u))))
            .OrderByDescending(c => c.TestedHere).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>True when the text of a test's Physicist or SignedBy column names the account (exactly its display name or its user name).</summary>
    public static bool Names(string text, User user) =>
        string.Equals(text.Trim(), user.DisplayName, StringComparison.CurrentCultureIgnoreCase)
        || (!string.IsNullOrWhiteSpace(user.Username) && string.Equals(text.Trim(), user.Username, StringComparison.CurrentCultureIgnoreCase));

    private static List<string> TesterNames(int siteId, int year) =>
        Db.Query("""
                 SELECT DISTINCT IFNULL(t.Physicist, ''), IFNULL(t.SignedBy, '') FROM TestSessions t JOIN Units u ON u.ID = t.UnitID
                 WHERE u.SiteID = $s AND substr(t.TestDate, 1, 4) = $y
                 """, r => (r.Str(0) ?? "", r.Str(1) ?? ""), ("$s", siteId), ("$y", year.ToString("0000", CultureInfo.InvariantCulture)))
            .SelectMany(p => new[] { p.Item1, p.Item2 }).Where(s => s.Length > 0).Distinct().ToList();

    /// <summary>
    /// The letter for <paramref name="userIds"/> (the ones <paramref name="viewer"/> may read; others are left out). The education total counts the year up to
    /// <paramref name="today"/>.
    /// </summary>
    public static QualificationLetter Build(User viewer, string siteName, int year, IEnumerable<int> userIds, DateTime today)
    {
        var from = new DateTime(year, 1, 1);
        var to = year == today.Year ? today.Date : new DateTime(year, 12, 31);
        var people = new List<QualificationPerson>();
        foreach (var id in userIds.Distinct())
        {
            if (!Credentials.MayRead(viewer, id)) continue;
            var user = UserManager.GetUser(id);
            if (user is null) continue;
            people.Add(new QualificationPerson(id, user.DisplayName, Credentials.For(viewer, id), Credentials.SummaryFor(viewer, id, from, to)));
        }

        return new QualificationLetter(siteName, year, today.Date, people.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), viewer.DisplayName);
    }

    /// <summary>Why no letter can be made, or null.</summary>
    public static string? Problem(string? site, int? year, int chosen) =>
        string.IsNullOrWhiteSpace(site) ? "Choose the site."
        : year is null or < 1990 or > 2200 ? "Choose the year."
        : chosen == 0 ? "Choose at least one physicist."
        : null;

    public static string FileName(string site, int year) => $"Qualifications_{GlobalConfig.SafeFileName(site, "site")}_{year}.pdf";
}
