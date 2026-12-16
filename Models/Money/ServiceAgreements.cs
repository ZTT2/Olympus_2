using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Money;

/// <summary>
/// The service agreements of the practice and their price lists (tables <c>ServiceAgreements</c> and <c>AgreementPrices</c>, synced, staff only). Every
/// staff account reads an agreement; its prices are apart, so an account without <see cref="PriceAccess"/> never receives them. Administrators
/// change both. The audit trail names the agreement and says that prices changed, never an amount.
/// </summary>
public static class ServiceAgreements
{
    public const string Entity = "ServiceAgreement", PriceEntity = "AgreementPrice";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ServiceAgreements (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Title  TEXT NOT NULL,
                                   SiteID  INTEGER,
                                   HealthSystemID  INTEGER,
                                   StartDate  TEXT NOT NULL,
                                   EndDate  TEXT NOT NULL,
                                   Renews  INTEGER NOT NULL DEFAULT 1,
                                   NoticeDays  INTEGER NOT NULL DEFAULT 60,
                                   Reference  TEXT,
                                   Notes  TEXT,
                                   CreatedBy  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_ServiceAgreements_Site ON ServiceAgreements(SiteID);
                               CREATE TABLE IF NOT EXISTS ServiceAgreementLines (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   AgreementID  INTEGER NOT NULL,
                                   LineKey  TEXT NOT NULL,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   Description  TEXT NOT NULL,
                                   Covers  TEXT NOT NULL,
                                   Modality  TEXT,
                                   UnitID  INTEGER,
                                   TimesPerYear  INTEGER,
                                   Per  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_ServiceAgreementLines_Agreement ON ServiceAgreementLines(AgreementID);
                               CREATE TABLE IF NOT EXISTS AgreementPrices (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   AgreementID  INTEGER NOT NULL,
                                   Currency  TEXT NOT NULL,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_AgreementPrices_Agreement ON AgreementPrices(AgreementID);
                               CREATE TABLE IF NOT EXISTS AgreementPriceLines (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   PriceID  INTEGER NOT NULL,
                                   LineKey  TEXT NOT NULL,
                                   Price  TEXT NOT NULL,
                                   NoTax  INTEGER NOT NULL DEFAULT 0);
                               CREATE INDEX IF NOT EXISTS IX_AgreementPriceLines_Price ON AgreementPriceLines(PriceID);
                               """);
    }

    // ------------------------------------------------------------------ read

    /// <summary>Every agreement, the one that ends first at the top; none for an account that is not staff.</summary>
    public static List<ServiceAgreement> All() => Read("1 = 1");

    public static ServiceAgreement? Get(int id) => Read("a.ID = $id", ("$id", id)).FirstOrDefault();

    /// <summary>The agreements that count for a site: its own and those of every site group it is in, at any level.</summary>
    public static List<ServiceAgreement> ForSite(int siteId)
    {
        var groups = HealthSystemTree.Read().GroupOf(siteId)?.Trail.Select(n => n.System.Id).ToHashSet() ?? [];
        return All().Where(a => a.SiteId == siteId || (a.HealthSystemId is { } g && groups.Contains(g))).ToList();
    }

    /// <summary>
    /// The agreements to renew: the notice period has started, or it ended in the last <paramref name="endedDays"/> days. One that a newer agreement of
    /// the same client follows is left out.
    /// </summary>
    public static List<ServiceAgreement> Renewing(DateTime today, int endedDays = 30)
    {
        var all = All();
        return all.Where(a => a.StateOn(today) is AgreementState.RenewsSoon || (a.StateOn(today) is AgreementState.Ended && a.DaysLeft(today) >= -endedDays))
            .Where(a => !all.Any(b => b.Id != a.Id && b.SiteId == a.SiteId && b.HealthSystemId == a.HealthSystemId && b.End > a.End && b.Start <= a.End.AddDays(endedDays)))
            .ToList();
    }

    /// <summary>An agreement of an archived or merged site is history: it is not read, so it warns of nothing and covers nothing.</summary>
    private static List<ServiceAgreement> Read(string where, params (string, object?)[] parameters)
    {
        if (!PriceAccess.IsStaff) return [];
        var tree = HealthSystemTree.Read();
        using var connection = Db.Open();
        var lines = Db.Query(connection, "SELECT AgreementID, LineKey, Description, Covers, Modality, UnitID, TimesPerYear, Per FROM ServiceAgreementLines ORDER BY SortOrder, ID",
            r => (Agreement: r.GetInt32(0), Line: new AgreementLine(r.Str(1) ?? string.Empty, r.Str(2) ?? string.Empty, Parse(r.Str(3), AgreementScope.Any), r.Str(4), r.Int(5), r.Int(6),
                Parse(r.Str(7), PricePer.Test)))).ToLookup(l => l.Agreement, l => l.Line);
        return Db.Query(connection, $"""
                                     SELECT a.ID, a.Title, a.SiteID, a.HealthSystemID, a.StartDate, a.EndDate, a.Renews, a.NoticeDays, a.Reference, a.Notes, COALESCE(s.SiteName, h.Name)
                                     FROM ServiceAgreements a LEFT JOIN Sites s ON s.ID = a.SiteID LEFT JOIN HealthSystems h ON h.ID = a.HealthSystemID
                                     WHERE {where} AND (s.ID IS NULL OR {LiveRecords.Site("s")})
                                     ORDER BY a.EndDate, a.Title COLLATE NOCASE
                                     """,
            r => new ServiceAgreement(r.GetInt32(0), r.Str(1) ?? string.Empty, r.Int(2), r.Int(3), r.Date(4) ?? DateTime.MinValue, r.Date(5) ?? DateTime.MinValue, r.Bool(6) ?? true,
                r.Int(7) ?? ServiceAgreement.DefaultNoticeDays, r.Str(8), r.Str(9), lines[r.GetInt32(0)].ToList(), r.Str(10) ?? "(no client)") { GroupLevel = tree.Find(r.Int(3))?.Level ?? 0 }, parameters);
    }

    /// <summary>The price list of an agreement, or null when it has none or the account may not see prices.</summary>
    public static AgreementPriceList? Prices(int agreementId)
    {
        if (!PriceAccess.CanSee()) return null;
        using var connection = Db.Open();
        var list = Db.Query(connection, "SELECT ID, Currency FROM AgreementPrices WHERE AgreementID = $a ORDER BY ID", r => (Id: r.GetInt32(0), Currency: r.Str(1)), ("$a", agreementId));
        if (list.Count == 0) return null;
        var prices = new Dictionary<string, AgreementPrice>(StringComparer.Ordinal);
        foreach (var (key, price, noTax) in Db.Query(connection, "SELECT LineKey, Price, NoTax FROM AgreementPriceLines WHERE PriceID = $p",
                     r => (r.Str(0), MoneyMath.Parse(r.Str(1)), r.Bool(2) == true), ("$p", list[0].Id)))
            if (key is not null && price is { } p) prices[key] = new AgreementPrice(p, noTax);
        return new AgreementPriceList(agreementId, list[0].Currency ?? MoneySettings.RegionCurrency(), prices);
    }

    // ------------------------------------------------------------------ write

    /// <summary>Why the agreement can't be saved, or null.</summary>
    public static string? Problem(ServiceAgreement a) =>
        string.IsNullOrWhiteSpace(a.Title) ? "Type a name for the agreement."
        : a.SiteId is null == a.HealthSystemId is null ? "Choose the client: one site or one site group."
        : a.End.Date < a.Start.Date ? "The renewal date can't be before the start date."
        : CardNumbers.IsIn(a.Notes) || CardNumbers.IsIn(a.Reference) || a.Lines.Any(l => CardNumbers.IsIn(l.Description)) ? CardNumbers.Refusal
        : a.NoticeDays is < 0 or > 730 ? "The notice period is from 0 to 730 days."
        : a.Lines.Any(l => string.IsNullOrWhiteSpace(l.Description)) ? "Every line says what it includes."
        : a.Lines.Any(l => l.Scope == AgreementScope.Unit && l.UnitId is null) ? "Choose the unit of every line that is for one unit."
        : a.Lines.Any(l => l.Scope == AgreementScope.Modality && string.IsNullOrWhiteSpace(l.Modality)) ? "Choose the modality of every line that is for a modality."
        : a.Lines.Any(l => l.TimesPerYear is < 1 or > 365) ? "How often a year is a number from 1 to 365, or empty."
        : null;

    /// <summary>Adds (Id 0) or changes an agreement, its lines and its prices in one transaction; returns its row ID.</summary>
    /// <param name="prices">The prices by line key; null leaves the stored ones as they are.</param>
    /// <param name="opened">What an editor read when it opened: a value that the user left alone stays as it is now, so a renewal that came in meanwhile is kept.</param>
    public static int Save(ServiceAgreement agreement, string currency, IReadOnlyDictionary<string, AgreementPrice>? prices, ServiceAgreement? opened = null)
    {
        PriceAccess.EnsureCanChange();
        if (opened is not null && agreement.Id != 0 && Get(agreement.Id) is { } stored) agreement = WithNewerValues(agreement, opened, stored);
        if (Problem(agreement) is { } problem) throw new ArgumentException(problem);
        if (prices is not null && !MoneyMath.IsCurrency(currency)) throw new ArgumentException("The currency is three capital letters.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var id = agreement.Id == 0 ? Insert(transaction, agreement, now) : Update(transaction, agreement, now);
        SaveLines(transaction, id, agreement);
        if (prices is not null) SavePrices(transaction, id, currency, prices.Where(p => agreement.Lines.Any(l => l.Key == p.Key)).ToDictionary(p => p.Key, p => p.Value), now);
        transaction.Commit();
        return id;
    }

    private static ServiceAgreement WithNewerValues(ServiceAgreement edited, ServiceAgreement opened, ServiceAgreement now)
    {
        T Pick<T>(Func<ServiceAgreement, T> value) => EqualityComparer<T>.Default.Equals(value(edited), value(opened)) ? value(now) : value(edited);
        return edited with
        {
            Title = Pick(a => a.Title), Start = Pick(a => a.Start), End = Pick(a => a.End), Renews = Pick(a => a.Renews), NoticeDays = Pick(a => a.NoticeDays), Reference = Pick(a => a.Reference),
            Notes = Pick(a => a.Notes), SiteId = Pick(a => (a.SiteId, a.HealthSystemId)).SiteId, HealthSystemId = Pick(a => (a.SiteId, a.HealthSystemId)).HealthSystemId,
            Lines = edited.Lines.SequenceEqual(opened.Lines) ? now.Lines : edited.Lines
        };
    }

    private static (string, object?)[] Values(ServiceAgreement a, string now) =>
    [
        ("$t", a.Title.Trim()), ("$s", a.SiteId), ("$h", a.HealthSystemId), ("$f", a.Start.ToIsoDay()), ("$e", a.End.ToIsoDay()), ("$r", a.Renews), ("$n", a.NoticeDays),
        ("$ref", a.Reference.NullIfBlank()), ("$o", a.Notes.NullIfBlank()), ("$now", now)
    ];

    private static int Insert(SqliteTransaction transaction, ServiceAgreement agreement, string now)
    {
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO ServiceAgreements (Title, SiteID, HealthSystemID, StartDate, EndDate, Renews, NoticeDays, Reference, Notes, CreatedBy, CreatedDate, ModifiedDate)
                                             VALUES ($t, $s, $h, $f, $e, $r, $n, $ref, $o, $by, $now, $now)
                                             """, [.. Values(agreement, now), ("$by", AuditTrail.CurrentUserName)]);
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, null, null, agreement.Title.Trim());
        return id;
    }

    private static int Update(SqliteTransaction transaction, ServiceAgreement agreement, string now)
    {
        var id = agreement.Id;
        var before = Db.Query(transaction, "SELECT Title, StartDate, EndDate, Renews, NoticeDays, Reference, Notes FROM ServiceAgreements WHERE ID = $id",
                         r => new[] { r.Str(0), r.Str(1), r.Str(2), r.Bool(3) == true ? "Yes" : "No", r.Int(4)?.ToString(CultureInfo.InvariantCulture), r.Str(5), r.Str(6) }, ("$id", id)).FirstOrDefault()
                     ?? throw new InvalidOperationException("This agreement no longer exists.");
        Db.Execute(transaction, """
                                UPDATE ServiceAgreements SET Title = $t, SiteID = $s, HealthSystemID = $h, StartDate = $f, EndDate = $e, Renews = $r, NoticeDays = $n, Reference = $ref, Notes = $o,
                                    ModifiedDate = $now
                                WHERE ID = $id
                                """, [.. Values(agreement, now), ("$id", id)]);
        AuditTrail.RecordChanges(transaction, Entity, Key(id),
        [
            ("Title", before[0], agreement.Title.Trim()), ("Start date", before[1], agreement.Start.ToIsoDay()), ("Renewal date", before[2], agreement.End.ToIsoDay()),
            ("Renews", before[3], agreement.Renews ? "Yes" : "No"), ("Notice (days)", before[4], agreement.NoticeDays.ToString(CultureInfo.InvariantCulture)),
            ("Reference", before[5], agreement.Reference.NullIfBlank()), ("Notes", before[6], agreement.Notes.NullIfBlank())
        ]);
        return id;
    }

    private static void SaveLines(SqliteTransaction transaction, int id, ServiceAgreement agreement)
    {
        var before = LinesText(transaction, id);
        Db.Execute(transaction, "DELETE FROM ServiceAgreementLines WHERE AgreementID = $a", ("$a", id));
        for (var i = 0; i < agreement.Lines.Count; i++)
        {
            var line = agreement.Lines[i];
            Db.Execute(transaction, "INSERT INTO ServiceAgreementLines (AgreementID, LineKey, SortOrder, Description, Covers, Modality, UnitID, TimesPerYear, Per) VALUES ($a, $k, $i, $d, $c, $m, $u, $n, $p)",
                ("$a", id), ("$k", line.Key), ("$i", i), ("$d", line.Description.Trim()), ("$c", line.Scope.ToString()), ("$m", line.Scope == AgreementScope.Modality ? line.Modality : null),
                ("$u", line.Scope == AgreementScope.Unit ? line.UnitId : null), ("$n", line.TimesPerYear), ("$p", line.Per.ToString()));
        }

        var after = LinesText(transaction, id);
        if (before != after && agreement.Id != 0) AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Changed, "Included work", before.NullIfBlank(), after.NullIfBlank());
    }

    private static void SavePrices(SqliteTransaction transaction, int agreementId, string currency, IReadOnlyDictionary<string, AgreementPrice> prices, string now)
    {
        var stored = Db.Query(transaction, "SELECT ID, Currency FROM AgreementPrices WHERE AgreementID = $a ORDER BY ID", r => (Id: (int?)r.GetInt32(0), Currency: r.Str(1)), ("$a", agreementId)).FirstOrDefault();
        if (stored.Id is null && prices.Count == 0) return;
        var before = stored.Id is null ? string.Empty
            : string.Join(';', Db.Query(transaction, "SELECT LineKey || '=' || Price || '/' || NoTax FROM AgreementPriceLines WHERE PriceID = $p ORDER BY LineKey", r => r.Str(0), ("$p", stored.Id)));
        var wanted = string.Join(';', prices.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={MoneyMath.Store(p.Value.Price)}/{(p.Value.NoTax ? 1 : 0)}"));
        if (stored.Id is not null && before == wanted && stored.Currency == currency) return;   // nothing to send again
        var list = stored.Id ?? (int)Db.Insert(transaction, "INSERT INTO AgreementPrices (AgreementID, Currency, ModifiedDate) VALUES ($a, $c, $now)", ("$a", agreementId), ("$c", currency), ("$now", now));
        Db.Execute(transaction, "UPDATE AgreementPrices SET Currency = $c, ModifiedDate = $now WHERE ID = $id", ("$c", currency), ("$now", now), ("$id", list));
        Db.Execute(transaction, "DELETE FROM AgreementPriceLines WHERE PriceID = $p", ("$p", list));
        foreach (var (key, price) in prices)
            Db.Execute(transaction, "INSERT INTO AgreementPriceLines (PriceID, LineKey, Price, NoTax) VALUES ($p, $k, $v, $n)", ("$p", list), ("$k", key), ("$v", MoneyMath.Store(price.Price)), ("$n", price.NoTax));
        AuditTrail.Record(transaction, PriceEntity, Key(list), stored.Id is null ? AuditTrail.Created : AuditTrail.Changed, "Prices", stored.Id is null ? null : "(set)", "(changed)");
    }

    /// <summary>Sets the next renewal date, after the client renewed.</summary>
    public static void Renew(int id, DateTime newEnd)
    {
        PriceAccess.EnsureCanChange();
        var agreement = Get(id) ?? throw new InvalidOperationException("This agreement no longer exists.");
        if (newEnd.Date <= agreement.End.Date) throw new ArgumentException($"The new renewal date must be after {MoneyText.Day(agreement.End)}.");
        Save(agreement with { End = newEnd.Date }, string.Empty, null);
    }

    /// <summary>Deletes an agreement with its prices. Quotes and invoices that came from it stay.</summary>
    public static void Delete(int id)
    {
        PriceAccess.EnsureCanChange();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.Query(transaction, "SELECT Title FROM ServiceAgreements WHERE ID = $id", r => r.Str(0), ("$id", id)) is not [var title, ..]) return;
        Db.Execute(transaction, "UPDATE Quotes SET AgreementID = NULL WHERE AgreementID = $id AND State = 'Draft'", ("$id", id));
        Db.Execute(transaction, "UPDATE Invoices SET AgreementID = NULL WHERE AgreementID = $id AND State = 'Draft'", ("$id", id));
        Db.Execute(transaction, "DELETE FROM AgreementPriceLines WHERE PriceID IN (SELECT ID FROM AgreementPrices WHERE AgreementID = $id)", ("$id", id));
        Db.Execute(transaction, "DELETE FROM AgreementPrices WHERE AgreementID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM ServiceAgreementLines WHERE AgreementID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM ServiceAgreements WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, "Title", title, null);
        transaction.Commit();
    }

    /// <summary>Refuses the delete of a site group that an agreement, a quote or an invoice is for. The sync service refuses it too.</summary>
    internal static void EnsureGroupFree(SqliteTransaction transaction, int groupId, string name)
    {
        if (Db.ScalarLong(transaction, """
                                       SELECT (SELECT COUNT(*) FROM ServiceAgreements WHERE HealthSystemID = $h) + (SELECT COUNT(*) FROM Quotes WHERE HealthSystemID = $h)
                                            + (SELECT COUNT(*) FROM Invoices WHERE HealthSystemID = $h)
                                       """, ("$h", groupId)) > 0)
            throw new InvalidOperationException($"The site group \"{name}\" has a service agreement, a quote or an invoice, so it can't be deleted.");
    }

    /// <summary>How many agreements, quotes and invoices hold a site in place (its delete is refused; archive it instead).</summary>
    public static long CountForSite(SqliteTransaction transaction, int siteId) =>
        Db.ScalarLong(transaction, """
                                   SELECT (SELECT COUNT(*) FROM ServiceAgreements WHERE SiteID = $s)
                                        + (SELECT COUNT(*) FROM Quotes q WHERE q.SiteID = $s OR EXISTS (SELECT 1 FROM QuoteLines l WHERE l.QuoteID = q.ID AND l.SiteID = $s))
                                        + (SELECT COUNT(*) FROM Invoices i WHERE i.SiteID = $s OR EXISTS (SELECT 1 FROM InvoiceLines l WHERE l.InvoiceID = i.ID AND l.SiteID = $s))
                                   """, ("$s", siteId));

    private static string LinesText(SqliteTransaction transaction, int id) =>
        string.Join("; ", Db.Query(transaction, "SELECT Description, TimesPerYear FROM ServiceAgreementLines WHERE AgreementID = $a ORDER BY SortOrder, ID",
            r => r.Str(0) + (r.Int(1) is { } n ? $" ({n} × a year)" : string.Empty), ("$a", id)));

    private static T Parse<T>(string? text, T none) where T : struct, Enum => Enum.TryParse<T>(text, out var value) && Enum.IsDefined(value) ? value : none;
    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
