using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The outcome of mapping a legacy protocol: a definition, or the reason it can't be a suite.</summary>
/// <param name="Definition">The mapped definition; null when <paramref name="FailureReason"/> is set.</param>
/// <param name="FailureReason">Why the protocol can't be imported as a suite (spec §2.3 step 5).</param>
/// <param name="Warnings">Things changed on the way (for example decimals clamped to 0–6).</param>
public sealed record LegacyMapResult(SuiteDefinition? Definition, string? FailureReason, IReadOnlyList<string> Warnings);

/// <summary>
/// Maps today's <see cref="TestProtocol"/> (the <c>TestProtocols/*.json</c> shape) to a
/// <see cref="SuiteDefinition"/> (spec §8.3): every method becomes a formula over the test's inputs.
/// Pure: no database, no files. Used by the seeder and, from Step 4, by legacy import.
/// </summary>
public static class LegacyProtocolMapper
{
    private static readonly Regex IdPattern = new(@"^[a-z][A-Za-z0-9]*\z", RegexOptions.Compiled);
    private static readonly string[] Reserved = { "const", "result", "test", "unit", "session", "suite", "i", "n" };
    private const int MaxIdLength = 40;

    public static LegacyMapResult Map(TestProtocol protocol)
    {
        var warnings = new List<string>();
        var definition = new SuiteDefinition
        {
            Equipment = protocol.Equipment.ToList(),
            GeneralNotes = protocol.GeneralNotes.ToList()
        };

        var duplicate = protocol.Tests.GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            return Fail($"test ids '{duplicate.Key}' differ only by case or repeat");

        foreach (var test in protocol.Tests)
        {
            var mapped = MapTest(test, warnings, out var reason);
            if (mapped is null) return Fail(reason!);
            definition.Tests.Add(mapped);
        }

        return new LegacyMapResult(definition, null, warnings);

        LegacyMapResult Fail(string reason) => new(null, reason, warnings);
    }

    private static SuiteTest? MapTest(TestDefinition test, List<string> warnings, out string? reason)
    {
        reason = IdProblem("test id", test.Id);
        if (reason is not null) return null;

        var method = TestMethods.All.FirstOrDefault(m => TestMethods.Is(test.Method, m));
        if (method is null)
        {
            reason = $"test '{test.Id}' has an unknown method '{test.Method}'";
            return null;
        }

        var inputIds = test.Inputs.GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (inputIds is not null)
        {
            reason = $"test '{test.Id}' has input ids '{inputIds.Key}' that differ only by case or repeat";
            return null;
        }

        foreach (var input in test.Inputs)
        {
            reason = IdProblem($"input id in test '{test.Id}'", input.Id);
            if (reason is not null) return null;
            if (input.Nominal is { } n && !double.IsFinite(n))
            {
                reason = $"input '{input.Id}' of test '{test.Id}' has a nominal value that isn't a finite number";
                return null;
            }
        }

        var checklist = method == TestMethods.Checklist;
        if (!checklist && test.Limits is { } l && (!IsFinite(l.Min) || !IsFinite(l.Max)))
        {
            reason = $"test '{test.Id}' has a limit that isn't a finite number";
            return null;
        }

        if ((method is TestMethods.Linearity or TestMethods.Cov) && test.Inputs.Count < 2)
        {
            reason = $"test '{test.Id}' ({method}) needs at least two inputs";
            return null;
        }

        var decimals = Math.Clamp(test.Decimals, 0, 6);
        if (decimals != test.Decimals)
            warnings.Add($"test '{test.Id}': decimals {test.Decimals.ToString(CultureInfo.InvariantCulture)} clamped to {decimals.ToString(CultureInfo.InvariantCulture)}");

        var mapped = new SuiteTest
        {
            Id = test.Id, Name = test.Name, Section = string.IsNullOrWhiteSpace(test.Section) ? "General" : test.Section,
            Kind = checklist ? SuiteTest.Checklist : SuiteTest.Numeric,
            Reference = test.Reference, Criteria = test.Criteria, ResultUnit = test.ResultUnit, Decimals = decimals,
            Inputs = test.Inputs.Select(i => new SuiteInput { Id = i.Id, Label = i.Label, Unit = i.Unit, Nominal = i.Nominal }).ToList(),
            Walkthrough = test.Walkthrough,
            Sample = test.Sample is null ? null : MapSample(test.Sample, method)
        };

        if (checklist) return mapped;

        mapped.Formula = Formula(method, test.Inputs.Select(i => i.Id).ToList());
        if (test.Limits is { Min: not null } or { Max: not null })
            mapped.Limits = new SuiteLimits { Min = Number(test.Limits.Min), Max = Number(test.Limits.Max) };
        return mapped;
    }

    private static SuiteSample MapSample(TestSample s, string method) => new()
    {
        Spread = s.Spread, Bias = s.Bias, Absolute = s.Absolute, Scale = s.Scale,
        Style = method switch
        {
            TestMethods.Linearity => SuiteSample.LinearityStyle,
            TestMethods.Cov => SuiteSample.RepeatStyle,
            _ => null
        }
    };

    /// <summary>The formula for a method over the given input ids (spec §8.3).</summary>
    internal static string Formula(string method, IReadOnlyList<string> ids)
    {
        string V(string id) => "{" + id + "}";
        string T(string id) => "{" + id + ".target}";
        string Args(IEnumerable<string> parts) => string.Join(", ", parts);
        string Worst(IReadOnlyList<string> terms) => terms.Count == 1 ? terms[0] : $"worst({Args(terms)})";

        switch (method)
        {
            case TestMethods.PercentError:
                return Worst(ids.Select(id => $"({V(id)} - {T(id)}) / {T(id)} times 100").ToList());
            case TestMethods.Deviation:
                return Worst(ids.Select(id => $"{V(id)} - {T(id)}").ToList());
            case TestMethods.Cov:
                return $"sd({Args(ids.Select(V))}) / mean({Args(ids.Select(V))})";
            case TestMethods.Linearity:
            {
                var p = ids.Select(id => $"{V(id)} / {T(id)}").ToList();
                return $"(max({Args(p)}) - min({Args(p)})) / (max({Args(p)}) + min({Args(p)}))";
            }
            default:
                return ids.Count == 1 ? V(ids[0]) : $"mean({Args(ids.Select(V))})";
        }
    }

    private static string? IdProblem(string what, string id)
    {
        if (id.Length > MaxIdLength || !IdPattern.IsMatch(id))
            return $"{what} '{id}' doesn't match ^[a-z][A-Za-z0-9]*$ (at most {MaxIdLength.ToString(CultureInfo.InvariantCulture)} characters)";
        return Reserved.Contains(id, StringComparer.Ordinal) ? $"{what} '{id}' is a reserved word" : null;
    }

    private static bool IsFinite(double? value) => value is not { } v || double.IsFinite(v);

    /// <summary>
    /// The shortest text that parses back to exactly the same double ("R"), as a plain decimal ("0.0000001", not
    /// "1E-07"), since the formula grammar has no exponent.
    /// </summary>
    private static string? Number(double? value) => value is { } v ? ExpandExponent(v.ToString("R", CultureInfo.InvariantCulture)) : null;

    private static string ExpandExponent(string text)
    {
        var e = text.IndexOfAny(new[] { 'E', 'e' });
        if (e < 0) return text;
        var exponent = int.Parse(text[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var mantissa = text[..e];
        var sign = mantissa.StartsWith('-') ? "-" : "";
        mantissa = mantissa.TrimStart('-');
        var dot = mantissa.IndexOf('.');
        var digits = mantissa.Replace(".", "");
        var point = (dot < 0 ? mantissa.Length : dot) + exponent;      // where the decimal point falls in digits
        if (point <= 0) return sign + "0." + new string('0', -point) + digits;
        return point >= digits.Length
            ? sign + digits + new string('0', point - digits.Length)
            : sign + digits[..point] + "." + digits[point..];
    }
}
