using System.Text;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.15: the generic state filing pack PDF.</summary>
public class ShieldingFilingPackTests
{
    private static ShieldingReportData Data(bool withPlan)
    {
        var site = new Sites { Name = "Prov Test", FacilityName = "Providence", City = "Anchorage", State = "Alaska" };
        var unit = new Units { Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Mobilette Elara", Room = "Testing" };
        var design = new ShieldingDesign
        {
            Name = "Rad Room 3", Revision = 2, Status = "Approved", Designer = "Tester",
            WorkloadDistribution = "Rad Room (all barriers)", PatientsPerWeek = 100, WorkloadPerPatient = 2.5, BeamKvp = 100, TubeOutput = 0.05,
            Barriers = { new ShieldingBarrier { Name = "North", BarrierType = "Secondary", Material = "Lead", Distance = 2, OccupancyFactor = 1, DesignGoal = 0.02, Thickness = "0.5 mm" } }
        };
        FloorplanModel? plan = null;
        if (withPlan)
        {
            plan = new FloorplanModel();
            plan.Zones.Add(new FloorplanZone { Name = "Corridor", Occupancy = 0.2, Width = 4, Height = 2 });
        }

        return new ShieldingReportData(site, unit, design, plan, null);
    }

    [Fact]
    public void The_cover_lists_what_the_pack_encloses()
    {
        var with = ShieldingReportService.FilingPackEnclosures(Data(withPlan: true));
        Assert.Equal(6, with.Count);
        Assert.True(with.Single(e => e.Item.StartsWith("Barrier schedule")).Included);
        Assert.True(with.Single(e => e.Item.StartsWith("Adjacent areas")).Included);
        Assert.False(with.Single(e => e.Item.StartsWith("Floor plan")).Included);   // no image
        Assert.False(ShieldingReportService.FilingPackEnclosures(Data(withPlan: false)).Single(e => e.Item.StartsWith("Adjacent areas")).Included);
    }

    [Fact]
    public void Generates_a_pdf_with_the_filing_title()
    {
        var pdf = ShieldingReportService.GenerateFilingPackPdf(Data(withPlan: true));
        var text = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-", text[..8]);
        Assert.True(pdf.Length > 5000);
        Assert.Contains("Olympus", text);
    }
}
