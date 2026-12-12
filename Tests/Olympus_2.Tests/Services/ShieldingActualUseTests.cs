using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.05: a design's assumed workload against the unit's dose monitoring studies.</summary>
public class ShieldingActualUseTests
{
    private static List<DoseMonitoringStudy> Studies(int count, int days, string kind = "CT") =>
        Enumerable.Range(0, count).Select(i => new DoseMonitoringStudy
        {
            Kind = kind, StudyDate = new DateTime(2026, 11, 30).AddDays(-(i % days)), Protocol = i % 4 == 0 ? "Head" : "Abdomen"
        }).ToList();

    [Fact]
    public void A_radiographic_design_used_more_than_assumed_warns()
    {
        var design = new ShieldingDesign { Status = "Approved", PatientsPerWeek = 80 };
        // 14 weeks (98 days) of studies: 1,764 studies = 126 a week.
        var check = ShieldingActualUse.Check(design, Studies(1764, 98, "Radiography"))!;
        Assert.Equal(126, check.Actual);
        Assert.True(check.Exceeds);
        Assert.Contains("+58 %", check.Text);
        Assert.StartsWith("Used more than designed", ShieldingActualUse.Notice(design, Studies(1764, 98, "Radiography")));
    }

    [Fact]
    public void Within_the_margin_drafts_and_unknown_workloads_do_not_warn()
    {
        Assert.False(ShieldingActualUse.Check(new ShieldingDesign { PatientsPerWeek = 120 }, Studies(1764, 98))!.Exceeds);
        Assert.Null(ShieldingActualUse.Notice(new ShieldingDesign { Status = "Draft", PatientsPerWeek = 10 }, Studies(1764, 98)));
        Assert.Null(ShieldingActualUse.Check(new ShieldingDesign { PatientsPerWeek = 10 }, []));
        Assert.Null(ShieldingActualUse.Check(new ShieldingDesign(), Studies(10, 7)));
        Assert.Null(ShieldingActualUse.Check(new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodNuclearMedicine, PatientsPerWeek = 1 }, Studies(10, 7)));
    }

    [Fact]
    public void A_ct_design_compares_head_and_body_procedures()
    {
        var design = new ShieldingDesign { Status = "Approved", CalculationMethod = ShieldingOptions.MethodCt, HeadProceduresPerWeek = 20, BodyProceduresPerWeek = 40 };
        var check = ShieldingActualUse.Check(design, Studies(980, 98))!;   // 70 a week
        Assert.Equal("procedures/wk", check.PerWeek);
        Assert.Equal(70, check.Actual, 1);
        Assert.True(check.Exceeds);
    }
}
