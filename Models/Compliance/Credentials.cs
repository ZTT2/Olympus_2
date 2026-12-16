using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>Where a credential stands on a day (Q41): no expiry, current, expiring within <see cref="Credentials.WarnDays"/> days, or expired.</summary>
public enum CredentialStatus { NoExpiry, Current, ExpiringSoon, Expired }

/// <summary>A board certification, state registration or licence of one account, with the days it counts down.</summary>
public sealed record CredentialRow(int Id, int UserId, string Person, string Kind, string Title, string? Issuer, string? State, string? Number,
    DateTime? Issued, DateTime? Expiry, string? Notes)
{
    public string KindText => Credentials.KindText(Kind);

    public CredentialStatus StatusOn(DateTime today) => Credentials.StatusOf(Expiry, today);

    /// <summary>"Expires 14 Mar 2027 (90 days)", "Expired 3 days ago", "No expiry".</summary>
    public string ExpiryText(DateTime today) => Credentials.ExpiryText(Expiry, today);
}

/// <summary>One continuing education entry typed by an account (Q41).</summary>
public sealed record EducationRow(int Id, int UserId, string Person, DateTime Completed, string Title, double Credits, string? Category, string? Provider, string? Notes);

/// <summary>An account's credits over a period: typed entries plus CBT completions (one credit value for each, set by an administrator).</summary>
public sealed record CeSummary(double TypedCredits, int CbtCompletions, double CreditsPerCbtItem)
{
    public double CbtCredits => CbtCompletions * CreditsPerCbtItem;

    public double Total => TypedCredits + CbtCredits;

    /// <summary>"12.5 credits: 10 typed and 2.5 from 5 CBT items", or the plain reason when CBT items carry no credit yet.</summary>
    public string Text => CreditsPerCbtItem > 0
        ? $"{Format(Total)} credits: {Format(TypedCredits)} typed and {Format(CbtCredits)} from {CbtCompletions} CBT item{(CbtCompletions == 1 ? "" : "s")}"
        : CbtCompletions > 0
            ? $"{Format(TypedCredits)} credits typed. {CbtCompletions} CBT item{(CbtCompletions == 1 ? "" : "s")} done: an administrator sets the credits per CBT item in Settings to count them."
            : $"{Format(TypedCredits)} credits typed.";

    private static string Format(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);
}

/// <summary>
/// Physicist credentials (Q41, tables <c>PhysicistCredentials</c> and <c>ContinuingEducation</c>, synced, staff only). Each account reads its own rows and
/// administrators read the team's, here and on the sync service (<c>ComplianceWriteCheck</c>, the schema's private rows); a trainee or client account
/// holds none. An account writes its own; an administrator writes anybody's. The warning comes <see cref="WarnDays"/> days ahead. The audit trail
/// names the kind and title, never the number or a note, because every administrator reads it.
/// </summary>
public static class Credentials
{
    public const int WarnDays = 90;

    public const string CreditsPerCbtItemKey = "CeCreditsPerCbtItem";

    public const string Entity = "PhysicistCredential", EducationEntity = "ContinuingEducation";

    public const string OthersRefusal = "You can change only your own credentials. An administrator can change them for a colleague.";

    public static readonly IReadOnlyList<(string Key, string Text)> Kinds =
    [
        ("BoardCertification", "Board certification"), ("StateRegistration", "State registration"), ("Licence", "Licence"), ("Other", "Other")
    ];

    public static string KindText(string kind) => Kinds.FirstOrDefault(k => k.Key == kind).Text ?? kind;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS PhysicistCredentials (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER,
                                   Kind  TEXT NOT NULL,
                                   Title  TEXT NOT NULL,
                                   Issuer  TEXT,
                                   State  TEXT,
                                   Number  TEXT,
                                   IssuedDate  TEXT,
                                   ExpiryDate  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_PhysicistCredentials_User ON PhysicistCredentials(UserID);
                               CREATE TABLE IF NOT EXISTS ContinuingEducation (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER,
                                   CompletedDate  TEXT NOT NULL,
                                   Title  TEXT NOT NULL,
                                   Credits  REAL NOT NULL DEFAULT 0,
                                   Category  TEXT,
                                   Provider  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_ContinuingEducation_User ON ContinuingEducation(UserID, CompletedDate);
                               """);
    }

    /// <summary>True for an account that holds credentials: a physicist or an administrator.</summary>
    public static bool Holds(User? user) => user?.CanUsePhysicistApplications == true;

    /// <summary>True when <paramref name="viewer"/> reads the credentials of <paramref name="userId"/>: its own, or any for an administrator.</summary>
    public static bool MayRead(User? viewer, int userId) => viewer is not null && Holds(viewer) && (viewer.IsAdministrator || viewer.UserId == userId);

    public static CredentialStatus StatusOf(DateTime? expiry, DateTime today) =>
        expiry is not { } e ? CredentialStatus.NoExpiry
        : e.Date < today.Date ? CredentialStatus.Expired
        : (e.Date - today.Date).Days <= WarnDays ? CredentialStatus.ExpiringSoon : CredentialStatus.Current;

    public static string ExpiryText(DateTime? expiry, DateTime today)
    {
        if (expiry is not { } e) return "No expiry";
        var days = (e.Date - today.Date).Days;
        var date = e.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
        return days switch
        {
            < -1 => $"Expired {date} ({-days} days ago)",
            -1 => $"Expired {date} (yesterday)",
            0 => $"Expires today ({date})",
            1 => $"Expires {date} (tomorrow)",
            _ => $"Expires {date} ({days} days)"
        };
    }

    private const string CredentialSelect = """
        SELECT c.ID, c.UserID, u.FirstName, u.LastName, u.Username, c.Kind, c.Title, c.Issuer, c.State, c.Number, c.IssuedDate, c.ExpiryDate, c.Notes
        FROM PhysicistCredentials c LEFT JOIN Users u ON u.ID = c.UserID
        """;

    private static CredentialRow ReadCredential(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, ClientWrites.DisplayName(r.Str(2), r.Str(3), r.Str(4)), r.Str(5) ?? "Other", r.Str(6) ?? "", r.Str(7), r.Str(8), r.Str(9), r.Date(10), r.Date(11), r.Str(12));

    /// <summary>The credentials <paramref name="viewer"/> may read: an account's own, the whole team's for an administrator; soonest expiry first, none without expiry last.</summary>
    public static List<CredentialRow> For(User? viewer, int? userId = null)
    {
        if (!Holds(viewer)) return [];
        var admin = viewer!.IsAdministrator;
        var rows = Db.Query($"{CredentialSelect} WHERE ($admin = 1 OR c.UserID = $me) AND ($user IS NULL OR c.UserID = $user)", ReadCredential,
            ("$admin", admin), ("$me", viewer.UserId ?? -1), ("$user", userId));
        return rows.OrderBy(c => c.Expiry is null).ThenBy(c => c.Expiry).ThenBy(c => c.Person, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Saves (<paramref name="id"/> 0 adds) a credential of <paramref name="userId"/>: the actor's own, or anybody's for an administrator.</summary>
    public static int Save(int id, int userId, string kind, string? title, string? issuer, string? state, string? number, DateTime? issued, DateTime? expiry, string? notes, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (!Holds(actor)) throw new UnauthorizedAccessException(OthersRefusal);
        if (!actor.IsAdministrator && actor.UserId != userId) throw new UnauthorizedAccessException(OthersRefusal);
        if (Problem(kind, title, issued, expiry) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireHolder(transaction, userId);
        var parameters = new (string, object?)[]
        {
            ("$u", userId), ("$k", kind), ("$t", title!.Trim()), ("$i", issuer.NullIfBlank()), ("$s", state.NullIfBlank()), ("$n", number.NullIfBlank()),
            ("$is", issued?.ToIsoDay()), ("$ex", expiry?.ToIsoDay()), ("$no", notes.NullIfBlank())
        };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO PhysicistCredentials (UserID, Kind, Title, Issuer, State, Number, IssuedDate, ExpiryDate, Notes) VALUES ($u, $k, $t, $i, $s, $n, $is, $ex, $no)", parameters);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Credential", null, $"{PersonOf(transaction, userId)}: {KindText(kind)}, {title.Trim()}");
        }
        else
        {
            var owner = Db.QueryFirst(transaction, "SELECT UserID FROM PhysicistCredentials WHERE ID = $id", r => r.Int(0), ("$id", id)) ?? throw new InvalidOperationException("That credential no longer exists.");
            if (!actor.IsAdministrator && owner != actor.UserId) throw new UnauthorizedAccessException(OthersRefusal);
            if (owner != userId) throw new InvalidOperationException("A credential can't move to another person. Delete it and add a new one.");
            Db.Execute(transaction, "UPDATE PhysicistCredentials SET Kind = $k, Title = $t, Issuer = $i, State = $s, Number = $n, IssuedDate = $is, ExpiryDate = $ex, Notes = $no WHERE ID = $id",
                [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Credential", null, $"{PersonOf(transaction, userId)}: {KindText(kind)}, {title.Trim()}");
        }

        transaction.Commit();
        return id;
    }

    public static string? Problem(string? kind, string? title, DateTime? issued, DateTime? expiry) =>
        Kinds.All(k => k.Key != kind) ? "Choose the kind of credential."
        : string.IsNullOrWhiteSpace(title) ? "Enter the name of the credential."
        : title.Trim().Length > 200 ? "Keep the name to 200 characters."
        : issued is { } from && expiry is { } to && to.Date < from.Date ? "The expiry day can't be before the day it was issued."
        : null;

    public static void Delete(int id, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (!Holds(actor)) throw new UnauthorizedAccessException(OthersRefusal);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = Db.QueryFirst(transaction, "SELECT UserID, Kind, Title FROM PhysicistCredentials WHERE ID = $id", r => (User: r.Int(0), Kind: r.Str(1) ?? "", Title: r.Str(2) ?? ""), ("$id", id));
        if (row.Title is null) return;
        if (!actor.IsAdministrator && row.User != actor.UserId) throw new UnauthorizedAccessException(OthersRefusal);
        Db.Execute(transaction, "DELETE FROM PhysicistCredentials WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Credential", $"{(row.User is { } u ? PersonOf(transaction, u) : "(no account)")}: {KindText(row.Kind)}, {row.Title}", null);
        transaction.Commit();
    }

    // ---- continuing education

    public static List<EducationRow> EducationFor(User? viewer, int? userId = null, DateTime? from = null, DateTime? to = null)
    {
        if (!Holds(viewer)) return [];
        return Db.Query("""
                        SELECT e.ID, e.UserID, u.FirstName, u.LastName, u.Username, e.CompletedDate, e.Title, e.Credits, e.Category, e.Provider, e.Notes
                        FROM ContinuingEducation e LEFT JOIN Users u ON u.ID = e.UserID
                        WHERE ($admin = 1 OR e.UserID = $me) AND ($user IS NULL OR e.UserID = $user) AND ($from IS NULL OR e.CompletedDate >= $from) AND ($to IS NULL OR e.CompletedDate <= $to)
                        ORDER BY e.CompletedDate DESC, e.ID DESC
                        """,
            r => new EducationRow(r.Int(0) ?? 0, r.Int(1) ?? 0, ClientWrites.DisplayName(r.Str(2), r.Str(3), r.Str(4)), r.Date(5) ?? DateTime.MinValue, r.Str(6) ?? "", r.Real(7) ?? 0, r.Str(8), r.Str(9), r.Str(10)),
            ("$admin", viewer!.IsAdministrator), ("$me", viewer.UserId ?? -1), ("$user", userId), ("$from", from?.ToIsoDay()), ("$to", to?.ToIsoDay()));
    }

    public static string? EducationProblem(string? title, double credits, DateTime? completed) =>
        completed is null ? "Enter the day it was completed."
        : completed.Value.Date > DateTime.Today ? "A course can't be completed in the future."
        : string.IsNullOrWhiteSpace(title) ? "Enter the title."
        : credits is < 0 or > 1000 || double.IsNaN(credits) ? "Credits must be from 0 to 1000."
        : null;

    public static int SaveEducation(int id, int userId, DateTime? completed, string? title, double credits, string? category, string? provider, string? notes, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (!Holds(actor) || (!actor.IsAdministrator && actor.UserId != userId)) throw new UnauthorizedAccessException(OthersRefusal);
        if (EducationProblem(title, credits, completed) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        RequireHolder(transaction, userId);
        var parameters = new (string, object?)[]
        {
            ("$u", userId), ("$d", completed!.Value.ToIsoDay()), ("$t", title!.Trim()), ("$c", credits), ("$cat", category.NullIfBlank()), ("$p", provider.NullIfBlank()), ("$n", notes.NullIfBlank())
        };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO ContinuingEducation (UserID, CompletedDate, Title, Credits, Category, Provider, Notes) VALUES ($u, $d, $t, $c, $cat, $p, $n)", parameters);
            AuditTrail.Record(transaction, EducationEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Credits", null, $"{PersonOf(transaction, userId)}: {credits:0.##} credits, {title.Trim()}");
        }
        else
        {
            var owner = Db.QueryFirst(transaction, "SELECT UserID FROM ContinuingEducation WHERE ID = $id", r => r.Int(0), ("$id", id)) ?? throw new InvalidOperationException("That entry no longer exists.");
            if (!actor.IsAdministrator && owner != actor.UserId) throw new UnauthorizedAccessException(OthersRefusal);
            if (owner != userId) throw new InvalidOperationException("An entry can't move to another person. Delete it and add a new one.");
            Db.Execute(transaction, "UPDATE ContinuingEducation SET CompletedDate = $d, Title = $t, Credits = $c, Category = $cat, Provider = $p, Notes = $n WHERE ID = $id", [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, EducationEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Credits", null, $"{PersonOf(transaction, userId)}: {credits:0.##} credits, {title.Trim()}");
        }

        transaction.Commit();
        return id;
    }

    public static void DeleteEducation(int id, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (!Holds(actor)) throw new UnauthorizedAccessException(OthersRefusal);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = Db.QueryFirst(transaction, "SELECT UserID, Title FROM ContinuingEducation WHERE ID = $id", r => (User: r.Int(0), Title: r.Str(1)), ("$id", id));
        if (row.Title is null) return;
        if (!actor.IsAdministrator && row.User != actor.UserId) throw new UnauthorizedAccessException(OthersRefusal);
        Db.Execute(transaction, "DELETE FROM ContinuingEducation WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, EducationEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Credits", row.Title, null);
        transaction.Commit();
    }

    /// <summary>The credits of <paramref name="userId"/> from <paramref name="from"/> to <paramref name="to"/> (both days included): typed entries and CBT completions (Q41).</summary>
    public static CeSummary SummaryFor(User? viewer, int userId, DateTime from, DateTime to)
    {
        if (!MayRead(viewer, userId)) return new CeSummary(0, 0, 0);
        var typed = EducationFor(viewer, userId, from, to).Sum(e => e.Credits);
        var done = Db.Query("SELECT COUNT(*) FROM CbtProgress WHERE UserID = $u AND substr(DoneAt, 1, 10) >= $f AND substr(DoneAt, 1, 10) <= $t", r => r.GetInt32(0),
            ("$u", userId), ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay())).FirstOrDefault();
        return new CeSummary(typed, done, CreditsPerCbtItem());
    }

    /// <summary>The credits an administrator gives each CBT item done; 0 (nothing counted) until set.</summary>
    public static double CreditsPerCbtItem() =>
        double.TryParse(AppSettings.Get(CreditsPerCbtItemKey), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v is > 0 and <= 100 ? v : 0;

    public static void SaveCreditsPerCbtItem(double credits)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can set the credits per CBT item.");
        if (credits is < 0 or > 100 || double.IsNaN(credits)) throw new ArgumentOutOfRangeException(nameof(credits), "Choose from 0 to 100 credits.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = AppSettings.Get(transaction, CreditsPerCbtItemKey);
        var text = credits.ToString("0.##", CultureInfo.InvariantCulture);
        if (before == text) return;
        AppSettings.Set(transaction, CreditsPerCbtItemKey, text);
        AuditTrail.Record(transaction, "Setting", CreditsPerCbtItemKey, AuditTrail.Changed, CreditsPerCbtItemKey, before, text);
        transaction.Commit();
    }

    /// <summary>Deletes an account's credentials and entries, in the transaction that deletes the account.</summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId)
    {
        Db.Execute(transaction, "DELETE FROM PhysicistCredentials WHERE UserID = $u", ("$u", userId));
        Db.Execute(transaction, "DELETE FROM ContinuingEducation WHERE UserID = $u", ("$u", userId));
    }

    private static void RequireHolder(SqliteTransaction transaction, int userId)
    {
        var level = Db.QueryFirst(transaction, "SELECT AccessLevel FROM Users WHERE ID = $u", r => r.Int(0), ("$u", userId));
        if (level is null) throw new InvalidOperationException("That account no longer exists.");
        if (level is not (AccessLevels.Administrator or AccessLevels.Physicist)) throw new InvalidOperationException("Only a physicist or an administrator holds credentials.");
    }

    private static string PersonOf(SqliteTransaction transaction, int userId) =>
        Db.QueryFirst(transaction, "SELECT FirstName, LastName, Username FROM Users WHERE ID = $u", r => ClientWrites.DisplayName(r.Str(0), r.Str(1), r.Str(2)), ("$u", userId)) ?? "(no account)";
}
