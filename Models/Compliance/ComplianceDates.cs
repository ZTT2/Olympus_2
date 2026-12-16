using System;
using System.Globalization;

namespace Olympus_2.Models.Compliance;

internal static class ComplianceDates
{
    /// <summary>A day as the compliance tables store it: yyyy-MM-dd text (read back by <c>r.Date</c>).</summary>
    public static string ToIsoDay(this DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
