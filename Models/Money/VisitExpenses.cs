using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Money;

/// <summary>What a visit's cost was for.</summary>
public enum ExpenseKind { Parking, Hotel, Meal, Other }

/// <summary>One cost of a visit (Q47).</summary>
/// <param name="UserId">The account that had the cost; null when that account is gone (<paramref name="PersonName"/> stays).</param>
public sealed record VisitExpense(int Id, int SiteId, string SiteName, DateTime Day, int? UserId, string PersonName, ExpenseKind Kind, decimal Amount, string Currency, string? Note, string? ReceiptName, bool HasReceipt)
{
    public string AmountText => MoneyText.Amount(Amount, Currency);
}

/// <summary>A receipt photo to keep with an expense: already shrunk and without its metadata (<c>Services/Imaging/ReceiptPhoto</c>).</summary>
public sealed record ReceiptFile(string Name, byte[] Jpeg);

/// <summary>
/// The costs of site visits with their receipt photos (Q47; table <c>VisitExpenses</c>, synced as private rows). An account sees and changes its
/// own; administrators all. They go into the Mileage Export as their own lines. A deleted account's expenses stay, with the name.
/// </summary>
public static class VisitExpenses
{
    public const string Entity = MoneyTables.ExpenseAuditEntity;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS VisitExpenses (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   VisitDate  TEXT NOT NULL,
                                   UserID  INTEGER,
                                   PersonName  TEXT,
                                   Kind  TEXT NOT NULL,
                                   Amount  TEXT NOT NULL,
                                   Currency  TEXT NOT NULL,
                                   Note  TEXT,
                                   ReceiptName  TEXT,
                                   Receipt  BLOB,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_VisitExpenses_Visit ON VisitExpenses(SiteID, VisitDate);
                               """);
    }

    /// <summary>The expenses of one visit that the signed-in account may see.</summary>
    public static List<VisitExpense> OfVisit(int siteId, DateTime day) => Read("e.SiteID = $s AND e.VisitDate = $d", ("$s", siteId), ("$d", day.ToIsoDay()));

    /// <summary>The expenses from <paramref name="first"/> to <paramref name="last"/> (both included) that the signed-in account may see.</summary>
    public static List<VisitExpense> Between(DateTime first, DateTime last) => Read("e.VisitDate >= $a AND e.VisitDate <= $b", ("$a", first.ToIsoDay()), ("$b", last.ToIsoDay()));

    /// <summary>The receipt photo of an expense the account may see; null when it has none.</summary>
    public static ReceiptFile? Receipt(int id)
    {
        var (mine, parameters) = Mine();
        return Db.Query($"SELECT ReceiptName, Receipt FROM VisitExpenses e WHERE e.ID = $id AND e.Receipt IS NOT NULL AND {mine}", r => new ReceiptFile(r.Str(0) ?? "Receipt.jpg", (byte[])r.GetValue(1)),
            [("$id", id), .. parameters]).FirstOrDefault();
    }

    private static List<VisitExpense> Read(string where, params (string, object?)[] parameters)
    {
        var (mine, own) = Mine();
        return Db.Query($"""
                         SELECT e.ID, e.SiteID, s.SiteName, e.VisitDate, e.UserID, COALESCE(u.Username, e.PersonName), e.Kind, e.Amount, e.Currency, e.Note, e.ReceiptName, e.Receipt IS NOT NULL
                         FROM VisitExpenses e LEFT JOIN Sites s ON s.ID = e.SiteID LEFT JOIN Users u ON u.ID = e.UserID
                         WHERE {where} AND {mine} ORDER BY e.VisitDate, s.SiteName COLLATE NOCASE, e.ID
                         """,
            r => new VisitExpense(r.GetInt32(0), r.Int(1) ?? 0, r.Str(2) ?? string.Empty, r.Date(3) ?? DateTime.MinValue, r.Int(4), r.Str(5) ?? string.Empty,
                Enum.TryParse<ExpenseKind>(r.Str(6), out var kind) ? kind : ExpenseKind.Other, MoneyMath.Parse(r.Str(7)) ?? 0m, r.Str(8) ?? "USD", r.Str(9), r.Str(10), r.Bool(11) == true),
            [.. parameters, .. own]);
    }

    /// <summary>The rows the signed-in account may see: an administrator all, any other staff account its own, nobody else any.</summary>
    private static (string Sql, (string, object?)[] Parameters) Mine() => GlobalConfig.currentUser switch
    {
        null or { IsAdministrator: true } => ("1 = 1", []),
        { CanUsePhysicistApplications: true, UserId: { } me } => ("e.UserID = $me", [("$me", me)]),
        _ => ("1 = 0", [])
    };

    /// <summary>Why the expense can't be saved, or null.</summary>
    public static string? Problem(decimal? amount, string currency, string? note) =>
        amount is not { } a || a <= 0 ? "Type the amount as a number above zero."
        : !MoneyMath.IsCurrency(currency) ? "Type the currency as three capital letters, for example USD."
        : MoneyMath.Round(a, currency) != a ? $"{currency} has {MoneyMath.DigitsOf(currency).Plural("digit")} after the point."
        : CardNumbers.IsIn(note) ? CardNumbers.Refusal
        : note is { Length: > 500 } ? "Keep the note to 500 characters."
        : null;

    /// <summary>Adds (Id 0) or changes an expense; returns its row ID. A new one is the signed-in account's.</summary>
    /// <param name="receipt">A new photo; null keeps the stored one, unless <paramref name="removeReceipt"/>.</param>
    public static int Save(int id, int siteId, DateTime day, ExpenseKind kind, decimal? amount, string currency, string? note, ReceiptFile? receipt, bool removeReceipt = false)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(amount, currency, note) is { } problem) throw new ArgumentException(problem);
        if (receipt is not null && ReceiptRules.Problem(receipt.Jpeg) is { } wrong) throw new ArgumentException(wrong);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var label = $"{kind}, {day.ToIsoDay()}";
        if (id == 0)
        {
            var me = GlobalConfig.currentUser;
            id = (int)Db.Insert(transaction, """
                                             INSERT INTO VisitExpenses (SiteID, VisitDate, UserID, PersonName, Kind, Amount, Currency, Note, ReceiptName, Receipt, CreatedDate, ModifiedDate)
                                             VALUES ($s, $d, $u, $p, $k, $a, $c, $n, $rn, $r, $now, $now)
                                             """, ("$s", siteId), ("$d", day.ToIsoDay()), ("$u", me?.UserId), ("$p", me?.Username ?? AuditTrail.CurrentUserName), ("$k", kind.ToString()), ("$a", MoneyMath.Store(amount)),
                ("$c", currency), ("$n", note.NullIfBlank()), ("$rn", receipt?.Name), ("$r", receipt?.Jpeg), ("$now", MoneyDocumentStore.Now));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, null, null, label);
        }
        else
        {
            EnsureMine(transaction, id);
            Db.Execute(transaction, "UPDATE VisitExpenses SET Kind = $k, Amount = $a, Currency = $c, Note = $n, ModifiedDate = $now WHERE ID = $id", ("$k", kind.ToString()), ("$a", MoneyMath.Store(amount)), ("$c", currency),
                ("$n", note.NullIfBlank()), ("$now", MoneyDocumentStore.Now), ("$id", id));
            if (receipt is not null || removeReceipt)
                Db.Execute(transaction, "UPDATE VisitExpenses SET ReceiptName = $rn, Receipt = $r WHERE ID = $id", ("$rn", receipt?.Name), ("$r", receipt?.Jpeg), ("$id", id));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Changed, "Expense", null, label);
        }

        transaction.Commit();
        return id;
    }

    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        EnsureMine(transaction, id);
        Db.Execute(transaction, "DELETE FROM VisitExpenses WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, null, null, null);
        transaction.Commit();
    }

    private static void EnsureMine(SqliteTransaction transaction, int id)
    {
        var (mine, parameters) = Mine();
        if (Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM VisitExpenses e WHERE e.ID = $id AND {mine}", [("$id", id), .. parameters]) == 0)
            throw new UnauthorizedAccessException("This expense is another person's, or it is gone. Only an administrator can change another person's expense.");
    }

    /// <summary>The cost stays on record when its account goes: the name is kept, the link is not.</summary>
    internal static void ForgetUser(SqliteTransaction transaction, int userId) =>
        Db.Execute(transaction, "UPDATE VisitExpenses SET PersonName = COALESCE((SELECT Username FROM Users WHERE ID = $u), PersonName), UserID = NULL WHERE UserID = $u", ("$u", userId));

    internal static long CountForSite(SqliteTransaction transaction, int siteId) => Db.ScalarLong(transaction, "SELECT COUNT(*) FROM VisitExpenses WHERE SiteID = $s", ("$s", siteId));

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
