using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Money;

/// <summary>
/// The invoices and credit notes of the practice (Q93; tables <c>Invoices</c> and <c>InvoiceLines</c>, synced, administrators and the staff they
/// let see prices). A draft is edited and deleted freely. An issued one is locked: it gets a number, its sent day and its payment mark, or it is
/// voided with a reason; a correction is a credit note. A visit is on one invoice only, and an archived site gets no new line. Olympus sends
/// nothing and takes no payment. The audit trail names the document and what was done, never an amount.
/// </summary>
public static class Invoices
{
    public const string Entity = "Invoice";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS Invoices (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Kind  TEXT NOT NULL,
                                   Number  INTEGER,
                                   State  TEXT NOT NULL,
                                   CreditsID  INTEGER,
                                   AgreementID  INTEGER,
                                   SiteID  INTEGER,
                                   HealthSystemID  INTEGER,
                                   ClientName  TEXT,
                                   BillTo  TEXT,
                                   Currency  TEXT NOT NULL,
                                   TaxLabel  TEXT,
                                   TaxRate  TEXT,
                                   InvoiceDate  TEXT,
                                   DueDate  TEXT,
                                   PaymentText  TEXT,
                                   Notes  TEXT,
                                   Reason  TEXT,
                                   IssuedBy  TEXT,
                                   IssuedDate  TEXT,
                                   SentDate  TEXT,
                                   PaidDate  TEXT,
                                   PaidReference  TEXT,
                                   VoidedBy  TEXT,
                                   VoidedDate  TEXT,
                                   VoidReason  TEXT,
                                   CreatedBy  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_Invoices_Credits ON Invoices(CreditsID);
                               CREATE TABLE IF NOT EXISTS InvoiceLines (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   InvoiceID  INTEGER NOT NULL,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   VisitDate  TEXT,
                                   SiteID  INTEGER,
                                   Description  TEXT,
                                   Quantity  TEXT,
                                   UnitPrice  TEXT,
                                   NoTax  INTEGER NOT NULL DEFAULT 0,
                                   Amount  TEXT,
                                   TaxAmount  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_InvoiceLines_Invoice ON InvoiceLines(InvoiceID);
                               CREATE INDEX IF NOT EXISTS IX_InvoiceLines_Visit ON InvoiceLines(SiteID, VisitDate);
                               """);
    }

    // ------------------------------------------------------------------ read

    /// <summary>Every invoice and credit note: the drafts, then the newest first; none for an account without <see cref="PriceAccess"/>.</summary>
    public static List<Invoice> All() => Read("1 = 1");

    public static Invoice? Get(int id) => Read("i.ID = $id", ("$id", id)).FirstOrDefault();

    private static List<Invoice> Read(string where, params (string, object?)[] parameters)
    {
        if (!PriceAccess.CanSee()) return [];
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        return Read(transaction, where, parameters);
    }

    private static List<Invoice> Read(SqliteTransaction transaction, string where, params (string, object?)[] parameters)
    {
        var lines = Db.Query(transaction, "SELECT InvoiceID, Description, Quantity, UnitPrice, NoTax, VisitDate, SiteID FROM InvoiceLines ORDER BY InvoiceID, SortOrder, ID",
                r => (Invoice: r.GetInt32(0), Line: new MoneyLine(r.Str(1) ?? string.Empty, MoneyMath.Parse(r.Str(2)), MoneyMath.Parse(r.Str(3)), r.Bool(4) == true, r.Date(5), r.Int(6))))
            .ToLookup(l => l.Invoice, l => l.Line);
        var credits = Db.Query(transaction, """
                                            SELECT c.CreditsID, l.Amount, l.TaxAmount FROM Invoices c JOIN InvoiceLines l ON l.InvoiceID = c.ID
                                            WHERE c.Kind = 'Credit' AND c.State = 'Issued' AND c.CreditsID IS NOT NULL
                                            """, r => (Invoice: r.GetInt32(0), Sum: Sum(r.Str(1), r.Str(2)))).GroupBy(c => c.Invoice).ToDictionary(g => g.Key, g => g.Sum(c => c.Sum));
        return Db.Query(transaction, $"""
                                      SELECT i.ID, i.Uid, i.Kind, i.Number, i.State, i.CreditsID, i.AgreementID, i.SiteID, i.HealthSystemID, i.ClientName, i.BillTo, i.Currency, i.TaxLabel, i.TaxRate,
                                             i.InvoiceDate, i.DueDate, i.PaymentText, i.Notes, i.Reason, i.IssuedBy, i.IssuedDate, i.SentDate, i.PaidDate, i.PaidReference, i.VoidedBy, i.VoidedDate,
                                             i.VoidReason, o.Number, i.ModifiedDate
                                      FROM Invoices i LEFT JOIN Invoices o ON o.ID = i.CreditsID WHERE {where}
                                      ORDER BY i.State = 'Draft' DESC, i.InvoiceDate DESC, i.Number DESC, i.ID DESC
                                      """,
            r => new Invoice
            {
                Id = r.GetInt32(0), Uid = r.Str(1), Kind = r.Str(2) ?? MoneyDocuments.InvoiceKind, Number = r.Int(3), State = r.Str(4) ?? MoneyDocuments.Draft, CreditsId = r.Int(5), AgreementId = r.Int(6),
                SiteId = r.Int(7), HealthSystemId = r.Int(8), ClientName = r.Str(9) ?? string.Empty, BillTo = r.Str(10), Currency = r.Str(11) ?? "USD", TaxLabel = r.Str(12), TaxRate = MoneyMath.Parse(r.Str(13)) ?? 0m,
                InvoiceDate = r.Date(14) ?? DateTime.Today, DueDate = r.Date(15), PaymentText = r.Str(16), Notes = r.Str(17), Reason = r.Str(18), IssuedBy = r.Str(19), IssuedDate = r.Date(20), SentDate = r.Date(21),
                PaidDate = r.Date(22), PaidReference = r.Str(23), VoidedBy = r.Str(24), VoidedDate = r.Date(25), VoidReason = r.Str(26), CreditsNumber = r.Int(27), Modified = r.Str(28),
                Credited = credits.GetValueOrDefault(r.GetInt32(0)), Lines = lines[r.GetInt32(0)].ToList()
            }, parameters);
    }

    private static decimal Sum(string? amount, string? tax) => (MoneyMath.Parse(amount) ?? 0m) + (MoneyMath.Parse(tax) ?? 0m);

    /// <summary>
    /// The visits that are on an invoice, each with that invoice's row ID: a draft counts, a void one and one credited in full do not. Read without
    /// <see cref="PriceAccess"/>: it says only which visits are billed.
    /// </summary>
    public static Dictionary<(int SiteId, DateTime Day), int> BilledVisits(SqliteConnection connection)
    {
        if (!Db.TableExists(connection, MoneyTables.Invoices)) return [];
        var all = Db.Query(connection, "SELECT i.ID, i.Kind, i.State, i.CreditsID, l.Amount, l.TaxAmount, l.VisitDate, l.SiteID FROM Invoices i JOIN InvoiceLines l ON l.InvoiceID = i.ID",
            r => (Id: r.GetInt32(0), Kind: r.Str(1), State: r.Str(2), Credits: r.Int(3), Sum: Sum(r.Str(4), r.Str(5)), Day: r.Date(6), Site: r.Int(7)));
        var credited = all.Where(t => t is { Kind: MoneyDocuments.CreditKind, State: MoneyDocuments.Issued, Credits: not null }).GroupBy(t => t.Credits!.Value).ToDictionary(g => g.Key, g => g.Sum(t => t.Sum));
        var billed = new Dictionary<(int, DateTime), int>();
        foreach (var invoice in all.Where(t => t.Kind == MoneyDocuments.InvoiceKind && t.State != MoneyDocuments.Void).GroupBy(t => t.Id))
        {
            if (credited.TryGetValue(invoice.Key, out var back) && back >= invoice.Sum(t => t.Sum)) continue;
            foreach (var line in invoice)
                if (line is { Day: { } day, Site: { } site }) billed.TryAdd((site, day.Date), invoice.Key);
        }

        return billed;
    }

    // ------------------------------------------------------------------ drafts

    /// <summary>Adds (Id 0) or changes a draft; returns its row ID. A visit that is on another invoice is refused.</summary>
    public static int SaveDraft(Invoice invoice)
    {
        PriceAccess.EnsureCanChange();
        var draft = invoice with { State = MoneyDocuments.Draft, Number = null, SentDate = null, PaidDate = null, VoidedDate = null };
        if (draft.Problem() is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        var billed = BilledVisits(connection);
        using var transaction = Db.BeginWrite(connection);
        EnsureVisitsCanBeBilled(transaction, draft, billed);
        (string, object?)[] values =
        [
            ("$kind", draft.Kind), ("$credits", draft.CreditsId), ("$a", draft.AgreementId), ("$s", draft.SiteId), ("$h", draft.HealthSystemId), ("$n", draft.ClientName.Trim()), ("$b", draft.BillTo.NullIfBlank()),
            ("$c", draft.Currency), ("$tl", draft.TaxLabel.NullIfBlank()), ("$tr", MoneyMath.Store(draft.TaxRate)), ("$d", draft.InvoiceDate.ToIsoDay()), ("$due", draft.DueDate?.ToIsoDay()),
            ("$p", draft.PaymentText.NullIfBlank()), ("$o", draft.Notes.NullIfBlank()), ("$r", draft.Reason.NullIfBlank()), ("$now", MoneyDocumentStore.Now)
        ];
        var id = draft.Id;
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, """
                                             INSERT INTO Invoices (Kind, State, CreditsID, AgreementID, SiteID, HealthSystemID, ClientName, BillTo, Currency, TaxLabel, TaxRate, InvoiceDate, DueDate, PaymentText,
                                                 Notes, Reason, CreatedBy, CreatedDate, ModifiedDate)
                                             VALUES ($kind, 'Draft', $credits, $a, $s, $h, $n, $b, $c, $tl, $tr, $d, $due, $p, $o, $r, $by, $now, $now)
                                             """, [.. values, ("$by", AuditTrail.CurrentUserName)]);
            AuditTrail.Record(transaction, Entity, MoneyDocumentStore.Key(id), AuditTrail.Created, null, null, $"{draft.KindText} draft for {draft.ClientName.Trim()}");
        }
        else
        {
            MoneyDocumentStore.EnsureState(transaction, draft.Table, id, MoneyDocuments.Draft, "This document is issued and locked. Correct it with a credit note, or void it.", draft.Modified);
            Db.Execute(transaction, """
                                    UPDATE Invoices SET Kind = $kind, CreditsID = $credits, AgreementID = $a, SiteID = $s, HealthSystemID = $h, ClientName = $n, BillTo = $b, Currency = $c, TaxLabel = $tl,
                                        TaxRate = $tr, InvoiceDate = $d, DueDate = $due, PaymentText = $p, Notes = $o, Reason = $r, ModifiedDate = $now
                                    WHERE ID = $id
                                    """, [.. values, ("$id", id)]);
        }

        Db.Execute(transaction, "DELETE FROM InvoiceLines WHERE InvoiceID = $id", ("$id", id));
        for (var i = 0; i < draft.Lines.Count; i++)
        {
            var line = draft.Lines[i];
            var amounts = line.Amounts(draft.TaxRate, draft.Currency);
            Db.Execute(transaction, """
                                    INSERT INTO InvoiceLines (InvoiceID, SortOrder, VisitDate, SiteID, Description, Quantity, UnitPrice, NoTax, Amount, TaxAmount) VALUES ($i, $o, $v, $s, $d, $q, $p, $n, $a, $t)
                                    """, ("$i", id), ("$o", i), ("$v", line.VisitDay?.ToIsoDay()), ("$s", line.VisitDay is null ? null : line.SiteId), ("$d", line.Description.NullIfBlank()),
                ("$q", MoneyMath.Store(line.Quantity)), ("$p", MoneyMath.Store(line.UnitPrice)), ("$n", line.NoTax), ("$a", MoneyMath.Store(amounts?.Amount)), ("$t", MoneyMath.Store(amounts?.Tax)));
        }

        transaction.Commit();
        return id;
    }

    /// <summary>Deletes a draft: it has no number, so nothing is missing from the series. An issued document is never deleted.</summary>
    public static void DeleteDraft(int id)
    {
        PriceAccess.EnsureCanChange();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        MoneyDocumentStore.EnsureState(transaction, MoneyTables.Invoices, id, MoneyDocuments.Draft, "An issued document is never deleted. Void it with a reason instead.");
        Db.Execute(transaction, "DELETE FROM InvoiceLines WHERE InvoiceID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM Invoices WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, MoneyDocumentStore.Key(id), AuditTrail.Deleted, "State", MoneyDocuments.Draft, null);
        transaction.Commit();
    }

    // ------------------------------------------------------------------ issued

    /// <summary>
    /// Issues a draft: from now on it is locked. On a computer that works alone it gets its number at once; on one that syncs, when the sync
    /// service accepts it.
    /// </summary>
    public static Invoice Issue(int id)
    {
        PriceAccess.EnsureCanChange();
        using (var connection = Db.Open())
        {
            var billed = BilledVisits(connection);
            var joined = SyncStore.IsJoined(connection);
            using var transaction = Db.BeginWrite(connection);
            MoneyDocumentStore.EnsureState(transaction, MoneyTables.Invoices, id, MoneyDocuments.Draft, "This document is issued already.");
            var draft = Read(transaction, "i.ID = $id", ("$id", id))[0];
            var issued = draft with { State = MoneyDocuments.Issued, IssuedDate = DateTime.Today };
            if (issued.Problem() is { } problem) throw new ArgumentException(problem);
            EnsureVisitsCanBeBilled(transaction, draft, billed);
            if (draft.CreditsId is { } credits)
            {
                var invoice = Read(transaction, "i.ID = $id", ("$id", credits)).FirstOrDefault();
                if (invoice is not { State: MoneyDocuments.Issued, Number: not null }) throw new ArgumentException("The invoice of this credit note is not issued.");
                if (invoice.Credited + issued.Totals.Total > invoice.Totals.Total)
                    throw new ArgumentException($"The credit is more than is left of {invoice.NumberText}: {MoneyText.Amount(invoice.Totals.Total - invoice.Credited, invoice.Currency)}.");
            }

            var numbered = issued with { Number = MoneyDocumentStore.NextNumber(transaction, joined, MoneyTables.Invoices, draft.Kind, draft.Kind) };
            Db.Execute(transaction, "UPDATE Invoices SET State = 'Issued', Number = $n, IssuedBy = $by, IssuedDate = $d, ModifiedDate = $now WHERE ID = $id", ("$n", numbered.Number),
                ("$by", AuditTrail.CurrentUserName), ("$d", DateTime.Today.ToIsoDay()), ("$now", MoneyDocumentStore.Now), ("$id", id));
            AuditTrail.Record(transaction, Entity, MoneyDocumentStore.Key(id), AuditTrail.Changed, "State", MoneyDocuments.Draft, numbered.Number is null ? "Issued" : $"Issued {numbered.NumberText}");
            transaction.Commit();
        }

        return Get(id)!;
    }

    /// <summary>Takes an issued document back to a draft that has no number yet, or that the sync service refused (<see cref="IsRefused"/>).</summary>
    public static void BackToDraft(int id) =>
        Change(id, "UPDATE Invoices SET State = 'Draft', Number = NULL, IssuedBy = NULL, IssuedDate = NULL, SentDate = NULL, PaidDate = NULL, PaidReference = NULL, ModifiedDate = $now WHERE ID = $id",
            "State", MoneyDocuments.Draft, i => i.IsWaitingForNumber || IsRefused(id) ? null : "This document has its number. Correct it with a credit note, or void it.",
            i => [("Number", i.Number is null ? null : i.NumberText, null), ("Sent", i.SentDate?.ToIsoDay(), null), ("Paid", i.PaidDate?.ToIsoDay(), null), ("Paid reference", i.PaidReference, null)]);

    /// <summary>True when the sync service refused the issued document, so that only this computer has it.</summary>
    public static bool IsRefused(int id) => MoneyDocumentStore.IsRefused(MoneyTables.Invoices, id);

    /// <summary>Marks the day the document went to the client; null takes the mark off. Olympus sends nothing itself.</summary>
    public static void MarkSent(int id, DateTime? day) =>
        Change(id, "UPDATE Invoices SET SentDate = $v, ModifiedDate = $now WHERE ID = $id", "Sent", day?.ToIsoDay(),
            i => i.Number is null ? "Wait until the document has its number, then send it." : i.IsVoid ? "A void document is not sent." : null, ("$v", day?.ToIsoDay()));

    /// <summary>Marks an invoice paid on a day with a reference; a null day takes the mark off. The reference is never a card or account number.</summary>
    public static void MarkPaid(int id, DateTime? day, string? reference)
    {
        if (CardNumbers.IsIn(reference)) throw new ArgumentException(CardNumbers.Refusal);
        Change(id, "UPDATE Invoices SET PaidDate = $v, PaidReference = $r, ModifiedDate = $now WHERE ID = $id", "Paid", day?.ToIsoDay(),
            i => i.IsCredit ? "A credit note is not paid." : i.Number is null || i.IsVoid ? "Only an issued invoice is marked paid." : null, ("$v", day?.ToIsoDay()), ("$r", day is null ? null : reference.NullIfBlank()));
    }

    /// <summary>Voids an issued document: its number stays in the series, with the reason. Its visits can be invoiced again.</summary>
    public static void Void(int id, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Type why the document is void.");
        if (CardNumbers.IsIn(reason)) throw new ArgumentException(CardNumbers.Refusal);
        Change(id, "UPDATE Invoices SET State = 'Void', VoidedDate = $d, VoidedBy = $by, VoidReason = $r, ModifiedDate = $now WHERE ID = $id", "State", $"Void: {reason.Trim()}",
            i => i.IsDraft ? "Delete the draft instead." : i.IsVoid ? "This document is void already." : i.IsWaitingForNumber ? "This document has no number yet. Take it back to a draft instead."
                : i.IsPaid ? "A paid invoice is not voided. Make a credit note." : i.Credited > 0 ? "This invoice has a credit note, so it is not voided." : null,
            ("$d", DateTime.Today.ToIsoDay()), ("$by", AuditTrail.CurrentUserName), ("$r", reason.Trim()));
    }

    /// <summary>Changes the marks of one document from what is stored now, never from what a page read earlier.</summary>
    private static void Change(int id, string sql, string field, string? value, Func<Invoice, string?> refusal, params (string, object?)[] parameters) =>
        Change(id, sql, field, value, refusal, _ => [], parameters);

    /// <param name="taken">What the change takes off besides <paramref name="field"/>, for the audit trail.</param>
    private static void Change(int id, string sql, string field, string? value, Func<Invoice, string?> refusal, Func<Invoice, IEnumerable<(string Field, string? Old, string? New)>> taken, params (string, object?)[] parameters)
    {
        PriceAccess.EnsureCanChange();
        using var connection = Db.Open();
        var billed = BilledVisits(connection);
        using var transaction = Db.BeginWrite(connection);
        var invoice = Read(transaction, "i.ID = $id", ("$id", id)).FirstOrDefault() ?? throw new InvalidOperationException("This document no longer exists.");
        if (refusal(invoice) is { } no) throw new ArgumentException(no);
        // Without a credit note its invoice bills its visits again: not while another invoice has them.
        if (invoice is { IsCredit: true, CreditsId: { } credits } && sql.Contains("'Void'", StringComparison.Ordinal) && Read(transaction, "i.ID = $id", ("$id", credits)) is [var credited, ..])
            EnsureVisitsCanBeBilled(transaction, credited, billed);
        Db.Execute(transaction, sql, [.. parameters, ("$id", id), ("$now", MoneyDocumentStore.Now)]);
        var before = field switch { "Sent" => invoice.SentDate?.ToIsoDay(), "Paid" => invoice.PaidDate?.ToIsoDay(), _ => invoice.State };
        AuditTrail.RecordChanges(transaction, Entity, MoneyDocumentStore.Key(id), [(field, before, value), .. taken(invoice)]);
        transaction.Commit();
    }

    /// <summary>A visit is on one invoice only, and an archived site gets no line it does not have already (Q75). The sync service has the same rules.</summary>
    private static void EnsureVisitsCanBeBilled(SqliteTransaction transaction, Invoice invoice, Dictionary<(int, DateTime), int> billed)
    {
        if (invoice.IsCredit) return;
        var visits = invoice.Lines.Where(l => l is { VisitDay: not null, SiteId: not null }).Select(l => (Site: l.SiteId!.Value, Day: l.VisitDay!.Value.Date)).Distinct().ToList();
        if (visits.Count == 0) return;
        foreach (var visit in visits)
            if (billed.TryGetValue(visit, out var other) && other != invoice.Id)
                throw new ArgumentException($"The visit of {MoneyText.Day(visit.Day)} is on another invoice already. A visit is on one invoice only.");
        var known = Db.Query(transaction, "SELECT SiteID, VisitDate FROM InvoiceLines WHERE InvoiceID = $i AND VisitDate IS NOT NULL", r => (r.Int(0) ?? 0, r.Date(1)?.Date ?? default), ("$i", invoice.Id)).ToHashSet();
        var archived = Db.Query(transaction, "SELECT ID, SiteName FROM Sites WHERE ArchivedDate IS NOT NULL", r => (Id: r.GetInt32(0), Name: r.Str(1))).ToDictionary(s => s.Id, s => s.Name);
        foreach (var visit in visits)
            if (!known.Contains(visit) && archived.TryGetValue(visit.Site, out var name))
                throw new ArgumentException($"{name} is archived. Restore the site before you bill a visit there.");
    }
}
