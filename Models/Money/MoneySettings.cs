using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Money;

/// <summary>
/// The practice's money settings (QoL D3): the currency, one optional tax with its label, the payment text of an invoice, the days to pay, the
/// first numbers, and whether physicists see prices. Administrators change them; they sync to staff and never reach a client account.
/// </summary>
public sealed record MoneySettings(
    string Currency,
    string? TaxLabel,
    decimal TaxRate,
    string? PaymentText,
    int PaymentDays,
    bool PhysicistsSeePrices,
    int FirstInvoiceNumber = 1,
    int FirstCreditNumber = 1,
    int FirstQuoteNumber = 1)
{
    public const string Entity = "MoneySettings";
    private const string CurrencyKey = "MoneyCurrency", TaxLabelKey = "MoneyTaxLabel", TaxRateKey = "MoneyTaxRate", PaymentTextKey = MoneyTables.PaymentTextKey, PaymentDaysKey = "MoneyPaymentDays";

    public const int DefaultPaymentDays = 30;

    /// <summary>The currencies the list offers; any other three-letter code can be typed.</summary>
    public static IReadOnlyList<string> Currencies { get; } =
        ["USD", "EUR", "GBP", "CAD", "AUD", "NZD", "CHF", "SEK", "NOK", "DKK", "PLN", "CZK", "JPY", "CNY", "INR", "SGD", "HKD", "ZAR", "MXN", "BRL", "AED", "SAR", "KWD"];

    /// <summary>True when a tax is set: a rate above zero.</summary>
    public bool HasTax => TaxRate > 0;

    public static MoneySettings Load()
    {
        using var connection = Db.Open();
        string? Get(string key) => AppSettings.Get(connection, key).NullIfBlank();
        int Number(string key, int none, int least) => int.TryParse(Get(key), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= least ? n : none;
        return new MoneySettings(
            Get(CurrencyKey) is { } c && MoneyMath.IsCurrency(c) ? c : RegionCurrency(),
            Get(TaxLabelKey), MoneyMath.Parse(Get(TaxRateKey)) is { } rate and >= 0 and <= 100 ? rate : 0m, Get(PaymentTextKey),
            Number(PaymentDaysKey, DefaultPaymentDays, 0), Get(MoneyTables.PhysicistsSeePricesKey) == "1",
            Number(MoneyTables.FirstInvoiceNumberKey, 1, 1), Number(MoneyTables.FirstCreditNumberKey, 1, 1), Number(MoneyTables.FirstQuoteNumberKey, 1, 1));
    }

    /// <summary>The currency of the computer's region, until an administrator sets the practice's.</summary>
    internal static string RegionCurrency()
    {
        try
        {
            return RegionInfo.CurrentRegion.ISOCurrencySymbol is { } code && MoneyMath.IsCurrency(code) && code is not ("XXX" or "XDR") ? code : "USD";
        }
        catch (ArgumentException)
        {
            return "USD";
        }
    }

    /// <summary>Why the settings can't be saved, or null.</summary>
    public string? Problem() =>
        !MoneyMath.IsCurrency(Currency) ? "Type the currency as three capital letters, for example USD."
        : TaxRate is < 0 or > 100 ? "The tax rate is a percentage from 0 to 100."
        : TaxRate > 0 && string.IsNullOrWhiteSpace(TaxLabel) ? "Type the name of the tax, as it must show on an invoice."
        : PaymentDays is < 0 or > 365 ? "The days to pay are from 0 to 365."
        : FirstInvoiceNumber < 1 || FirstCreditNumber < 1 || FirstQuoteNumber < 1 ? "A first number is 1 or more."
        : FirstInvoiceNumber > MoneyDocuments.LastNumber || FirstCreditNumber > MoneyDocuments.LastNumber || FirstQuoteNumber > MoneyDocuments.LastNumber ? "A first number is at most 99999999."
        : CardNumbers.IsIn(PaymentText) ? CardNumbers.Refusal
        : PaymentText is { Length: > 2000 } ? "Keep the payment text to 2000 characters."
        : null;

    /// <param name="opened">What the editor read when it opened; a value the user left alone is not written, so a newer one from another computer stays.</param>
    public void Save(MoneySettings? opened = null)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the money settings.");
        var before = Load();
        if (opened is not null)
        {
            T Pick<T>(Func<MoneySettings, T> value) => EqualityComparer<T>.Default.Equals(value(this), value(opened)) ? value(before) : value(this);
            new MoneySettings(Pick(s => s.Currency), Pick(s => s.TaxLabel), Pick(s => s.TaxRate), Pick(s => s.PaymentText), Pick(s => s.PaymentDays), Pick(s => s.PhysicistsSeePrices), Pick(s => s.FirstInvoiceNumber),
                Pick(s => s.FirstCreditNumber), Pick(s => s.FirstQuoteNumber)).Save();
            return;
        }

        if (Problem() is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);

        // A key is written only when its value changes, so nothing is sent twice.
        void Set(string key, string? value)
        {
            if (AppSettings.Get(transaction, key).NullIfBlank() != value) AppSettings.Set(transaction, key, value);
        }

        string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        Set(CurrencyKey, Currency);
        Set(TaxLabelKey, TaxLabel.NullIfBlank());
        Set(TaxRateKey, MoneyMath.Store(TaxRate));
        Set(PaymentTextKey, PaymentText.NullIfBlank());
        Set(PaymentDaysKey, N(PaymentDays));
        Set(MoneyTables.PhysicistsSeePricesKey, PhysicistsSeePrices ? "1" : "0");
        Set(MoneyTables.FirstInvoiceNumberKey, N(FirstInvoiceNumber));
        Set(MoneyTables.FirstCreditNumberKey, N(FirstCreditNumber));
        Set(MoneyTables.FirstQuoteNumberKey, N(FirstQuoteNumber));
        AuditTrail.RecordChanges(transaction, Entity, "practice",
        [
            ("Currency", before.Currency, Currency), ("Tax", Tax(before), Tax(this)), ("Days to pay", N(before.PaymentDays), N(PaymentDays)),
            ("Physicists see prices", YesNo(before.PhysicistsSeePrices), YesNo(PhysicistsSeePrices)),
            ("Payment text", before.PaymentText is null ? null : "(set)", PaymentText.NullIfBlank() is not { } text ? null : text == before.PaymentText ? "(set)" : "(changed)")
        ]);
        transaction.Commit();
    }

    private static string? Tax(MoneySettings s) => s.HasTax ? $"{s.TaxLabel} {MoneyMath.Store(s.TaxRate)}%" : null;
    private static string YesNo(bool value) => value ? "Yes" : "No";
}

/// <summary>
/// Who may read prices, quotes and invoices on this computer (QoL D3): administrators, and physicists while the practice setting allows it. Every
/// read of those tables asks here first, so the rows an administrator's run brought to a shared computer stay out of sight of the others.
/// </summary>
public static class PriceAccess
{
    public const string WriteRefusal = "Only an administrator can change agreements, prices, quotes and invoices.";

    public static bool CanSee(User? user) =>
        user is null || user.IsAdministrator || (user.CanUsePhysicistApplications && AppSettings.Get(MoneyTables.PhysicistsSeePricesKey) == "1");

    /// <summary>For the account that is signed in (nobody: start-up and tests).</summary>
    public static bool CanSee() => CanSee(GlobalConfig.currentUser);

    /// <summary>
    /// The SQL condition on <c>AuditLog</c> for what the signed-in account may read of its money entries: the history of prices, quotes and invoices
    /// only with the prices, and the history of a visit expense only when it is its own or it wrote the entry (administrators: all).
    /// </summary>
    public static string AuditFilter()
    {
        var prices = CanSee() ? "1 = 1" : $"Entity NOT IN ({string.Join(", ", MoneyTables.AuditEntitiesWithPrices.Select(e => $"'{e}'"))})";
        if (GlobalConfig.currentUser is not { IsAdministrator: false } me) return prices;
        var id = (me.UserId ?? 0).ToString(CultureInfo.InvariantCulture);   // a row ID: safe inside the SQL, and the name is read from its row
        return $"""
                {prices} AND (Entity <> '{MoneyTables.ExpenseAuditEntity}' OR UserName = (SELECT u.Username FROM Users u WHERE u.ID = {id})
                              OR EntityUid IN (SELECT x.Uid FROM VisitExpenses x WHERE x.UserID = {id}))
                """;
    }

    public static bool CanChange => GlobalConfig.currentUser is not { IsAdministrator: false };

    public static void EnsureCanChange() => ClientAccess.EnsureAdministrator(WriteRefusal);

    /// <summary>The staff check for what every staff account reads (agreements, replacement plans).</summary>
    internal static bool IsStaff => GlobalConfig.currentUser is not { CanUsePhysicistApplications: false };
}

/// <summary>How amounts and days look on screen and on paper.</summary>
public static class MoneyText
{
    /// <summary>"1,250.00 USD": the digits of the currency, and its code, so no symbol can be misread.</summary>
    public static string Amount(decimal amount, string currency) => $"{Number(amount, currency)} {currency}";

    public static string Number(decimal amount, string currency) =>
        amount.ToString("N" + MoneyMath.DigitsOf(currency).ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture);

    /// <summary>A price with more digits than the currency has (12.505 for each) is shown whole, so the line can be checked.</summary>
    public static string Price(decimal price, string currency) =>
        Math.Round(price, MoneyMath.DigitsOf(currency)) == price ? Number(price, currency) : price.ToString("#,##0.00##", CultureInfo.CurrentCulture);

    /// <summary>A quantity or a rate, without zeros that say nothing.</summary>
    public static string Plain(decimal value) => value.ToString("0.####", CultureInfo.CurrentCulture);

    /// <summary>What was typed as an amount, in the computer's own style, or null. At most 9 digits before the point and 4 after it.</summary>
    public static decimal? Read(string? typed)
    {
        var text = typed?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out var value)
            && !decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)) return null;
        return MoneyMath.Parse(MoneyMath.Store(value)) == value ? value : null;
    }

    public static string Day(DateTime? day) => day?.ToString("d MMM yyyy", CultureInfo.CurrentCulture) ?? string.Empty;
}
