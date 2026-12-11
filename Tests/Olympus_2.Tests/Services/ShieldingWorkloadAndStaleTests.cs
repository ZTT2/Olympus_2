using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.04 workload from dose monitoring and SHD.16 stale design after a unit swap.</summary>
public class ShieldingWorkloadAndStaleTests
{
    private static DoseMonitoringStudy Study(DateTime date, string protocol, double dlp, string kind = DoseMonitoringStats.KindCt) =>
        new() { StudyDate = date, Protocol = protocol, DlpMgyCm = dlp, Kind = kind, StudyUidHash = Guid.NewGuid().ToString("N") };

    [Fact]
    public void Ct_workload_counts_head_and_body_per_week_and_averages_dlp()
    {
        var start = new DateTime(2026, 6, 1);
        var studies = new List<DoseMonitoringStudy>();
        for (var i = 0; i < 14; i++)
        {
            studies.Add(Study(start.AddDays(i), "Routine Head", 1000));
            studies.Add(Study(start.AddDays(i), "Abdomen Pelvis", 600));
            studies.Add(Study(start.AddDays(i), "Chest", 400));
        }

        studies.Add(Study(start, "Chest PA", 0, DoseMonitoringStats.KindProjection));

        var w = ShieldingDoseMonitoringWorkload.From(studies)!;
        Assert.Equal(42, w.Studies);
        Assert.Equal(2, w.Weeks);
        Assert.Equal(7, w.HeadPerWeek);
        Assert.Equal(14, w.BodyPerWeek);
        Assert.Equal(1000, w.HeadDlp);
        Assert.Equal(500, w.BodyDlp);
        Assert.StartsWith("Based on 42 studies", w.BasisText);
        Assert.Null(ShieldingDoseMonitoringWorkload.From([]));
    }

    [Fact]
    public void A_replaced_unit_marks_its_design_for_review_with_the_barriers_to_check()
    {
        var old = new Units { id = 1, Modality = "X-Ray Room", Make = "GE", Model = "Proteus", Room = "4", ReplacedByUnitID = 2 };
        var replacement = new Units { id = 2, Modality = "X-Ray Room", Make = "Siemens", Model = "Ysio", Room = "4" };
        var design = new ShieldingDesign
        {
            BeamKvp = 125,
            Barriers = [new ShieldingBarrier { Name = "Floor", BarrierType = "Primary" }, new ShieldingBarrier { Name = "Door", BarrierType = "Secondary" }]
        };

        var notice = ShieldingStaleDesign.Notice(design, old, replacement)!;
        Assert.Contains("replaced by Siemens Ysio", notice);
        Assert.Contains("beam kVp and tube output", notice);
        Assert.Contains("Check Floor.", notice);
        Assert.DoesNotContain("Door", notice);
        Assert.Null(ShieldingStaleDesign.Notice(design, replacement, old));
    }
}
