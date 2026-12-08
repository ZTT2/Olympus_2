using Olympus_2.Models;

namespace Olympus_2.Tests.Services;

/// <summary>The annual protocol review's comparison (pure): changes since the review, the reference set and the flags.</summary>
public class ProtocolReviewComparisonTests
{
    private static Dictionary<string, string?> Row(params (string Key, string? Value)[] values) => values.ToDictionary(v => v.Key, v => v.Value);

    /// <summary>A CT protocol with one helical scan (its technique and dose) and one recon.</summary>
    private static ProtocolSnapshot Ct(string name, string? acr = null, string status = ClinicalProtocolStatus.Active, params (string Key, string? Value)[] scan) =>
        new(name, "Head", "Adult", status, acr, new Dictionary<string, string?>(),
            new IReadOnlyDictionary<string, string?>[]
            {
                Row(new[] { ("row", (string?)"scan"), ("scanMode", "Helical") }.Concat(scan).ToArray()),
                Row(("row", "recon"), ("name", "Axial"), ("thickness", "5"))
            });

    private static readonly ReferenceModel Model = new()
    {
        Values = new(StringComparer.OrdinalIgnoreCase) { ["ctp.adultHead.kvp"] = "120", ["ctp.adultHead.ctdivol"] = "60" }
    };

    private static IReadOnlyList<ProtocolReviewRow> Compare(bool withBaseline = true)
    {
        var baseline = new[]
        {
            Ct("Routine Head", "adultHead", scan: new[] { ("kvp", (string?)"120"), ("ctdivol", "50") }),
            Ct("Chest", scan: ("kvp", "120")),
            Ct("Sinus", scan: ("kvp", "100")),
            Ct("Old", scan: ("kvp", "120"))
        };
        var current = new[]
        {
            Ct("Routine Head", "adultHead", scan: new[] { ("kvp", (string?)"100"), ("ctdivol", "85"), ("dlp", "1200") }),
            Ct("chest", scan: ("kvp", "120")),                                                  // the name matches whatever its case
            Ct("Sinus", status: ClinicalProtocolStatus.Retired, scan: ("kvp", "100")),
            Ct("New", scan: ("kvp", "80")),
            Ct("Long gone", status: ClinicalProtocolStatus.Retired, scan: ("kvp", "80"))      // retired and not reviewed: left out
        };
        return ProtocolReviewComparison.Build(ClinicalProtocolKind.Ct, current, withBaseline ? baseline : null, Model, new[] { 2000.0, 1000 });
    }

    [Fact]
    public void Each_protocol_is_matched_with_the_review_by_name_and_marked_changed_added_removed_or_retired()
    {
        var rows = Compare();
        Assert.Equal(new[] { "chest", "New", "Old", "Routine Head", "Sinus" }, rows.Select(r => r.Name).ToArray());
        Assert.Equal(ProtocolReviewChange.Unchanged, rows[0].Change);
        Assert.Equal(ProtocolReviewChange.Added, rows[1].Change);
        Assert.Equal(ProtocolReviewChange.Removed, rows[2].Change);
        Assert.Equal(ProtocolReviewChange.Changed, rows[3].Change);
        Assert.Equal(ProtocolReviewChange.Retired, rows[4].Change);
        Assert.Equal("Removed", rows[2].ChangeText);
        Assert.False(rows[0].IsChangedOrFlagged);
        Assert.True(rows[1].IsChangedOrFlagged);
        Assert.Equal("4 protocols · 1 changed · 1 added · 1 removed · 1 retired · 1 flagged", ProtocolReviewComparison.Summary(rows));
    }

    [Fact]
    public void A_value_shows_now_at_the_review_and_in_the_reference_with_the_change_and_the_difference()
    {
        var head = Compare().Single(r => r.Name == "Routine Head");
        var kvp = head.Values.Single(v => v.Key == "kvp");
        Assert.Equal(("100", "120", "120"), (kvp.Current, kvp.Last, kvp.Reference));
        Assert.Equal(-20.0, kvp.Delta);
        Assert.Equal(-100.0 / 6, kvp.Percent!.Value, 6);
        Assert.Equal(-100.0 / 6, kvp.ReferencePercent!.Value, 6);
        Assert.True(kvp.IsChanged);
        Assert.Equal("-20", kvp.DeltaText);

        var ctdi = head.Values.Single(v => v.Key == "ctdivol");
        Assert.Equal(("85", "50", "60"), (ctdi.Current, ctdi.Last, ctdi.Reference));
        Assert.Equal("+70%", ctdi.PercentText);
        Assert.Equal("ACR Adult Head", head.AcrName);
        Assert.Equal("5", head.Values.Single(v => v.Key == "slice").Current);               // the main scan's first recon
        Assert.DoesNotContain(head.Values, v => v.Key == "pitch");                           // nothing recorded anywhere: not listed
        Assert.All(Compare().Single(r => r.Name == "New").Values, v => Assert.Null(v.Reference));   // not mapped: no reference
    }

    [Fact]
    public void Values_out_of_range_are_flagged_against_the_ACR_values_and_the_notification_levels()
    {
        var head = Compare().Single(r => r.Name == "Routine Head");
        Assert.Equal(2, head.Flags.Count);
        Assert.Equal("Fail", head.Flags[0].Kind);                                             // 85 mGy over the 80 mGy pass/fail limit
        Assert.Contains("pass/fail", head.Flags[0].Text);
        Assert.Equal("Warning", head.Flags[1].Kind);                                          // 1200 mGy·cm at the 1000 level, below 2000
        Assert.Contains("1000", head.Flags[1].Text);
        Assert.DoesNotContain("2000", head.Flags[1].Text);
        Assert.Empty(Compare().Single(r => r.Name == "Old").Flags);                          // a removed protocol is not checked

        var practice = new ProtocolSnapshot("Neck", "Neck", "Adult", ClinicalProtocolStatus.Active, null, new Dictionary<string, string?> { ["level"] = "20" },
            new IReadOnlyDictionary<string, string?>[] { Row(("row", "scan"), ("scanMode", "Helical"), ("ctdivol", "25")) });
        var flag = Assert.Single(ProtocolReviewComparison.Flags(practice.ToProtocol(ClinicalProtocolKind.Ct), Array.Empty<double>()));
        Assert.Contains("practice level", flag.Text);
    }

    [Fact]
    public void Without_an_earlier_review_every_protocol_in_use_is_listed_against_the_reference_only()
    {
        var rows = Compare(withBaseline: false);
        Assert.Equal(new[] { "chest", "New", "Routine Head" }, rows.Select(r => r.Name).ToArray());   // retired ones are left out
        Assert.All(rows, r => Assert.Equal(ProtocolReviewChange.NoBaseline, r.Change));
        Assert.All(rows.SelectMany(r => r.Values), v => Assert.False(v.IsChanged));
        Assert.Equal("120", rows.Single(r => r.Name == "Routine Head").Values.Single(v => v.Key == "kvp").Reference);
    }

    [Fact]
    public void The_technique_comes_from_the_main_scan_not_the_topogram_and_the_dose_from_every_scan()
    {
        var p = new ProtocolSnapshot("Abdomen", "Abdomen", "Adult", ClinicalProtocolStatus.Active, null, new Dictionary<string, string?>(),
            new IReadOnlyDictionary<string, string?>[]
            {
                Row(("row", "scan"), ("scanMode", "Topogram"), ("kvp", "100"), ("dlp", "10")),
                Row(("row", "scan"), ("scanMode", "Helical"), ("kvp", "120"), ("pitch", "0.9"), ("ctdivol", "12"), ("dlp", "500")),
                Row(("row", "scan"), ("scanMode", "Helical"), ("kvp", "120"), ("ctdivol", "14"), ("dlp", "550"))
            }).ToProtocol(ClinicalProtocolKind.Ct);
        Assert.Equal("120", ProtocolReviewComparison.ValueOf(p, "kvp"));
        Assert.Equal("0.9", ProtocolReviewComparison.ValueOf(p, "pitch"));
        Assert.Equal("14", ProtocolReviewComparison.ValueOf(p, "ctdivol"));                  // the highest scan's
        Assert.Equal("1060", ProtocolReviewComparison.ValueOf(p, "dlp"));                    // every scan's
    }

    [Fact]
    public void The_CSV_has_one_line_per_value_with_the_change_and_the_flags()
    {
        var rows = Compare();
        var lines = ProtocolReviewComparison.ToCsv(rows).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("Protocol,Body region,Patient group,ACR protocol,Change,Value", lines[0]);
        Assert.Equal(1 + rows.Sum(r => Math.Max(1, r.Values.Count)), lines.Length);
        var kvp = Assert.Single(lines, l => l.StartsWith("Routine Head,", StringComparison.Ordinal) && l.Contains("Tube potential"));
        Assert.Contains(",100,120,-20.00,-16.7,120,-16.7,", kvp);
        Assert.Contains("pass/fail", kvp);
    }
}
