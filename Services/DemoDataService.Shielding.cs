using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// Demonstration shielding: a drawn radiographic room for DEMO-XR-101, a CT room for DEMO-CT-401 and a nuclear
/// medicine room for DEMO-NM-801, each with walls, zones and sources and its barriers worked out by the same
/// calculators the design editor uses (the specified lead is the next standard sheet at or above the requirement).
/// Room 101 has a signed check-source verification in which the west wall fails (opening a follow-up); the CT room
/// has a draft verification in progress. All of it is removed with the units.
/// </summary>
public static partial class DemoDataService
{
    public const string RadRoomUnit = "DEMO-XR-101";
    public const string CtRoomUnit = "DEMO-CT-401";
    public const string NmRoomUnit = "DEMO-NM-801";
    public const string FailingWallName = "West wall (waiting room)";

    /// <summary>Standard lead sheet thicknesses, mm and as specified.</summary>
    private static readonly (double Mm, string Text)[] LeadSheets =
    {
        (0.79, "1/32 in"), (1.59, "1/16 in"), (2.38, "3/32 in"), (3.18, "1/8 in"), (4.76, "3/16 in"), (6.35, "1/4 in")
    };

    private delegate BarrierResult BarrierCalculation(FloorplanModel plan, FloorplanWall wall, FloorplanZone? zone, double? distance);

    /// <summary>The three designs and two verifications, for the units just added. Returns (designs, verifications).</summary>
    private static (int Designs, int Verifications) AddShielding(IReadOnlyList<Units> units, Random random, DateTime today,
        IReadOnlyDictionary<string, TestInstrument> instruments)
    {
        Units? Find(string serial) => units.FirstOrDefault(u => string.Equals(u.SerialNumber, serial, StringComparison.OrdinalIgnoreCase));
        var designs = 0;
        var verifications = 0;
        instruments.TryGetValue(CheckSource, out var source);
        instruments.TryGetValue(SurveyMeter, out var meter);

        if (Find(RadRoomUnit) is { id: { } radUnit } && AddRadRoom(radUnit, today) is { } radDesign)
        {
            designs++;
            if (source is not null && meter is not null)
                verifications += AddVerification(radUnit, radDesign, source, meter, today.AddDays(-40), random, complete: true);
        }

        if (Find(CtRoomUnit) is { id: { } ctUnit } && AddCtRoom(ctUnit, today) is { } ctDesign)
        {
            designs++;
            if (source is not null && meter is not null)
                verifications += AddVerification(ctUnit, ctDesign, source, meter, today.AddDays(-3), random, complete: false);
        }

        if (Find(NmRoomUnit) is { id: { } nmUnit } && AddNmRoom(nmUnit, today) is not null)
            designs++;

        return (designs, verifications);
    }

    // ------------------------------------------------------------------ designs

    private static ShieldingDesign? AddRadRoom(int unitId, DateTime today)
    {
        var plan = new FloorplanModel();
        Zone(plan, "Corridor", 0, -2.5, 6, 2.5, 0.2, false, "#8E8C99");
        Zone(plan, "Office", 6, 0, 4, 5, 1, false, "#3E63DD");
        Zone(plan, "Control booth", 0, 5, 6, 2.5, 1, true, "#30A46C");
        Zone(plan, "Waiting room", -4, 0, 4, 5, 0.05, false, "#F76B15");
        Wall(plan, "North wall (corridor)", 0, 0, 2.4, 0);
        Wall(plan, "Corridor door", 2.4, 0, 3.6, 0, kind: WallKinds.Door);
        Wall(plan, "North wall (corridor, east)", 3.6, 0, 6, 0);
        Wall(plan, "East wall (chest bucky)", 6, 0, 6, 5, primary: true);
        Wall(plan, "South wall (control booth)", 6, 5, 0, 5);
        Wall(plan, FailingWallName, 0, 5, 0, 0);
        plan.Sources.Add(new FloorplanSource { Kind = FloorplanSourceKinds.XrayTube, Label = "X-ray tube", X = 2.5, Y = 2.2 });

        var design = new ShieldingDesign
        {
            UnitID = unitId, Name = "Radiographic Room 101", Revision = 1, DesignType = "New Installation", Status = "Approved",
            CalculationMethod = ShieldingOptions.MethodRadiographic, Designer = DemoPhysicist,
            WorkloadDistribution = "Rad Room (all barriers)", PatientsPerWeek = 120, WorkloadPerPatient = 2.5, BeamKvp = 100, TubeOutput = 6.0,
            Notes = $"{Marker} NCRP 147 design for a general radiographic room with a chest bucky on the east wall.",
            CreatedDate = today.AddYears(-3).ToUniversalTime()
        };
        return SaveDesign(design, plan, (p, wall, zone, distance) => ArcherCalculator.Calculate(new BarrierInputs(
            design.WorkloadDistribution, design.PatientsPerWeek, design.WorkloadPerPatient,
            IsPrimary: wall.BarrierType == "Primary", Material: wall.Material, Distance: distance, Occupancy: zone?.Occupancy,
            UseFactor: wall.BarrierType == "Primary" ? wall.UseFactor : null, DesignGoal: zone?.DesignGoal,
            Preshielding: wall.Preshielding, CustomPreshielding: null, Kvp: design.BeamKvp, TubeOutput: design.TubeOutput,
            SecondaryComponent: wall.SecondaryKerma, Sources: p.CombinedSourcesFor(wall, design.PatientsPerWeek, design.WorkloadPerPatient))));
    }

    private static ShieldingDesign? AddCtRoom(int unitId, DateTime today)
    {
        var plan = new FloorplanModel();
        Zone(plan, "Corridor", 0, -2.5, 7, 2.5, 0.2, false, "#8E8C99");
        Zone(plan, "CT control room", 7, 0, 3.5, 5.5, 1, true, "#30A46C");
        Zone(plan, "Exam room", 0, 5.5, 7, 3, 0.5, false, "#3E63DD");
        Zone(plan, "Public waiting", -4, 0, 4, 5.5, 0.05, false, "#F76B15");
        Wall(plan, "North wall (corridor)", 0, 0, 7, 0);
        Wall(plan, "East wall (control room)", 7, 0, 7, 5.5);
        Wall(plan, "South wall (exam room)", 7, 5.5, 0, 5.5);
        Wall(plan, "West wall (public waiting)", 0, 5.5, 0, 0);
        plan.Sources.Add(new FloorplanSource { Kind = FloorplanSourceKinds.CtIsocentre, Label = "Isocentre", X = 3.5, Y = 2.75 });

        var design = new ShieldingDesign
        {
            UnitID = unitId, Name = "CT Room 120", Revision = 2, DesignType = "Equipment Replacement", Status = "Approved",
            CalculationMethod = ShieldingOptions.MethodCt, Designer = DemoPhysicist,
            HeadProceduresPerWeek = 30, BodyProceduresPerWeek = 120, HeadDlp = 1000, BodyDlp = 550, CtKvp = 120, CtContrastRepeatPercent = 40,
            Notes = $"{Marker} NCRP 147 DLP method; revision 2 for the scanner replacement.",
            CreatedDate = today.AddYears(-2).ToUniversalTime()
        };
        return SaveDesign(design, plan, (p, wall, zone, distance) => CtShieldingCalculator.Calculate(new CtBarrierInputs(
            design.HeadProceduresPerWeek, design.BodyProceduresPerWeek, design.HeadDlp, design.BodyDlp, design.CtContrastRepeatPercent,
            design.CtKvp, wall.Material, distance, zone?.Occupancy, zone?.DesignGoal, false, p.CtSharesFor(wall))));
    }

    private static ShieldingDesign? AddNmRoom(int unitId, DateTime today)
    {
        var plan = new FloorplanModel();
        Zone(plan, "Corridor", 0, -2.5, 6, 2.5, 0.2, false, "#8E8C99");
        Zone(plan, "Reading room", 6, 0, 3.5, 5, 1, false, "#3E63DD");
        Zone(plan, "Hot lab", 0, 5, 6, 3, 1, true, "#30A46C");
        Zone(plan, "Waiting room", -4, 0, 4, 5, 0.05, false, "#F76B15");
        Wall(plan, "North wall (corridor)", 0, 0, 6, 0);
        Wall(plan, "East wall (reading room)", 6, 0, 6, 5);
        Wall(plan, "South wall (hot lab)", 6, 5, 0, 5);
        Wall(plan, FailingWallName, 0, 5, 0, 0);
        plan.Sources.Add(new FloorplanSource
        {
            Kind = FloorplanSourceKinds.NmSourceLocation, Label = "Camera (patient)", X = 3.2, Y = 2.5, Nuclide = "Tc-99m",
            ActivityMBq = 925, PatientsPerWeek = 25, DelayHours = 2.5, HoursAtLocation = 0.75, VoidsBeforeArriving = true
        });
        plan.Sources.Add(new FloorplanSource
        {
            Kind = FloorplanSourceKinds.NmSourceLocation, Label = "Injection chair", X = 1.0, Y = 4.0, Nuclide = "Tc-99m",
            ActivityMBq = 925, PatientsPerWeek = 25, DelayHours = 0, HoursAtLocation = 0.1
        });

        var design = new ShieldingDesign
        {
            UnitID = unitId, Name = "Nuclear Medicine Camera Room 160", Revision = 1, DesignType = "New Installation", Status = "In Review",
            CalculationMethod = ShieldingOptions.MethodNuclearMedicine, Designer = DemoPhysicist, NmHourlyCheck = true,
            Notes = $"{Marker} AAPM TG-108 method; both source locations combined for every wall.",
            CreatedDate = today.AddMonths(-2).ToUniversalTime()
        };
        return SaveDesign(design, plan, (p, wall, zone, _) => NmShieldingCalculator.Calculate(new NmBarrierInputs(
            p.NmSourcesFor(wall) ?? new List<NmSourceInput>(), wall.Material, zone?.Occupancy, zone?.DesignGoal, true)));
    }

    /// <summary>Works out every wall, specifies the next standard lead sheet, and saves the design with its floorplan.</summary>
    private static ShieldingDesign? SaveDesign(ShieldingDesign design, FloorplanModel plan, BarrierCalculation calculate)
    {
        foreach (var wall in plan.Walls)
        {
            var zone = plan.AdjacentZoneFor(wall);
            var distance = plan.DistanceFor(wall);
            var result = calculate(plan, wall, zone, distance);
            var required = result.Ok ? result.RequiredLeadEquivalent ?? result.RequiredThickness : null;
            var sheet = LeadSheets.FirstOrDefault(s => s.Mm >= (required ?? 1.2));
            var thickness = sheet.Text ?? LeadSheets[^1].Text;
            wall.Thickness = thickness;
            design.Barriers.Add(new ShieldingBarrier
            {
                WallId = wall.Id, Name = wall.Name, BarrierType = wall.BarrierType, AdjacentArea = zone?.Name, Material = wall.Material,
                Distance = distance is { } d ? Math.Round(d, 3) : null, OccupancyFactor = zone?.Occupancy,
                UseFactor = wall.BarrierType == "Primary" ? wall.UseFactor : null, DesignGoal = zone?.DesignGoal,
                Thickness = thickness, SpecifiedThickness = thickness, Preshielding = wall.Preshielding,
                SecondaryKerma = wall.BarrierType == "Primary" ? null : wall.SecondaryKerma,
                RequiredThickness = result.Ok ? result.RequiredThickness : null,
                RequiredLeadEquivalent = result.Ok ? result.RequiredLeadEquivalent : null,
                Notes = result.Ok ? null : result.Problem
            });
        }

        design.FloorplanData = plan.ToJson();
        var manager = new ShieldingManager();
        var id = manager.AddDesign(design);
        return manager.GetDesign(id);
    }

    private static void Zone(FloorplanModel plan, string name, double x, double y, double width, double height, double occupancy,
        bool controlled, string color) =>
        plan.Zones.Add(new FloorplanZone
        {
            Name = name, X = x, Y = y, Width = width, Height = height, Occupancy = occupancy, Controlled = controlled, Color = color
        });

    private static void Wall(FloorplanModel plan, string name, double x1, double y1, double x2, double y2, bool primary = false,
        string kind = WallKinds.Wall) =>
        plan.Walls.Add(new FloorplanWall
        {
            Id = $"demo-w{plan.Walls.Count + 1}", Name = name, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Kind = kind, Material = "Lead",
            BarrierType = primary ? "Primary" : "Secondary", UseFactor = primary ? 0.25 : 1, Preshielding = ShieldingConstantsService.PreshieldNone,
            SecondaryKerma = NcrpTable47.DefaultComponent
        });

    // ------------------------------------------------------------------ verifications

    /// <summary>
    /// A check-source verification of the design: inspection items and two points per barrier, readings derived from
    /// the source's expected dose rate and the specified lead (a little thinner behind the west wall's penetration, so
    /// that wall fails). <paramref name="complete"/> completes and signs it; otherwise it stays a draft with only the
    /// first two barriers surveyed.
    /// </summary>
    private static int AddVerification(int unitId, ShieldingDesign design, TestInstrument source, TestInstrument meter, DateTime date,
        Random random, bool complete)
    {
        var plan = FloorplanModel.FromJson(design.FloorplanData);
        var v = new ShieldingVerification
        {
            DesignId = design.DesignID!.Value, UnitId = unitId, Date = date, Surveyor = DemoPhysicist,
            Method = VerificationMethods.CheckSource, ReadingUnit = ReadingUnits.MicroSievertPerHour, DetectionMode = DetectionModes.Rate,
            Background = 0.12, Barriers = ShieldingVerificationManager.BarriersFromDesign(design),
            Notes = complete
                ? $"Final survey before clinical use. {Marker}"
                : $"Survey in progress: the south and west walls are still to do. {Marker}"
        };
        v.UseCheckSource(source);
        v.UseMeter(meter);

        var energy = ShieldingVerificationCalculator.EnergyFor(v, out _);
        var expectedOpen = ShieldingVerificationCalculator.ExpectedOpenReading(v, 0.35) ?? 140;
        var barriers = complete ? v.Barriers : v.Barriers.Take(2).ToList();
        var order = 0;
        foreach (var barrier in barriers)
        {
            var wall = plan.Walls.FirstOrDefault(w => w.Id == barrier.BarrierKey);
            var failing = string.Equals(barrier.BarrierName, FailingWallName, StringComparison.Ordinal);
            ThicknessParser.TryParse(barrier.SpecifiedThickness, out var specifiedMm, out _);

            foreach (var item in InspectionItems.All)
            {
                var fails = failing && item.Code == InspectionItems.Penetrations;
                v.InspectionItems.Add(new ShieldingInspectionItem
                {
                    BarrierKey = barrier.BarrierKey, ItemCode = item.Code, Result = fails ? InspectionItemResults.Fail : InspectionItemResults.Pass,
                    Notes = fails ? "Electrical box at 1.2 m is not backed with lead." : null, SortOrder = v.InspectionItems.Count
                });
            }

            for (var k = 1; k <= 2; k++)
            {
                var fraction = k / 3.0;
                var thin = failing && k == 2;
                var mm = specifiedMm * (thin ? 0.45 : 1.08);
                var transmission = energy?.Transmission(barrier.Material, mm) ?? 0.5;
                var netOpen = expectedOpen * (1 + Gaussian(random) * 0.02);
                var netShielded = Math.Max(0.01, netOpen * transmission * (1 + Gaussian(random) * 0.01));
                v.Points.Add(new ShieldingVerificationPoint
                {
                    BarrierKey = barrier.BarrierKey, Label = $"{Initial(barrier.BarrierName)}{k}",
                    X = wall is null ? null : wall.X1 + (wall.X2 - wall.X1) * fraction,
                    Y = wall is null ? null : wall.Y1 + (wall.Y2 - wall.Y1) * fraction,
                    SourceDistance = 0.3, DetectorDistance = 0.05,
                    OpenReading = Math.Round(netOpen + v.Background!.Value, 2), ShieldedReading = Math.Round(netShielded + v.Background!.Value, 3),
                    Notes = thin ? "Behind the unbacked electrical box." : null, SortOrder = order++
                });
            }
        }

        ShieldingVerificationCalculator.Evaluate(v, design);
        if (complete) v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        if (complete && v.Id is { } id)
        {
            ShieldingVerificationManager.Sign(id, DemoPhysicist, DemoCredentials, date.AddDays(2));
            // The follow-ups it opened: dated from the survey, and passed to the contractor.
            Db.Execute("UPDATE TestIssues SET OpenedDate = $d WHERE VerificationID = $v", ("$d", date), ("$v", id));
            foreach (var issue in TestIssues.Get(unitId).Where(i => i.SessionId == 0 && i.TestId.StartsWith($"verification:{id}:", StringComparison.Ordinal)))
                TestIssues.Update(issue.Id, TestIssues.Major, "Shielding contractor", date.AddDays(2));
        }
        return 1;
    }

    private static string Initial(string? name) => string.IsNullOrWhiteSpace(name) ? "P" : name.Trim()[..1].ToUpperInvariant();
}
