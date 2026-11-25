using System;
using System.Globalization;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>A result a retest reads from the original test session: shown read-only, labelled with the date of that test.</summary>
public sealed class CarriedResultViewModel
{
    public CarriedResultViewModel(TestResult result, DateTime? fromDate)
    {
        Name = result.TestName;
        ResultText = $"{TestFormat.Number(result.ResultValue, result.Decimals)} {result.ResultUnit}".Trim();
        Status = result.Status ?? TestStatus.Incomplete;
        FromText = fromDate is { } date
            ? $"from the {date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)} test"
            : "from the original test";
    }

    /// <summary>The name of the test.</summary>
    public string Name { get; }

    /// <summary>The stored result with its unit.</summary>
    public string ResultText { get; }

    /// <summary>The stored result status.</summary>
    public string Status { get; }

    /// <summary>The label: "from the &lt;date&gt; test".</summary>
    public string FromText { get; }

    /// <summary>The whole line shown in the testing dialog.</summary>
    public string Text => $"{Name}: {ResultText} ({Status}), {FromText}";
}
