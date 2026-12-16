using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models.Money;

/// <summary>One line of a quote or an invoice. An unfinished draft line has no price yet.</summary>
/// <param name="VisitDay">The visit the line bills (an invoice): the day, with <paramref name="SiteId"/>.</param>
/// <param name="LineKey">The agreement line the price came from.</param>
/// <param name="IsWork">A quote line that becomes planned work when the quote is accepted.</param>
public sealed record MoneyLine(string Description, decimal? Quantity, decimal? UnitPrice, bool NoTax = false, DateTime? VisitDay = null, int? SiteId = null, int? UnitId = null,
    string? Modality = null, string? LineKey = null, bool IsWork = false)
{
    /// <summary>The line's amount and tax, each rounded to the currency; null while the quantity or the price is missing.</summary>
    public (decimal Amount, decimal Tax)? Amounts(decimal taxRate, string currency) =>
        Quantity is { } q && UnitPrice is { } p ? MoneyMath.Line(q, p, NoTax, taxRate, currency) : null;
}

/// <summary>The sums of a document: each is the sum of the rounded lines.</summary>
public sealed record MoneyTotals(decimal Net, decimal Tax)
{
    public decimal Total => Net + Tax;

    public static MoneyTotals Of(IEnumerable<MoneyLine> lines, decimal taxRate, string currency)
    {
        decimal net = 0, tax = 0;
        foreach (var line in lines)
            if (line.Amounts(taxRate, currency) is { } amounts)
            {
                net += amounts.Amount;
                tax += amounts.Tax;
            }
        return new MoneyTotals(net, tax);
    }
}

/// <summary>What a quote and an invoice have in common.</summary>
public abstract record MoneyDocument
{
    public int Id { get; init; }
    public string? Uid { get; init; }

    /// <summary>Null for a draft, and for an issued document that waits for the sync service to give its number.</summary>
    public int? Number { get; init; }

    public string State { get; init; } = MoneyDocuments.Draft;
    public int? AgreementId { get; init; }
    public int? SiteId { get; init; }
    public int? HealthSystemId { get; init; }
    public string ClientName { get; init; } = string.Empty;
    public string? BillTo { get; init; }
    public string Currency { get; init; } = "USD";
    public string? TaxLabel { get; init; }
    public decimal TaxRate { get; init; }
    public string? Notes { get; init; }
    public string? IssuedBy { get; init; }
    public DateTime? IssuedDate { get; init; }

    /// <summary>When the stored row changed last: an editor saves only over the version it opened.</summary>
    public string? Modified { get; init; }

    public IReadOnlyList<MoneyLine> Lines { get; init; } = [];

    public abstract string Table { get; }
    protected abstract string Prefix { get; }

    public bool IsDraft => State == MoneyDocuments.Draft;

    /// <summary>Issued here, but the sync service has not given the number yet: it still reads as a draft, and nothing goes to the client.</summary>
    public bool IsWaitingForNumber => !IsDraft && Number is null;

    public MoneyTotals Totals => MoneyTotals.Of(Lines, TaxRate, Currency);

    /// <summary>"INV-0042", or "Draft" until the number is final.</summary>
    public string NumberText => Number is { } n ? Prefix + n.ToString("0000", CultureInfo.InvariantCulture) : "Draft";

    /// <summary>The columns this kind of document has beside the shared ones, for the rules both sides share.</summary>
    protected abstract void AddTo(JsonObject row);

    /// <summary>The document as it would be sent: what <see cref="MoneyDocuments.Problem"/> judges, here and on the sync service.</summary>
    internal JsonObject ToPayload()
    {
        var row = new JsonObject
        {
            ["State"] = State, ["Number"] = Number, ["ClientName"] = ClientName.NullIfBlank(), ["BillTo"] = BillTo.NullIfBlank(), ["Currency"] = Currency, ["TaxRate"] = MoneyMath.Store(TaxRate), ["IssuedDate"] = IssuedDate?.ToIsoDay(), ["Notes"] = Notes.NullIfBlank()
        };
        AddTo(row);
        var lines = new JsonArray();
        foreach (var line in Lines)
        {
            var amounts = line.Amounts(TaxRate, Currency);
            lines.Add(new JsonObject
            {
                ["Description"] = line.Description, ["Quantity"] = MoneyMath.Store(line.Quantity), ["UnitPrice"] = MoneyMath.Store(line.UnitPrice), ["NoTax"] = line.NoTax ? 1 : 0,
                ["Amount"] = MoneyMath.Store(amounts?.Amount), ["TaxAmount"] = MoneyMath.Store(amounts?.Tax), ["VisitDate"] = line.VisitDay?.ToIsoDay(), ["SiteID"] = Link(line.SiteId)
            });
        }

        return new JsonObject { ["row"] = row, ["children"] = new JsonObject { [MoneyDocuments.LinesOf(Table)] = lines } };
    }

    /// <summary>A link of the payload. The rules look only at whether there is one and which are the same, so the row ID does.</summary>
    protected static JsonNode? Link(int? id) => id is { } i ? new JsonObject { ["uid"] = i.ToString(CultureInfo.InvariantCulture) } : null;

    /// <summary>Why the document can't be as it is, or null.</summary>
    public string? Problem() => MoneyDocuments.Problem(Table, ToPayload());
}

/// <summary>The database work a quote and an invoice share.</summary>
internal static class MoneyDocumentStore
{
    public const string ChangedElsewhere = "This draft changed on another computer after you opened it. Open it again, then make your change.";

    /// <summary>
    /// The number of a document issued now: the next of its series on a computer that works alone. A computer that syncs leaves it empty: only the
    /// sync service gives numbers then, so two computers never give the same one.
    /// </summary>
    /// <param name="joined"><see cref="SyncStore.IsJoined"/>, read before the transaction.</param>
    public static int? NextNumber(SqliteTransaction transaction, bool joined, string table, string? kind, string series)
    {
        if (joined) return null;
        var highest = Db.ScalarLong(transaction, $"SELECT COALESCE(MAX(Number), 0) FROM {table}{(kind is null ? string.Empty : " WHERE Kind = $k")}", kind is null ? [] : [("$k", kind)]);
        var first = int.TryParse(AppSettings.Get(transaction, MoneyDocuments.FirstNumberKey(series)), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and <= MoneyDocuments.LastNumber ? n : 1;
        var next = Math.Max(first, highest + 1);
        return next <= MoneyDocuments.LastNumber ? (int)next : throw new InvalidOperationException("This series has no number left.");
    }

    /// <summary>
    /// True when the sync service refused the issued document for its number or its visit and has no issued version of it: it exists on this computer only,
    /// so it may go back to a draft, also when it has a number (a service restored from a backup gave that number to another one).
    /// </summary>
    public static bool IsRefused(SqliteTransaction transaction, string table, int id) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SyncOutbox'") > 0
        && Db.ScalarLong(transaction, $"SELECT COUNT(*) FROM SyncOutbox o JOIN {table} d ON d.Uid = o.RowUid WHERE d.ID = $id AND d.State = 'Issued' AND o.TableName = '{table}' " +
                                      $"AND o.State = 'Blocked' AND o.BlockReason IN ('{ChangeReason.Duplicate}', '{ChangeReason.NumberTooHigh}')", ("$id", id)) > 0;

    /// <summary><see cref="IsRefused(SqliteTransaction, string, int)"/> for a page.</summary>
    public static bool IsRefused(string table, int id)
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        return IsRefused(transaction, table, id);
    }

    public static string Now => DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

    public static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Refuses a change of a row that is gone, is in another state, or (a draft) changed since it was opened.</summary>
    public static void EnsureState(SqliteTransaction transaction, string table, int id, string state, string refusal, string? opened = null)
    {
        if (Db.Query(transaction, $"SELECT State, ModifiedDate FROM {table} WHERE ID = $id", r => (State: r.Str(0), Modified: r.Str(1)), ("$id", id)) is not [var stored, ..])
            throw new InvalidOperationException("This document no longer exists.");
        if (stored.State != state) throw new InvalidOperationException(refusal);
        if (opened is not null && stored.Modified != opened) throw new InvalidOperationException(ChangedElsewhere);
    }
}
