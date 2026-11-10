using System.Text;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Tests.Integration;

public class ShieldingDesignModelTests
{
    [Fact]
    public void Workload_and_display_helpers()
    {
        var d = new ShieldingDesign { PatientsPerWeek = 100, WorkloadPerPatient = 2.5, Revision = 3 };
        Assert.Equal(250, d.TotalWorkload);
        Assert.Equal("Rev 3", d.RevisionDisplay);
        Assert.Equal("—", new ShieldingDesign().RevisionDisplay);
        Assert.Null(new ShieldingDesign { PatientsPerWeek = 100 }.TotalWorkload);
        Assert.Equal("—", new ShieldingDesign().ModifiedDisplay);
    }

    [Fact]
    public void Summary_line_reports_requirement_and_additional_shielding()
    {
        var b = new ShieldingBarrier
        {
            AdjacentArea = "Corridor", Distance = 2.3, OccupancyFactor = 0.2, DesignGoal = 0.02, BarrierType = "Primary",
            UseFactor = 0.25, Material = "Lead", Thickness = "0.5 mm", RequiredThickness = 0.74, RequiredLeadEquivalent = 0.74
        };
        var line = b.SummaryLine;
        Assert.Contains("Corridor", line);
        Assert.Contains("d = 2.3 m", line);
        Assert.Contains("U = 0.25", line);
        Assert.Contains("Required 0.74 mm Lead", line);
        Assert.Contains("Add 0.24 mm Pb", line);

        b.Thickness = "1/16 in";
        Assert.Contains("Existing is sufficient", b.SummaryLine);

        b.RequiredThickness = 0;
        Assert.Contains("No shielding required", b.SummaryLine);
    }

    [Fact]
    public void Summary_line_omits_use_factor_for_secondary_barriers() =>
        Assert.DoesNotContain("U =", new ShieldingBarrier { BarrierType = "Secondary", UseFactor = 1 }.SummaryLine);
}

public class ShieldingReportTests
{
    private static ShieldingReportData Data(byte[]? image = null, bool withPlan = true)
    {
        var site = new Sites { Name = "Prov Test", FacilityName = "Providence", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501" };
        var unit = new Units { Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Mobilette Elara", Room = "Testing", SerialNumber = "123" };
        var design = new ShieldingDesign
        {
            Name = "Rad Room 3", Revision = 1, Status = "Draft", Designer = "Tester", DesignType = ShieldingOptions.DesignTypes[0],
            WorkloadDistribution = "Rad Room (all barriers)", PatientsPerWeek = 100, WorkloadPerPatient = 2.5, BeamKvp = 100,
            TubeOutput = 0.05, Notes = "Assumes 2.1 m high lead.",
            CreatedDate = DateTime.UtcNow, ModifiedDate = DateTime.UtcNow,
            Barriers =
            {
                new ShieldingBarrier { Name = "North", BarrierType = "Secondary", Material = "Lead", Distance = 2, OccupancyFactor = 1, DesignGoal = 0.02, Thickness = "0.5 mm" },
                new ShieldingBarrier { Name = "Floor", BarrierType = "Primary", Material = "Concrete", Distance = 2, OccupancyFactor = 1, UseFactor = 1, DesignGoal = 0.02 },
                new ShieldingBarrier { Name = "Broken", BarrierType = "Primary", Material = "Lead" } // missing inputs
            }
        };

        FloorplanModel? plan = null;
        if (withPlan)
        {
            plan = new FloorplanModel();
            plan.Zones.Add(new FloorplanZone { Name = "Corridor", Description = "Main", Occupancy = 0.2, Width = 4, Height = 2 });
        }

        return new ShieldingReportData(site, unit, design, plan, image);
    }

    private static string PdfText(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    [Fact]
    public void Generates_a_pdf_that_names_the_producer()
    {
        var pdf = ShieldingReportService.GeneratePdf(Data());
        Assert.True(pdf.Length > 5000);
        Assert.StartsWith("%PDF-", PdfText(pdf[..8]));
        Assert.Contains("Olympus", PdfText(pdf));
    }

    [Fact]
    public void Designs_without_barriers_floorplan_or_notes_still_report()
    {
        var data = Data(withPlan: false);
        data.Design.Barriers.Clear();
        data.Design.Notes = null;
        var pdf = ShieldingReportService.GeneratePdf(data);
        Assert.StartsWith("%PDF-", PdfText(pdf[..8]));
    }

    [AvaloniaFact]
    public void The_floorplan_image_is_embedded()
    {
        var plan = new FloorplanModel();
        plan.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 5, Y2 = 0, Name = "North" });
        plan.Sources.Add(new FloorplanSource { X = 2, Y = 2 });
        var png = ExportService.RenderFloorplanPng(plan, null, showGrid: false)!;

        var without = ShieldingReportService.GeneratePdf(Data());
        var with = ShieldingReportService.GeneratePdf(Data(png));
        Assert.True(with.Length > without.Length + 1000, "floorplan image was not embedded");
    }

    [Fact]
    public void Writes_to_a_stream()
    {
        using var ms = new MemoryStream();
        ShieldingReportService.Generate(Data(), ms);
        Assert.True(ms.Length > 5000);
    }
}
