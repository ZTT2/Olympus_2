using System;
using System.Collections.Generic;

namespace Olympus_2.Models;

/// <summary>A unit's service status (<see cref="Units.ServiceStatus"/>). A unit with no status stored is in service.</summary>
public static class UnitServiceStatus
{
    public const string InService = "In service";
    public const string OutOfService = "Out of service";
    public const string Retired = "Retired";

    /// <summary>The choices, in the order the unit editor lists them.</summary>
    public static readonly IReadOnlyList<string> All = new[] { InService, OutOfService, Retired };

    /// <summary>The stored status as shown: one of <see cref="All"/>, In service when none is stored.</summary>
    public static string Normalize(string? status)
    {
        foreach (var s in All)
            if (string.Equals(s, status?.Trim(), StringComparison.OrdinalIgnoreCase))
                return s;
        return InService;
    }

    public static bool IsInService(string? status) => Normalize(status) == InService;

    public static bool IsRetired(string? status) => Normalize(status) == Retired;

    /// <summary>What is stored: null for In service (the default), otherwise the status.</summary>
    public static string? ToStored(string? status) => Normalize(status) is var s && s == InService ? null : s;
}
