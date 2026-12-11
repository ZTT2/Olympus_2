using System;
using System.Collections.Generic;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The unit register's fleet filters (EQM.08, EQM.13): the Age chip's bands (from the install date, else the manufacture date) and
/// the Warranty or contract chip's choices. Pure, so the bands are tested on their own.
/// </summary>
public static class RegisterFleetFilters
{
    public const string AgeUnder5 = "Under 5 years", Age5 = "5 years or more", Age10 = "10 years or more", Age12 = "12 years or more",
        Age15 = "15 years or more";

    public static IReadOnlyList<string> AgeOptions { get; } = [AgeUnder5, Age5, Age10, Age12, Age15];

    /// <summary>How many days ahead "ends soon" looks for a warranty or service contract.</summary>
    public const int EndsSoonDays = 90;

    public const string EndsSoon = "Ends in 90 days", WarrantyEnded = "Warranty ended", ContractEnded = "Contract ended",
        UnderWarranty = "Under warranty", UnderContract = "Under contract";

    public static IReadOnlyList<string> CoverOptions { get; } = [EndsSoon, UnderWarranty, UnderContract, WarrantyEnded, ContractEnded];

    /// <summary>True when a unit of <paramref name="years"/> (null: unknown age, which matches no band) is in the band.</summary>
    public static bool AgeMatches(int? years, string band) => years is { } y && band switch
    {
        AgeUnder5 => y < 5,
        Age5 => y >= 5,
        Age10 => y >= 10,
        Age12 => y >= 12,
        Age15 => y >= 15,
        _ => true
    };

    /// <summary>True when the unit's warranty or service contract end date fits the choice on <paramref name="today"/>.</summary>
    public static bool CoverMatches(Units unit, string choice, DateTime today)
    {
        var day = today.Date;
        static bool Soon(DateTime? end, DateTime d) => end is { } e && e.Date >= d && e.Date <= d.AddDays(EndsSoonDays);
        return choice switch
        {
            EndsSoon => Soon(unit.WarrantyEndDate, day) || Soon(unit.ServiceContractEndDate, day),
            UnderWarranty => unit.WarrantyEndDate is { } w && w.Date >= day,
            UnderContract => unit.ServiceContractEndDate is { } c && c.Date >= day,
            WarrantyEnded => unit.WarrantyEndDate is { } w2 && w2.Date < day,
            ContractEnded => unit.ServiceContractEndDate is { } c2 && c2.Date < day,
            _ => true
        };
    }
}
