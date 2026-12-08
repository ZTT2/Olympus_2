using System;
using System.Globalization;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One test on the Reference Comparisons tab: this unit's average against the model's.</summary>
public sealed record ComparisonRow(TestAverage Unit, TestAverage Fleet)
{
    public string TestId => Fleet.TestId;
    public string TestName => Fleet.TestName;
    public string DisplayName => Fleet.DisplayName;
    public string LimitText => Fleet.LimitText;
    public string UnitMean => Unit.IsNumeric ? Unit.MeanText : "—";
    public string FleetMean => Fleet.IsNumeric ? Fleet.MeanText : "—";
    public string FleetSd => Fleet.IsNumeric ? Fleet.StandardDeviationText : "—";
    public string UnitPassRate => Unit.PassRateText;
    public string FleetPassRate => Fleet.PassRateText;
    public double? ZScore => TestStatistics.ZScore(Unit.Mean, Fleet);

    public string DifferenceText => Unit.Mean is { } u && Fleet.Mean is { } f
        ? (u - f >= 0 ? "+" : "−") + TestFormat.Number(Math.Abs(u - f), Fleet.Decimals) +
          (ZScore is { } z ? $" ({z.ToString("+0.0;−0.0;0.0", CultureInfo.CurrentCulture)} SD)" : "")
        : "—";

    /// <summary>The unit's average is 2 or more standard deviations from the model's.</summary>
    public bool IsUnusual => ZScore is { } z && Math.Abs(z) >= 2;

    public string Flag => IsUnusual ? "Unusual" : "";
}
