using System;
using System.Collections.Generic;
using Olympus.Sync.Contracts;

namespace Olympus_2.Models.Money;

/// <summary>What an agreement line covers.</summary>
public enum AgreementScope { Unit, Modality, Any }

/// <summary>What one price of a line pays for.</summary>
public enum PricePer { Test, Visit, Year }

/// <summary>One thing an agreement includes. It has no price: that is in <see cref="AgreementPriceList"/> under the same <see cref="Key"/>.</summary>
/// <param name="TimesPerYear">How often a year it is included for each unit; null: as often as needed.</param>
public sealed record AgreementLine(string Key, string Description, AgreementScope Scope, string? Modality, int? UnitId, int? TimesPerYear, PricePer Per)
{
    public static string NewKey() => SyncUid.New();

    /// <summary>"1 × a year", "as needed".</summary>
    public string FrequencyText => TimesPerYear is { } n ? $"{n} × a year" : "as needed";
}

/// <summary>Where an agreement stands today.</summary>
public enum AgreementState { NotStarted, Active, RenewsSoon, Ended }

/// <summary>A client's service agreement (Q30): what is included, how often, and when it renews.</summary>
public sealed record ServiceAgreement(
    int Id, string Title, int? SiteId, int? HealthSystemId, DateTime Start, DateTime End, bool Renews, int NoticeDays, string? Reference, string? Notes,
    IReadOnlyList<AgreementLine> Lines, string ClientName)
{
    public const int DefaultNoticeDays = 60;

    /// <summary>The level of the site group it is for (1 at the top); 0 for one site. The nearest agreement counts for a site.</summary>
    public int GroupLevel { get; init; }

    /// <summary>RenewsSoon from the day the notice period starts: <see cref="NoticeDays"/> days or less are left.</summary>
    public AgreementState StateOn(DateTime day) =>
        day.Date > End.Date ? AgreementState.Ended
        : day.Date < Start.Date ? AgreementState.NotStarted
        : DaysLeft(day) <= NoticeDays ? AgreementState.RenewsSoon
        : AgreementState.Active;

    public bool IsActiveOn(DateTime day) => day.Date >= Start.Date && day.Date <= End.Date;

    public int DaysLeft(DateTime day) => (End.Date - day.Date).Days;

    /// <summary>"Renews on 31 Dec 2026, in 16 days", "Ends today", "Ended on 1 Nov 2026".</summary>
    public string RenewalText(DateTime day)
    {
        var left = DaysLeft(day);
        if (left < 0) return $"Ended on {MoneyText.Day(End)}";
        var verb = Renews ? "Renews" : "Ends";
        return left == 0 ? $"{verb} today" : $"{verb} on {MoneyText.Day(End)}, in {left.Plural("day")}";
    }

    /// <summary>The agreement year that holds <paramref name="day"/>: counted from the start date.</summary>
    public (DateTime From, DateTime To) YearOf(DateTime day)
    {
        var years = 0;
        while (Start.Date.AddYears(years + 1) <= day.Date) years++;
        return (Start.Date.AddYears(years), Start.Date.AddYears(years + 1).AddDays(-1));
    }
}

/// <summary>The price of an agreement line.</summary>
public sealed record AgreementPrice(decimal Price, bool NoTax);

/// <summary>The prices of one agreement, by line key. Only an account with <see cref="PriceAccess"/> gets one.</summary>
public sealed record AgreementPriceList(int AgreementId, string Currency, IReadOnlyDictionary<string, AgreementPrice> Prices)
{
    public AgreementPrice? For(string? key) => key is not null && Prices.TryGetValue(key, out var price) ? price : null;
}
