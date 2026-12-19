using Olympus_2.Models.Dosimetry;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Protocol harmonisation across a site group (B4.10), on synthetic dose reports with known curves.</summary>
public class ProtocolHarmonisationTests
{
    private static int _uid;

    /// <summary>Studies whose CTDIvol follows <c>amplitude · exp(0.08 · size cm)</c> exactly, sizes 20 to 40 cm; at 30 cm it is amplitude · e^2.4.</summary>
    private static List<DoseMonitoringStudy> Curve(int unit, string protocol, double amplitude, string? region = null, double? age = null, bool sized = true) =>
        Enumerable.Range(0, 11).Select(i => 20 + 2.0 * i).Select(cm => new DoseMonitoringStudy
        {
            UnitId = unit, Kind = DoseMonitoringStats.KindCt, Protocol = protocol, TargetRegion = region, PatientAgeYears = age,
            CtdivolMgy = amplitude * Math.Exp(0.08 * cm), PatientSizeMm = sized ? cm * 10 : null, StudyUidHash = "u" + _uid++
        }).ToList();

    private static (string Scanner, string Site)? Unit(int id) => id <= 4 ? ($"Scanner {id}", id <= 2 ? "North" : "South") : null;

    private static double AtThirty(double amplitude) => amplitude * Math.Exp(2.4);

    [Fact]
    public void A_size_curve_is_read_at_the_reference_size()
    {
        var (value, basis, sized) = ProtocolHarmonisation.OutputAt(Curve(1, "CT Chest", 1.0), 30, new HarmonisationSettings());
        Assert.Equal(AtThirty(1.0), value!.Value, 6);
        Assert.Equal(11, sized);
        Assert.StartsWith("Size curve of 11 studies read at 30 cm", basis);
    }

    [Fact]
    public void Too_few_sized_studies_a_narrow_span_or_a_size_out_of_range_give_the_median_and_say_so()
    {
        var none = ProtocolHarmonisation.OutputAt(Curve(1, "CT Chest", 1.0, sized: false), 30, new HarmonisationSettings());
        Assert.StartsWith("Median of 11 studies (fewer than 6", none.Basis);
        Assert.Equal(Curve(1, "x", 1.0).Select(s => s.CtdivolMgy!.Value).Order().ElementAt(5), none.Value!.Value, 6);

        var narrow = Curve(1, "CT Chest", 1.0).Where(s => s.PatientSizeMm is >= 290 and <= 310).ToList();
        Assert.Contains("span only", ProtocolHarmonisation.OutputAt(narrow, 30, new HarmonisationSettings { MinSizedStudies = 1 }).Basis);

        var far = ProtocolHarmonisation.OutputAt(Curve(1, "CT Chest", 1.0), 55, new HarmonisationSettings());
        Assert.Contains("do not reach 55 cm", far.Basis);
        Assert.Null(ProtocolHarmonisation.OutputAt([], 30, new HarmonisationSettings()).Value);
    }

    [Fact]
    public void Body_part_age_group_and_contrast_are_read_from_the_report_and_the_name()
    {
        Assert.Equal("Head", ProtocolHarmonisation.RegionOf(null, "CT Brain w/o contrast"));
        Assert.Equal("Chest-abdomen-pelvis", ProtocolHarmonisation.RegionOf(null, "CT Chest Abd Pelvis w contrast"));
        Assert.Equal("Abdomen-pelvis", ProtocolHarmonisation.RegionOf("Abdomen", "Routine"));
        Assert.Equal("Head", ProtocolHarmonisation.RegionOf("Head", "Chest"));
        Assert.Equal("Other", ProtocolHarmonisation.RegionOf(null, "Special 7"));
        Assert.Equal("Paediatric", ProtocolHarmonisation.AgeGroupOf("PEDS Head", []));
        Assert.Equal("Paediatric", ProtocolHarmonisation.AgeGroupOf("CT Head", [3, 5, 8]));
        Assert.Equal("Adult", ProtocolHarmonisation.AgeGroupOf("CT Head", [60, 70, 3]));
        Assert.Equal("Without contrast", ProtocolHarmonisation.ContrastOf("CT Chest non-contrast"));
        Assert.Equal("Without contrast", ProtocolHarmonisation.ContrastOf("CT Head W/O"));
        Assert.Equal("With contrast", ProtocolHarmonisation.ContrastOf("CT Chest with contrast"));
        Assert.Equal("With contrast", ProtocolHarmonisation.ContrastOf("CTA Chest PE"));
        Assert.Equal("Not named", ProtocolHarmonisation.ContrastOf("CT Chest"));
    }

    [Fact]
    public void The_same_examination_on_two_scanners_is_one_cluster_and_a_different_contrast_or_age_is_not()
    {
        var studies = Curve(1, "CT Chest w contrast", 1.0).Concat(Curve(3, "Chest CT with contrast", 1.1))
            .Concat(Curve(2, "CT Chest without contrast", 0.5))
            .Concat(Curve(4, "PED Chest w contrast", 0.4, age: 6)).ToList();
        var clusters = ProtocolHarmonisation.Cluster(studies, Unit);
        var pair = Assert.Single(clusters, c => c.IsComparable);
        Assert.Equal("Chest", pair.Region);
        Assert.Equal("With contrast", pair.Contrast);
        Assert.Equal("Adult", pair.AgeGroup);
        Assert.Equal(2, pair.Members.Count);
        Assert.Equal(3, clusters.Count);   // the pair, the without-contrast one, the paediatric one
        Assert.All(clusters.Where(c => !c.IsComparable), c => Assert.Single(c.Members));
        Assert.True(clusters[0].IsComparable);   // comparable clusters come first
        Assert.Equal(20, clusters.Single(c => c.AgeGroup == "Paediatric").ReferenceCm);
    }

    [Fact]
    public void The_target_is_the_median_across_scanners_and_a_protocol_far_from_it_is_an_outlier()
    {
        var studies = Curve(1, "CT Abdomen Pelvis w contrast", 1.0).Concat(Curve(2, "CT Abdomen Pelvis w contrast", 1.05))
            .Concat(Curve(3, "CT Abdomen Pelvis w contrast", 2.0)).ToList();
        var cluster = Assert.Single(ProtocolHarmonisation.Cluster(studies, Unit));
        Assert.Equal(AtThirty(1.05), cluster.DefaultTarget!.Value, 6);
        Assert.Equal(1, cluster.Outliers);
        var outlier = cluster.Members.Single(m => m.IsOutlier);
        Assert.Equal(3, outlier.UnitId);
        Assert.Equal(100 * (2.0 - 1.05) / 1.05, outlier.DeviationPercent!.Value, 6);
        // A looser band takes the outlier back in; the user's own target moves everything.
        Assert.Equal(0, cluster.WithTarget(cluster.DefaultTarget, 100).Outliers);
        Assert.Equal(3, cluster.WithTarget(AtThirty(1.5), 20).Outliers);
    }

    [Fact]
    public void A_scanner_with_two_protocols_in_a_cluster_counts_once_and_a_cluster_of_one_scanner_has_no_target()
    {
        var one = ProtocolHarmonisation.Cluster(Curve(1, "CT Head", 1.0).Concat(Curve(1, "Head CT", 3.0)), Unit);
        var cluster = Assert.Single(one);
        Assert.False(cluster.IsComparable);
        Assert.Null(cluster.DefaultTarget);
        Assert.Equal(0, cluster.Outliers);
        Assert.Equal(16, cluster.ReferenceCm);
    }

    [Fact]
    public void Studies_of_a_unit_outside_the_group_or_without_a_protocol_name_are_left_out()
    {
        var studies = Curve(9, "CT Chest", 1.0).Concat(Curve(1, " ", 1.0)).ToList();
        Assert.Empty(ProtocolHarmonisation.Cluster(studies, Unit));
    }

    [Fact]
    public async Task The_dialog_shows_clusters_lets_the_target_be_typed_and_saves_a_report()
    {
        var studies = Curve(1, "CT Chest w contrast", 1.0).Concat(Curve(2, "CT Chest w contrast", 1.05)).Concat(Curve(3, "CT Chest w contrast", 2.0)).ToList();
        string? savedName = null;
        byte[]? pdf = null;
        var dialog = new DialogManager();
        var vm = new ProtocolHarmonisationViewModel(dialog, "North Health", studies, Unit, (_, _) => { })
        {
            SaveFile = async (name, produce) => { savedName = name; pdf = await produce(); return "/tmp/" + name; }
        };
        var row = Assert.Single(vm.Clusters);
        Assert.True(vm.HasClusters);
        Assert.True(row.HasOutliers);
        Assert.Equal("median across scanners", row.TargetSource);
        row.TargetText = AtThirty(1.5).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal("set by you", row.TargetSource);
        Assert.Equal(3, row.Cluster.Outliers);
        row.TargetText = "";
        Assert.Contains("Set a target", row.Summary);

        vm.OutlierText = "abc";
        vm.RecalculateCommand.Execute(null);
        Assert.NotNull(vm.ValidationMessage);
        vm.OutlierText = "40";
        vm.RecalculateCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);
        Assert.True(vm.Clusters[0].HasOutliers);   // +90 % is still outside a 40 % band

        await vm.SavePdfCommand.ExecuteAsync(null);
        Assert.EndsWith(".pdf", savedName);
        Assert.Contains("North Health", savedName);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf!, 0, 4));
    }

    [Fact]
    public void Protocols_read_on_different_CTDI_phantoms_are_never_compared()
    {
        var on32 = Curve(1, "CT Abdomen", 1.0).Select(x => x with { PhantomCm = 32 });
        var on16 = Curve(2, "CT Abdomen", 2.0).Select(x => x with { PhantomCm = 16 });
        var clusters = ProtocolHarmonisation.Cluster(on32.Concat(on16), Unit);
        Assert.Equal(2, clusters.Count);
        Assert.All(clusters, c => Assert.False(c.IsComparable));
        Assert.Contains(clusters, c => c.PhantomCm == 32 && c.Title.EndsWith("32 cm phantom", StringComparison.Ordinal));
        Assert.Contains(clusters, c => c.PhantomCm == 16 && c.Members.Single().PhantomCm == 16);
        var same = ProtocolHarmonisation.Cluster(Curve(1, "CT Abdomen", 1.0).Concat(Curve(2, "CT Abdomen", 2.0)), Unit);
        Assert.True(Assert.Single(same).IsComparable);
        Assert.EndsWith("phantom not given", same[0].Title, StringComparison.Ordinal);
    }

    [Fact]
    public void CAP_is_chest_abdomen_pelvis_and_C_spine_is_a_spine_with_no_contrast_word()
    {
        Assert.Equal(ProtocolHarmonisation.ChestAbdomenPelvis, ProtocolHarmonisation.RegionOf(null, "CT CAP w contrast"));
        Assert.Equal(ProtocolHarmonisation.WholeBody, ProtocolHarmonisation.RegionOf(null, "Trauma pan-scan"));
        Assert.Equal(ProtocolHarmonisation.Spine, ProtocolHarmonisation.RegionOf(null, "C-Spine"));
        Assert.Equal(ProtocolHarmonisation.ContrastUnknown, ProtocolHarmonisation.ContrastOf("C-Spine"));
        Assert.Equal(ProtocolHarmonisation.ContrastNo, ProtocolHarmonisation.ContrastOf("Head C-"));
        Assert.Equal(ProtocolHarmonisation.ContrastYes, ProtocolHarmonisation.ContrastOf("Abdomen C+"));
    }
}
