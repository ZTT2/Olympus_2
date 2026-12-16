using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>One cell of the skills matrix (Q97): a person qualified for a modality, or for one test of it when <see cref="TestKey"/> is set.</summary>
public sealed record TeamSkill(int Id, int UserId, string Modality, string TestKey, DateTime? Qualified, string? SignedOffBy, DateTime? ReviewDate, string? Notes)
{
    public bool IsDueForReview(DateTime today) => ReviewDate is { } r && r.Date < today.Date;
}

/// <summary>A person the planning suggests for a job, with why.</summary>
public sealed record SkillSuggestion(int UserId, string Name, string Why);

/// <summary>
/// The team skills matrix (Q97; table <c>TeamSkills</c>, synced, administrator-written, staff read). Who is qualified for which modality, and optionally for one named test of it,
/// signed off by whom and due for review when. Planning (<see cref="Suggest"/>) offers qualified people with the reason shown; it never blocks a choice, and with no matrix filled
/// in it offers nobody, so today's planning is unchanged.
/// </summary>
public static class TeamSkills
{
    public const string Entity = "TeamSkill";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TeamSkills (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER NOT NULL,
                                   Modality  TEXT NOT NULL,
                                   TestKey  TEXT NOT NULL DEFAULT '',
                                   QualifiedDate  TEXT,
                                   SignedOffBy  TEXT,
                                   ReviewDate  TEXT,
                                   Notes  TEXT,
                                   UNIQUE(UserID, Modality, TestKey));
                               """);
    }

    public static List<TeamSkill> All()
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query("SELECT ID, UserID, Modality, TestKey, QualifiedDate, SignedOffBy, ReviewDate, Notes FROM TeamSkills ORDER BY Modality, TestKey",
            r => new TeamSkill(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3) ?? "", r.Date(4), r.Str(5), r.Date(6), r.Str(7)));
    }

    public static bool HasMatrix() => Db.TryCountRows("TeamSkills", out var count) && count > 0;

    public static string? Problem(string? modality, DateTime? qualified, DateTime? review) =>
        string.IsNullOrWhiteSpace(modality) ? "Choose the modality."
        : qualified is { } q && q.Date > DateTime.Today ? "The qualification can't be in the future."
        : qualified is { } q2 && review is { } r && r.Date < q2.Date ? "The review day can't be before the qualification." : null;

    /// <summary>Qualifies a person (or changes the row). Administrators only. A blank test key means the whole modality.</summary>
    public static int Save(int userId, string modality, string? testKey, DateTime? qualified, string? signedOffBy, DateTime? review, string? notes)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the skills matrix.");
        if (Problem(modality, qualified, review) is { } problem) throw new ArgumentException(problem);
        var key = (testKey ?? "").Trim();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.QueryFirst(transaction, "SELECT ID FROM TeamSkills WHERE UserID = $u AND Modality = $m AND TestKey = $k", r => r.Int(0), ("$u", userId), ("$m", modality.Trim()), ("$k", key));
        int id;
        if (existing is { } found)
        {
            id = found;
            Db.Execute(transaction, "UPDATE TeamSkills SET QualifiedDate = $q, SignedOffBy = $s, ReviewDate = $r, Notes = $n WHERE ID = $id",
                ("$q", qualified?.ToIsoDay()), ("$s", signedOffBy.NullIfBlank()), ("$r", review?.ToIsoDay()), ("$n", notes.NullIfBlank()), ("$id", id));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Skill", null, $"{modality.Trim()} {key}".Trim());
        }
        else
        {
            id = (int)Db.Insert(transaction, "INSERT INTO TeamSkills (UserID, Modality, TestKey, QualifiedDate, SignedOffBy, ReviewDate, Notes) VALUES ($u, $m, $k, $q, $s, $r, $n)",
                ("$u", userId), ("$m", modality.Trim()), ("$k", key), ("$q", qualified?.ToIsoDay()), ("$s", signedOffBy.NullIfBlank()), ("$r", review?.ToIsoDay()), ("$n", notes.NullIfBlank()));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Skill", null, $"{modality.Trim()} {key}".Trim());
        }

        transaction.Commit();
        return id;
    }

    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the skills matrix.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM TeamSkills WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Skill", null, null);
        transaction.Commit();
    }

    /// <summary>
    /// Pure: the people qualified for <paramref name="modality"/> (and <paramref name="testKey"/> when given: a skill for the whole modality, or for that test), each with the reason.
    /// A skill past its review day is still listed, marked, because the person did the work; nothing is hidden. No matrix at all: an empty list.
    /// </summary>
    public static List<SkillSuggestion> Suggest(IReadOnlyList<TeamSkill> matrix, IReadOnlyDictionary<int, string> names, string modality, string? testKey, DateTime today)
    {
        if (matrix.Count == 0) return [];
        var key = (testKey ?? "").Trim();
        var list = new List<SkillSuggestion>();
        foreach (var group in matrix.Where(s => s.Modality.Norm() == modality.Norm() && (s.TestKey.Length == 0 || s.TestKey.Norm() == key.Norm())).GroupBy(s => s.UserId))
        {
            if (!names.TryGetValue(group.Key, out var name)) continue;
            var best = group.OrderByDescending(s => s.TestKey.Length).First();
            var scope = best.TestKey.Length > 0 ? $"qualified for {best.TestKey}" : $"qualified for {modality}";
            var why = best.Qualified is { } q ? $"{scope} since {q:MMM yyyy}" : scope;
            if (best.SignedOffBy.NullIfBlank() is { } by) why += $", signed off by {by}";
            if (best.IsDueForReview(today)) why += $", review was due {best.ReviewDate:d MMM yyyy}";
            list.Add(new SkillSuggestion(group.Key, name, why));
        }

        return list.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Skills due for review (and the people they belong to), for Needs attention: a count only.</summary>
    public static int DueForReviewCount(DateTime today) => All().Count(s => s.IsDueForReview(today));
}
