using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Money;

/// <summary>A quote for work, from the prices of an agreement or typed by hand (Q92).</summary>
public sealed record Quote : MoneyDocument
{
    public DateTime QuoteDate { get; init; } = DateTime.Today;
    public DateTime? ValidUntil { get; init; }
    public DateTime? DecidedDate { get; init; }
    public string? DecidedBy { get; init; }
    public string? DecisionNote { get; init; }

    /// <summary>The day its lines became planned work; null when that was not done.</summary>
    public DateTime? PlannedDate { get; init; }

    public override string Table => MoneyTables.Quotes;
    protected override string Prefix => "Q-";

    public bool IsOpen => State == MoneyDocuments.Issued;

    public string StatusOn(DateTime day) =>
        IsDraft ? "Draft" : IsWaitingForNumber ? "Waiting for its number" : IsOpen ? ValidUntil is { } until && until.Date < day.Date ? "No longer valid" : "Issued" : State;

    protected override void AddTo(JsonObject row)
    {
        row["QuoteDate"] = QuoteDate.ToIsoDay();
        row["ValidUntil"] = ValidUntil?.ToIsoDay();
        row["DecidedDate"] = DecidedDate?.ToIsoDay();
        row["PlannedDate"] = PlannedDate?.ToIsoDay();
    }
}

/// <summary>
/// The quotes of the practice (Q92; tables <c>Quotes</c> and <c>QuoteLines</c>, synced, the same readers and writers as <see cref="Invoices"/>). A
/// draft is edited freely; an issued quote is locked and gets a number, then the client's answer. An accepted quote becomes planned work:
/// one task for each time of each line that is work, without a price, on the planning board.
/// </summary>
public static class Quotes
{
    public const string Entity = "Quote";

    /// <summary>A line of more times than this becomes one task that says how many.</summary>
    public const int MostTasksPerLine = 24;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS Quotes (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Number  INTEGER,
                                   State  TEXT NOT NULL,
                                   AgreementID  INTEGER,
                                   SiteID  INTEGER,
                                   HealthSystemID  INTEGER,
                                   ClientName  TEXT,
                                   BillTo  TEXT,
                                   Currency  TEXT NOT NULL,
                                   TaxLabel  TEXT,
                                   TaxRate  TEXT,
                                   QuoteDate  TEXT,
                                   ValidUntil  TEXT,
                                   Notes  TEXT,
                                   IssuedBy  TEXT,
                                   IssuedDate  TEXT,
                                   DecidedBy  TEXT,
                                   DecidedDate  TEXT,
                                   DecisionNote  TEXT,
                                   PlannedDate  TEXT,
                                   CreatedBy  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               CREATE TABLE IF NOT EXISTS QuoteLines (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   QuoteID  INTEGER NOT NULL,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   LineKey  TEXT,
                                   Description  TEXT,
                                   SiteID  INTEGER,
                                   UnitID  INTEGER,
                                   Modality  TEXT,
                                   Quantity  TEXT,
                                   UnitPrice  TEXT,
                                   NoTax  INTEGER NOT NULL DEFAULT 0,
                                   Amount  TEXT,
                                   TaxAmount  TEXT,
                                   IsWork  INTEGER NOT NULL DEFAULT 1);
                               CREATE INDEX IF NOT EXISTS IX_QuoteLines_Quote ON QuoteLines(QuoteID);
                               """);
    }

    // ------------------------------------------------------------------ read

    /// <summary>Every quote: the drafts, then the newest first; none for an account without <see cref="PriceAccess"/>.</summary>
    public static List<Quote> All() => Read("1 = 1");

    public static Quote? Get(int id) => Read("q.ID = $id", ("$id", id)).FirstOrDefault();

    private static List<Quote> Read(string where, params (string, object?)[] parameters)
    {
        if (!PriceAccess.CanSee()) return [];
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        return Read(transaction, where, parameters);
    }

    private static List<Quote> Read(SqliteTransaction transaction, string where, params (string, object?)[] parameters)
    {
        var lines = Db.Query(transaction, "SELECT QuoteID, Description, Quantity, UnitPrice, NoTax, SiteID, UnitID, Modality, LineKey, IsWork FROM QuoteLines ORDER BY QuoteID, SortOrder, ID",
                r => (Quote: r.GetInt32(0), Line: new MoneyLine(r.Str(1) ?? string.Empty, MoneyMath.Parse(r.Str(2)), MoneyMath.Parse(r.Str(3)), r.Bool(4) == true, null, r.Int(5), r.Int(6), r.Str(7), r.Str(8), r.Bool(9) == true)))
            .ToLookup(l => l.Quote, l => l.Line);
        return Db.Query(transaction, $"""
                                      SELECT q.ID, q.Uid, q.Number, q.State, q.AgreementID, q.SiteID, q.HealthSystemID, q.ClientName, q.BillTo, q.Currency, q.TaxLabel, q.TaxRate, q.QuoteDate, q.ValidUntil, q.Notes,
                                             q.IssuedBy, q.IssuedDate, q.DecidedBy, q.DecidedDate, q.DecisionNote, q.PlannedDate, q.ModifiedDate
                                      FROM Quotes q WHERE {where} ORDER BY q.State = 'Draft' DESC, q.QuoteDate DESC, q.Number DESC, q.ID DESC
                                      """,
            r => new Quote
            {
                Id = r.GetInt32(0), Uid = r.Str(1), Number = r.Int(2), State = r.Str(3) ?? MoneyDocuments.Draft, AgreementId = r.Int(4), SiteId = r.Int(5), HealthSystemId = r.Int(6), ClientName = r.Str(7) ?? string.Empty,
                BillTo = r.Str(8), Currency = r.Str(9) ?? "USD", TaxLabel = r.Str(10), TaxRate = MoneyMath.Parse(r.Str(11)) ?? 0m, QuoteDate = r.Date(12) ?? DateTime.Today, ValidUntil = r.Date(13), Notes = r.Str(14),
                IssuedBy = r.Str(15), IssuedDate = r.Date(16), DecidedBy = r.Str(17), DecidedDate = r.Date(18), DecisionNote = r.Str(19), PlannedDate = r.Date(20), Modified = r.Str(21), Lines = lines[r.GetInt32(0)].ToList()
            }, parameters);
    }

    /// <summary>
    /// A draft quote from an agreement: one line for each thing it includes, at the agreement's price, for one year. A line for a modality counts
    /// the client's units of it. Null without a price list or without <see cref="PriceAccess"/>.
    /// </summary>
    public static Quote? FromAgreement(ServiceAgreement agreement, DateTime today)
    {
        if (ServiceAgreements.Prices(agreement.Id) is not { } prices) return null;
        var settings = MoneySettings.Load();
        var client = MoneyClient.All().FirstOrDefault(c => c.SiteId == agreement.SiteId && c.HealthSystemId == agreement.HealthSystemId);
        var sites = client?.SiteIds() ?? [];
        var units = EquipmentManager.GetUnits().Where(u => u.SiteID is { } s && sites.Contains(s) && u.RetiredDate is null).ToList();
        var lines = new List<MoneyLine>();
        foreach (var line in agreement.Lines)
        {
            var price = prices.For(line.Key);
            var unit = line.Scope == AgreementScope.Unit ? units.FirstOrDefault(u => u.id == line.UnitId) : null;
            if (line.Scope == AgreementScope.Unit && unit is null) continue;   // the unit is gone or retired
            var count = line.Per != PricePer.Test || unit is not null ? 1
                : units.Count(u => line.Scope == AgreementScope.Any
                    ? AgreementCoverage.LineFor(agreement, u.id, u.Modality) == line
                    : string.Equals(u.Modality, line.Modality, StringComparison.OrdinalIgnoreCase) && AgreementCoverage.LineFor(agreement, u.id, u.Modality) == line);
            if (count == 0) continue;
            var times = line.Per == PricePer.Year ? 1 : count * (line.TimesPerYear ?? 1);
            lines.Add(new MoneyLine(line.Description, times, price?.Price, price?.NoTax ?? false, null, unit?.SiteID ?? agreement.SiteId, unit?.id, line.Modality, line.Key, line.Per != PricePer.Year));
        }

        return new Quote
        {
            AgreementId = agreement.Id, SiteId = agreement.SiteId, HealthSystemId = agreement.HealthSystemId, ClientName = agreement.ClientName, BillTo = client?.BillTo, Currency = prices.Currency,
            TaxLabel = settings.TaxLabel, TaxRate = settings.TaxRate, QuoteDate = today.Date, ValidUntil = today.Date.AddDays(60), Lines = lines
        };
    }

    /// <summary>A quote without lines, with the practice's currency and tax.</summary>
    public static Quote Empty(MoneyClient client, DateTime today)
    {
        var settings = MoneySettings.Load();
        return new Quote
        {
            SiteId = client.SiteId, HealthSystemId = client.HealthSystemId, ClientName = client.Name, BillTo = client.BillTo, Currency = settings.Currency, TaxLabel = settings.TaxLabel, TaxRate = settings.TaxRate,
            QuoteDate = today.Date, ValidUntil = today.Date.AddDays(60)
        };
    }

    // ------------------------------------------------------------------ write

    public static int SaveDraft(Quote quote)
    {
        PriceAccess.EnsureCanChange();
        var draft = quote with { State = MoneyDocuments.Draft, Number = null, DecidedDate = null, PlannedDate = null };
        if (draft.Problem() is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        (string, object?)[] values =
        [
            ("$a", draft.AgreementId), ("$s", draft.SiteId), ("$h", draft.HealthSystemId), ("$n", draft.ClientName.Trim()), ("$b", draft.BillTo.NullIfBlank()), ("$c", draft.Currency),
            ("$tl", draft.TaxLabel.NullIfBlank()), ("$tr", MoneyMath.Store(draft.TaxRate)), ("$d", draft.QuoteDate.ToIsoDay()), ("$v", draft.ValidUntil?.ToIsoDay()), ("$o", draft.Notes.NullIfBlank()),
            ("$now", MoneyDocumentStore.Now)
        ];
        var id = draft.Id;
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, """
                                             INSERT INTO Quotes (State, AgreementID, SiteID, HealthSystemID, ClientName, BillTo, Currency, TaxLabel, TaxRate, QuoteDate, ValidUntil, Notes, CreatedBy, CreatedDate, ModifiedDate)
                                             VALUES ('Draft', $a, $s, $h, $n, $b, $c, $tl, $tr, $d, $v, $o, $by, $now, $now)
                                             """, [.. values, ("$by", AuditTrail.CurrentUserName)]);
            AuditTrail.Record(transaction, Entity, MoneyDocumentStore.Key(id), AuditTrail.Created, null, null, $"Quote draft for {draft.ClientName.Trim()}");
        }
        else
        {
            MoneyDocumentStore.EnsureState(transaction, draft.Table, id, MoneyDocuments.Draft, "This quote is issued and locked. Withdraw it, and make a new one.", draft.Modified);
            Db.Execute(transaction, """
                                    UPDATE Quotes SET AgreementID = $a, SiteID = $s, HealthSystemID = $h, ClientName = $n, BillTo = $b, Currency = $c, TaxLabel = $tl, TaxRate = $tr, QuoteDate = $d, ValidUntil = $v,
                                        Notes = $o, ModifiedDate = $now
                                    WHERE ID = $id
                                    """, [.. values, ("$id", id)]);
        }

        Db.Execute(transaction, "DELETE FROM QuoteLines WHERE QuoteID = $id", ("$id", id));
        for (var i = 0; i < draft.Lines.Count; i++)
        {
            var line = draft.Lines[i];
            var amounts = line.Amounts(draft.TaxRate, draft.Currency);
            Db.Execute(transaction, """
                                    INSERT INTO QuoteLines (QuoteID, SortOrder, LineKey, Description, SiteID, UnitID, Modality, Quantity, UnitPrice, NoTax, Amount, TaxAmount, IsWork)
                                    VALUES ($i, $o, $k, $d, $s, $u, $m, $q, $p, $n, $a, $t, $w)
                                    """, ("$i", id), ("$o", i), ("$k", line.LineKey), ("$d", line.Description.NullIfBlank()), ("$s", line.SiteId), ("$u", line.UnitId), ("$m", line.Modality.NullIfBlank()),
                ("$q", MoneyMath.Store(line.Quantity)), ("$p", MoneyMath.Store(line.UnitPrice)), ("$n", line.NoTax), ("$a", MoneyMath.Store(amounts?.Amount)), ("$t", MoneyMath.Store(amounts?.Tax)), ("$w", line.IsWork));
        }

        transaction.Commit();
        return id;
    }

    public static void DeleteDraft(int id)
    {
        PriceAccess.EnsureCanChange();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        MoneyDocumentStore.EnsureState(transaction, MoneyTables.Quotes, id, MoneyDocuments.Draft, "An issued quote is never deleted. Withdraw it instead.");
        Db.Execute(transaction, "DELETE FROM QuoteLines WHERE QuoteID = $id", ("$id", id));
        Db.Execute(transaction, "DELETE FROM Quotes WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, MoneyDocumentStore.Key(id), AuditTrail.Deleted, "State", MoneyDocuments.Draft, null);
        transaction.Commit();
    }

    /// <summary>Issues a draft: it is locked, and gets its number here or from the sync service (<see cref="Invoices.Issue"/>).</summary>
    public static Quote Issue(int id)
    {
        PriceAccess.EnsureCanChange();
        using (var connection = Db.Open())
        {
            var joined = SyncStore.IsJoined(connection);
            using var transaction = Db.BeginWrite(connection);
            MoneyDocumentStore.EnsureState(transaction, MoneyTables.Quotes, id, MoneyDocuments.Draft, "This quote is issued already.");
            var issued = Read(transaction, "q.ID = $id", ("$id", id))[0] with { State = MoneyDocuments.Issued, IssuedDate = DateTime.Today };
            if (issued.Problem() is { } problem) throw new ArgumentException(problem);
            var numbered = issued with { Number = MoneyDocumentStore.NextNumber(transaction, joined, MoneyTables.Quotes, null, "Quote") };
            Db.Execute(transaction, "UPDATE Quotes SET State = 'Issued', Number = $n, IssuedBy = $by, IssuedDate = $d, ModifiedDate = $now WHERE ID = $id", ("$n", numbered.Number), ("$by", AuditTrail.CurrentUserName),
                ("$d", DateTime.Today.ToIsoDay()), ("$now", MoneyDocumentStore.Now), ("$id", id));
            AuditTrail.Record(transaction, Entity, MoneyDocumentStore.Key(id), AuditTrail.Changed, "State", MoneyDocuments.Draft, numbered.Number is null ? "Issued" : $"Issued {numbered.NumberText}");
            transaction.Commit();
        }

        return Get(id)!;
    }

    /// <summary>Takes an issued quote back to a draft that has no number yet, or that the sync service refused (<see cref="IsRefused"/>).</summary>
    public static void BackToDraft(int id)
    {
        PriceAccess.EnsureCanChange();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var quote = Read(transaction, "q.ID = $id", ("$id", id)).FirstOrDefault() ?? throw new InvalidOperationException("This document no longer exists.");
        if (!quote.IsOpen || (!quote.IsWaitingForNumber && !MoneyDocumentStore.IsRefused(transaction, MoneyTables.Quotes, id))) throw new ArgumentException("This quote has its number. Withdraw it, and make a new one.");
        Db.Execute(transaction, "UPDATE Quotes SET State = 'Draft', Number = NULL, IssuedBy = NULL, IssuedDate = NULL, ModifiedDate = $now WHERE ID = $id", ("$now", MoneyDocumentStore.Now), ("$id", id));
        AuditTrail.RecordChanges(transaction, Entity, MoneyDocumentStore.Key(id), [("State", quote.State, MoneyDocuments.Draft), ("Number", quote.Number is null ? null : quote.NumberText, null)]);
        transaction.Commit();
    }

    /// <summary>True when the sync service refused the issued quote, so that only this computer has it.</summary>
    public static bool IsRefused(int id) => MoneyDocumentStore.IsRefused(MoneyTables.Quotes, id);

    /// <summary>
    /// Records the client's answer, once: accepted, declined or withdrawn. An accepted quote becomes planned work in the same step: tasks without a
    /// date for <paramref name="actor"/>, whose Uids come from the quote, so the same quote accepted on two computers makes them once.
    /// Returns how many tasks were added.
    /// </summary>
    public static int Decide(int id, string state, string? note, User actor)
    {
        if (CardNumbers.IsIn(note)) throw new ArgumentException(CardNumbers.Refusal);
        PriceAccess.EnsureCanChange();
        if (state is not (MoneyDocuments.Accepted or MoneyDocuments.Declined or MoneyDocuments.Withdrawn)) throw new ArgumentException("Unknown answer.", nameof(state));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var quote = Read(transaction, "q.ID = $id", ("$id", id)).FirstOrDefault() ?? throw new InvalidOperationException("This document no longer exists.");
        if (!quote.IsOpen) throw new ArgumentException(quote.IsDraft ? "Issue the quote first." : "This quote has its answer already.");
        if (quote.Number is null) throw new ArgumentException("Wait until the quote has its number.");
        var tasks = state == MoneyDocuments.Accepted ? Plan(transaction, quote, actor) : 0;
        Db.Execute(transaction, "UPDATE Quotes SET State = $st, DecidedDate = $d, DecidedBy = $by, DecisionNote = $n, PlannedDate = $p, ModifiedDate = $now WHERE ID = $id", ("$st", state), ("$d", DateTime.Today.ToIsoDay()),
            ("$by", AuditTrail.CurrentUserName), ("$n", note.NullIfBlank()), ("$p", tasks > 0 ? DateTime.Today.ToIsoDay() : null), ("$now", MoneyDocumentStore.Now), ("$id", id));
        AuditTrail.RecordChanges(transaction, Entity, MoneyDocumentStore.Key(id), [("State", quote.State, state), ("Answer", null, note.NullIfBlank()), ("Planned work", null, tasks > 0 ? tasks.Plural("task") : null)]);
        transaction.Commit();
        return tasks;
    }

    private static int Plan(SqliteTransaction transaction, Quote quote, User actor)
    {
        var added = 0;
        for (var i = 0; i < quote.Lines.Count; i++)
        {
            var line = quote.Lines[i];
            if (!line.IsWork || line.Quantity is not { } quantity || quantity <= 0) continue;
            var whole = quantity == Math.Floor(quantity) && quantity <= MostTasksPerLine;
            var times = whole ? (int)quantity : 1;
            for (var n = 1; n <= times; n++)
            {
                var uid = SyncUid.Deterministic("CalendarTasks", $"{quote.Uid}|{i}|{n}");
                if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM CalendarTasks WHERE Uid = $u", ("$u", uid)) > 0) continue;
                CalendarTaskRepository.AddPlannedWork(transaction, new CalendarTask
                {
                    Name = times > 1 ? $"{line.Description} ({n} of {times})" : line.Description, SiteId = line.SiteId ?? quote.SiteId, UnitId = line.UnitId, IsScheduled = false, StartAt = DateTime.Now, EndAt = DateTime.Now,
                    AssignedUserId = actor.UserId ?? 0, AssignedUserName = actor.Username ?? string.Empty,
                    Description = $"From quote {quote.NumberText}, {quote.ClientName}." + (whole ? string.Empty : $" Quantity: {MoneyText.Plain(quantity)}.")
                }, uid, $"quote {quote.NumberText}", actor.UserId ?? 0);
                added++;
            }
        }

        return added;
    }
}
