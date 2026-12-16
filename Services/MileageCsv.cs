using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Data;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Money;

namespace Olympus_2.Services;

/// <summary>
/// The Mileage Export's CSV file (same quoting as <see cref="CsvWriter"/>, same layout as <see cref="BillingCsv"/>): one row per site
/// visit with travel recorded, then, after a blank line, the miles and travel time per month.
/// </summary>
public static class MileageCsv
{
    public static readonly string[] Headers =
        { "Visit date", "Site", "Start odometer", "End odometer", "Miles", "Travel time (minutes)", "Notes", "Recorded by" };

    public static readonly string[] SummaryHeaders = { "Month", "Visits", "Miles", "Travel time (minutes)" };

    public const string SummaryTitle = "Summary: miles and travel time per month";

    /// <summary>The column a mileage rate adds to both tables (Settings › Work defaults, SET.09).</summary>
    public const string AmountHeader = "Amount";

    /// <param name="rate">The exporting account's mileage rate (amount per mile); with one, both tables get an Amount column.</param>
    /// <param name="expenses">The visit expenses of the same months (Q47), as their own table below; nothing is added when there are none.</param>
    public static string Build(IReadOnlyCollection<VisitTravelEntry> rows, double? rate = null, IReadOnlyCollection<VisitExpense>? expenses = null)
    {
        var headers = rate is null ? Headers : Headers.Append(AmountHeader).ToArray();
        var builder = new StringBuilder(CsvWriter.Build(headers, rows.Select(r => WithAmount(new string?[]
        {
            r.VisitDate.ToIsoDay(), r.SiteName, Number(r.StartOdometer), Number(r.EndOdometer), Number(r.Miles), Whole(r.TravelMinutes), r.Notes, r.RecordedBy
        }, r.Miles, rate))));
        builder.AppendLine();
        builder.AppendLine(CsvWriter.Field(SummaryTitle));
        builder.Append(CsvWriter.Build(rate is null ? SummaryHeaders : SummaryHeaders.Append(AmountHeader).ToArray(), Summary(rows).Select(s => WithAmount(new string?[]
        {
            s.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), Whole(s.Visits), Number(s.Miles), Whole(s.Minutes)
        }, s.Miles, rate))));
        if (expenses is { Count: > 0 }) AddExpenses(builder, expenses);
        return builder.ToString();
    }

    public static readonly string[] ExpenseHeaders = { "Visit date", "Site", "Person", "Expense", "Amount", "Currency", "Note", "Receipt" };
    public const string ExpenseTitle = "Visit expenses", ExpenseTotalTitle = "Total expenses per person";

    /// <summary>One line for each expense, then the total of each person in each currency. Amounts are exact, in the currency's own digits.</summary>
    private static void AddExpenses(StringBuilder builder, IReadOnlyCollection<VisitExpense> expenses)
    {
        static string Amount(decimal value, string currency) => value.ToString("F" + MoneyMath.DigitsOf(currency).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        builder.AppendLine();
        builder.AppendLine(CsvWriter.Field(ExpenseTitle));
        builder.Append(CsvWriter.Build(ExpenseHeaders, expenses.OrderBy(e => e.Day).ThenBy(e => e.SiteName, StringComparer.CurrentCultureIgnoreCase).Select(e => new string?[]
        {
            e.Day.ToIsoDay(), e.SiteName, e.PersonName, e.Kind.ToString(), Amount(e.Amount, e.Currency), e.Currency, e.Note, e.HasReceipt ? "Yes" : "No"
        })));
        builder.AppendLine();
        builder.AppendLine(CsvWriter.Field(ExpenseTotalTitle));
        builder.Append(CsvWriter.Build(["Person", "Amount", "Currency"], expenses.GroupBy(e => (e.PersonName, e.Currency)).OrderBy(g => g.Key.PersonName, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Key.Currency)
            .Select(g => new string?[] { g.Key.PersonName, Amount(g.Sum(e => e.Amount), g.Key.Currency), g.Key.Currency })));
    }

    /// <summary>The expenses of the same months: the signed-in account's own, all of them for an administrator.</summary>
    public static List<VisitExpense> ReadExpenses(DateTime firstMonth, DateTime lastMonth) =>
        VisitExpenses.Between(new DateTime(firstMonth.Year, firstMonth.Month, 1), new DateTime(lastMonth.Year, lastMonth.Month, 1).AddMonths(1).AddDays(-1));

    /// <summary>The row, plus miles × rate to two decimals when there is a rate (empty without miles).</summary>
    private static string?[] WithAmount(string?[] row, double? miles, double? rate) =>
        rate is not { } r ? row : row.Append(miles is { } m ? Math.Round(m * r, 2).ToString("0.00", CultureInfo.InvariantCulture) : string.Empty).ToArray();

    /// <summary>Visits, miles and travel minutes per month, in month order (a visit without miles or time counts as 0).</summary>
    public static List<(DateTime Month, int Visits, double Miles, int Minutes)> Summary(IEnumerable<VisitTravelEntry> rows) =>
        rows.GroupBy(r => new DateTime(r.VisitDate.Year, r.VisitDate.Month, 1))
            .Select(g => (g.Key, g.Count(), Math.Round(g.Sum(r => r.Miles ?? 0), 1), g.Sum(r => r.TravelMinutes ?? 0)))
            .OrderBy(s => s.Item1)
            .ToList();

    /// <summary>"Mileage 2026-01 to 2026-03.csv" (one month: "Mileage 2026-03.csv").</summary>
    public static string FileName(DateTime firstMonth, DateTime lastMonth, string? group = null)
    {
        var first = firstMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var last = lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return (first == last ? $"Mileage {first}" : $"Mileage {first} to {last}") + (group is null ? "" : " " + GlobalConfig.SafeFileName(group, "Site group")) + ".csv";
    }

    /// <summary>The travel of the months from <paramref name="firstMonth"/> to the end of <paramref name="lastMonth"/>.</summary>
    public static List<VisitTravelEntry> Read(DateTime firstMonth, DateTime lastMonth) =>
        VisitTravel.Between(new DateTime(firstMonth.Year, firstMonth.Month, 1), new DateTime(lastMonth.Year, lastMonth.Month, 1).AddMonths(1).AddDays(-1));

    private static string Number(double? value) => value?.ToString("0.#", CultureInfo.InvariantCulture) ?? string.Empty;
    private static string Whole(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
}
