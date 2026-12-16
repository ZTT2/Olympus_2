using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Compliance;

/// <summary>One thing a form field can be filled with, by key ("site.name", "result:Kerma").</summary>
public sealed record FormDataKey(string Key, string Label);

/// <summary>
/// The values Olympus offers to a state form (Q50), read from one test session: the site and unit, the test, who signed it and the result of each counted test. A form from a test
/// that is not signed says so in <see cref="Notice"/>; Olympus fills it all the same and the page shows the notice above the preview. Nothing here is sent anywhere.
/// </summary>
public sealed record StateFormData(IReadOnlyDictionary<string, string> Values, string? Notice)
{
    public const string ResultPrefix = "result:";

    public static readonly IReadOnlyList<FormDataKey> Fixed =
    [
        new("site.name", "Site name"), new("unit.serial", "Unit serial number"), new("unit.make", "Unit make"), new("unit.model", "Unit model"), new("unit.modality", "Modality"),
        new("test.date", "Test date"), new("test.type", "Test type"), new("test.overall", "Overall result"), new("test.signedby", "Signed by"), new("test.credentials", "Credentials of the signer"),
        new("test.signeddate", "Day signed"), new("test.status", "Signed or not")
    ];

    /// <summary>The fixed keys and one key for each counted test of the session.</summary>
    public static IReadOnlyList<FormDataKey> KeysFor(TestSession? session) =>
        [.. Fixed, .. (session?.CountedResults ?? []).Select(r => new FormDataKey(ResultPrefix + r.TestName, "Result: " + r.TestName)).DistinctBy(k => k.Key)];

    public static StateFormData From(TestSession session, string? siteName, Units? unit)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["site.name"] = siteName ?? "", ["unit.serial"] = unit?.SerialNumber ?? "", ["unit.make"] = unit?.Make ?? "", ["unit.model"] = unit?.Model ?? "", ["unit.modality"] = unit?.Modality ?? session.UnitType,
            ["test.date"] = session.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["test.type"] = session.TestType, ["test.overall"] = session.OverallResult ?? "",
            ["test.signedby"] = session.SignedBy ?? "", ["test.credentials"] = session.SignedCredentials ?? "",
            ["test.signeddate"] = session.SignedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", ["test.status"] = session.IsSigned ? "Signed" : "Not signed"
        };
        foreach (var r in session.CountedResults)
            values.TryAdd(ResultPrefix + r.TestName, r.ResultValue is { } v ? v.ToString("0.####", CultureInfo.InvariantCulture) + (string.IsNullOrWhiteSpace(r.ResultUnit) ? "" : " " + r.ResultUnit) : r.Status);
        return new StateFormData(values, session.IsSigned ? null : "This test is not signed. A form filled from it is a draft: it carries no signature, so do not file it until the test is signed.");
    }
}
