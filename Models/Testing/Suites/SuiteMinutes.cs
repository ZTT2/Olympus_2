using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>How long a suite takes on a visit (SUI.16): the minutes set on its tests plus, for groups without them, the learnt time.</summary>
/// <param name="Minutes">The estimate in minutes; 0 when nothing is known.</param>
/// <param name="SetTests">How many tests have typical minutes set.</param>
/// <param name="LearntGroups">How many groups were filled from the learnt (measured) time.</param>
public sealed record SuiteTimeEstimate(double Minutes, int SetTests, int LearntGroups)
{
    /// <summary>True when anything is known.</summary>
    public bool HasEstimate => Minutes > 0;

    /// <summary>"about 4.5 h" or "about 45 min"; empty without an estimate.</summary>
    public string Text => HasEstimate ? "about " + SuiteMinutes.Text(Minutes) : string.Empty;
}

/// <summary>
/// Typical minutes per test (SUI.16): stored on each suite test (<see cref="SuiteTest.Minutes"/>) or learnt from the test timer's time
/// entries (shared block 20; the testing dialog stores them per group of a test session), and totalled per suite so visit planning and
/// the calendar can estimate a visit.
/// </summary>
public static class SuiteMinutes
{
    /// <summary>
    /// The estimate for a suite: the sum of the typical minutes set on its tests; a group none of whose tests has minutes takes the learnt
    /// median for that group when <paramref name="learntByGroup"/> has one.
    /// </summary>
    public static SuiteTimeEstimate Estimate(SuiteDefinition definition, IReadOnlyDictionary<string, double>? learntByGroup = null)
    {
        var total = 0.0;
        var set = 0;
        var learnt = 0;
        foreach (var group in definition.Tests.GroupBy(t => string.IsNullOrWhiteSpace(t.Section) ? "General" : t.Section, StringComparer.Ordinal))
        {
            var withMinutes = group.Where(t => t.Minutes is > 0).ToList();
            if (withMinutes.Count > 0)
            {
                total += withMinutes.Sum(t => t.Minutes!.Value);
                set += withMinutes.Count;
            }
            else if (learntByGroup is not null && learntByGroup.TryGetValue(group.Key, out var measured) && measured > 0)
            {
                total += measured;
                learnt++;
            }
        }
        return new SuiteTimeEstimate(total, set, learnt);
    }

    /// <summary>
    /// The median minutes each group took in the saved test sessions of <paramref name="modality"/> that the test timer measured, by group
    /// name (the time entries' part). Empty when nothing was measured or the tables do not exist yet.
    /// </summary>
    public static Dictionary<string, double> LearntByGroup(string? modality)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        var canonical = Modalities.Normalize(modality);
        if (canonical is null) return result;
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "TimeEntries") || !Db.TableExists(connection, "TestSessions")) return result;
        var rows = Db.Query(connection, $"""
                                        SELECT s.UnitType, e.Part, SUM(e.Seconds) FROM TestSessions s
                                        JOIN TimeEntries e ON e.EntityTable = 'TestSessions' AND e.EntityUid = s.Uid
                                        WHERE e.Part IS NOT NULL AND {TimeEntries.Worked("e.")} GROUP BY s.ID, e.Part
                                        """, r => (Type: r.Str(0), Part: r.Str(1) ?? string.Empty, Seconds: r.Int(2) ?? 0));
        foreach (var part in rows.Where(r => Modalities.Normalize(r.Type) == canonical && r.Seconds > 0).GroupBy(r => r.Part, StringComparer.Ordinal))
            if (TimeEntries.Median(part.Select(p => p.Seconds).ToList()) is { } seconds)
                result[part.Key] = Math.Round(seconds / 60.0, 1);
        return result;
    }

    /// <summary>"45 min", "4.5 h" (from 90 minutes on, in hours to one decimal).</summary>
    public static string Text(double minutes) =>
        minutes < 90 ? $"{Math.Round(minutes).ToString(CultureInfo.CurrentCulture)} min" : $"{Math.Round(minutes / 60, 1).ToString("0.#", CultureInfo.CurrentCulture)} h";
}
