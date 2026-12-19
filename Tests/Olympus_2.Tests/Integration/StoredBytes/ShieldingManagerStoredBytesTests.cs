using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration.StoredBytes;

/// <summary>
/// WP-62 characterisation: the shielding design write paths store the same bytes after the move to the Db helpers. The
/// expected text was recorded on the code before the move. <c>ShieldingManager.Db(object?)</c> stays (plan rule 16): it
/// passes values through as they are, and the hourly-check flag and the two dates are converted by hand.
/// </summary>
public class ShieldingManagerStoredBytesTests
{
    private const string Designs = "ShieldingDesigns";
    private const string Barriers = "ShieldingBarriers";

    /// <summary>Recorded on the code before WP-62 (the old write path).</summary>
    private const string AddingUpdatingAndStored = """
        -- ShieldingDesigns
        ID=integer:1
        UnitID=integer:1
        Name=text:' Room 3 '
        Revision=integer:1
        DesignType=text:'Radiographic'
        Status=text:'Draft'
        Designer=text:''
        WorkloadDistribution=text:'Rad Room (all barriers)'
        PatientsPerWeek=real:120.0
        WorkloadPerPatient=real:2.5
        Notes=null:NULL
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        FloorplanImagePath=null:NULL
        FloorplanData=text:'{"walls":[]}'
        BeamKvp=integer:120
        TubeOutput=real:4.7
        CalculationMethod=text:'NCRP 147'
        HeadProceduresPerWeek=real:0.1
        BodyProceduresPerWeek=real:0.001
        HeadDlp=real:1050.0
        BodyDlp=null:NULL
        CtKvp=integer:0
        CtContrastRepeatPercent=real:33.333333333333336
        NmHourlyCheck=integer:0
        OutsideDesigner=text:' '
        OutsideCompany=text:'Acme'
        OutsideReportReference=null:NULL
        Version=integer:1
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- ShieldingBarriers
        ID=integer:1
        DesignID=integer:1
        Name=text:'Wall A'
        BarrierType=text:'Primary'
        AdjacentArea=text:'Office'
        Material=text:'Lead'
        Distance=real:2.1
        OccupancyFactor=real:1.0
        UseFactor=real:0.25
        DesignGoal=real:0.02
        Thickness=text:'1/16" Pb'
        Notes=text:''
        SpecifiedThickness=text:'1.6 mm'
        RequiredByDesigner=text:'Yes'
        WallId=text:'w1'
        Preshielding=text:'None'
        PreshieldingCustom=null:NULL
        SecondaryKerma=text:'0.1'
        RequiredThickness=real:0.51234567890123395
        RequiredLeadEquivalent=real:0.0
        -- ShieldingBarriers
        ID=integer:2
        DesignID=integer:1
        Name=text:'Door'
        BarrierType=null:NULL
        AdjacentArea=null:NULL
        Material=null:NULL
        Distance=null:NULL
        OccupancyFactor=null:NULL
        UseFactor=null:NULL
        DesignGoal=null:NULL
        Thickness=null:NULL
        Notes=null:NULL
        SpecifiedThickness=null:NULL
        RequiredByDesigner=null:NULL
        WallId=null:NULL
        Preshielding=null:NULL
        PreshieldingCustom=null:NULL
        SecondaryKerma=null:NULL
        RequiredThickness=null:NULL
        RequiredLeadEquivalent=null:NULL
        -- ShieldingDesigns
        ID=integer:1
        UnitID=integer:1
        Name=text:' Room 3 '
        Revision=integer:1
        DesignType=text:'Radiographic'
        Status=text:'Draft'
        Designer=text:''
        WorkloadDistribution=text:'Rad Room (all barriers)'
        PatientsPerWeek=null:NULL
        WorkloadPerPatient=real:2.5
        Notes=text:' checked '
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        FloorplanImagePath=null:NULL
        FloorplanData=text:'{"walls":[]}'
        BeamKvp=integer:120
        TubeOutput=real:4.7
        CalculationMethod=text:'NCRP 147'
        HeadProceduresPerWeek=real:0.1
        BodyProceduresPerWeek=real:0.001
        HeadDlp=real:1050.0
        BodyDlp=null:NULL
        CtKvp=integer:0
        CtContrastRepeatPercent=real:33.333333333333336
        NmHourlyCheck=integer:1
        OutsideDesigner=text:' '
        OutsideCompany=text:'Acme'
        OutsideReportReference=null:NULL
        Version=integer:1
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- ShieldingBarriers
        ID=integer:3
        DesignID=integer:1
        Name=text:'Wall A'
        BarrierType=text:'Primary'
        AdjacentArea=text:'Office'
        Material=text:'Lead'
        Distance=real:2.1
        OccupancyFactor=real:1.0
        UseFactor=real:0.25
        DesignGoal=real:0.02
        Thickness=text:'2 mm'
        Notes=text:''
        SpecifiedThickness=text:'1.6 mm'
        RequiredByDesigner=text:'Yes'
        WallId=text:'w1'
        Preshielding=text:'None'
        PreshieldingCustom=null:NULL
        SecondaryKerma=text:'0.1'
        RequiredThickness=real:0.51234567890123395
        RequiredLeadEquivalent=real:0.0
        -- ShieldingBarriers
        ID=integer:4
        DesignID=integer:1
        Name=text:'Floor'
        BarrierType=null:NULL
        AdjacentArea=null:NULL
        Material=null:NULL
        Distance=real:4.0
        OccupancyFactor=real:0.05
        UseFactor=null:NULL
        DesignGoal=null:NULL
        Thickness=null:NULL
        Notes=null:NULL
        SpecifiedThickness=null:NULL
        RequiredByDesigner=null:NULL
        WallId=null:NULL
        Preshielding=null:NULL
        PreshieldingCustom=null:NULL
        SecondaryKerma=null:NULL
        RequiredThickness=null:NULL
        RequiredLeadEquivalent=null:NULL
        -- ShieldingDesigns
        ID=integer:2
        UnitID=integer:1
        Name=text:' Room 3 '
        Revision=integer:2
        DesignType=text:'Radiographic'
        Status=text:'Draft'
        Designer=text:''
        WorkloadDistribution=text:'Rad Room (all barriers)'
        PatientsPerWeek=null:NULL
        WorkloadPerPatient=real:2.5
        Notes=text:' checked '
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        FloorplanImagePath=null:NULL
        FloorplanData=text:'{"Walls":[],"Zones":[],"Items":[],"Sources":[],"GridSize":0.25,"GridOpacity":1,"OccupiedPointOffset":0.3,"UnderlayPath":null,"UnderlayWidth":20,"UnderlayOpacity":0.45}'
        BeamKvp=integer:120
        TubeOutput=real:4.7
        CalculationMethod=text:'NCRP 147'
        HeadProceduresPerWeek=real:0.1
        BodyProceduresPerWeek=real:0.001
        HeadDlp=real:1050.0
        BodyDlp=null:NULL
        CtKvp=integer:0
        CtContrastRepeatPercent=real:33.333333333333336
        NmHourlyCheck=integer:1
        OutsideDesigner=text:' '
        OutsideCompany=text:'Acme'
        OutsideReportReference=null:NULL
        Version=integer:1
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- ShieldingBarriers
        ID=integer:5
        DesignID=integer:2
        Name=text:'Wall A'
        BarrierType=text:'Primary'
        AdjacentArea=text:'Office'
        Material=text:'Lead'
        Distance=real:2.1
        OccupancyFactor=real:1.0
        UseFactor=real:0.25
        DesignGoal=real:0.02
        Thickness=text:'2 mm'
        Notes=text:''
        SpecifiedThickness=text:'1.6 mm'
        RequiredByDesigner=text:'Yes'
        WallId=text:'w1'
        Preshielding=text:'None'
        PreshieldingCustom=null:NULL
        SecondaryKerma=text:'0.1'
        RequiredThickness=real:0.51234567890123395
        RequiredLeadEquivalent=real:0.0
        -- ShieldingBarriers
        ID=integer:6
        DesignID=integer:2
        Name=text:'Floor'
        BarrierType=null:NULL
        AdjacentArea=null:NULL
        Material=null:NULL
        Distance=real:4.0
        OccupancyFactor=real:0.05
        UseFactor=null:NULL
        DesignGoal=null:NULL
        Thickness=null:NULL
        Notes=null:NULL
        SpecifiedThickness=null:NULL
        RequiredByDesigner=null:NULL
        WallId=null:NULL
        Preshielding=null:NULL
        PreshieldingCustom=null:NULL
        SecondaryKerma=null:NULL
        RequiredThickness=null:NULL
        RequiredLeadEquivalent=null:NULL
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'1'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'Room 3 Rev 1, unit S/N SN-1'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:4
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Notes'
        OldValue=null:NULL
        NewValue=text:' checked '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:5
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'PatientsPerWeek'
        OldValue=text:'120'
        NewValue=null:NULL
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:6
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'NmHourlyCheck'
        OldValue=text:'False'
        NewValue=text:'True'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:7
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Barrier w1 · Thickness'
        OldValue=text:'1/16" Pb'
        NewValue=text:'2 mm'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:8
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Barrier Door#1'
        OldValue=text:'Door'
        NewValue=text:'removed'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:9
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Barrier Floor#1'
        OldValue=null:NULL
        NewValue=text:'added'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:10
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ShieldingDesign'
        EntityID=text:'2'
        Action=text:'Created'
        Field=text:'Revision'
        OldValue=null:NULL
        NewValue=text:'Room 3 Rev 2 from Room 3 Rev 1, unit S/N SN-1'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'

        """;

    [Fact]
    public void Adding_updating_and_revising_a_design_store_the_same_bytes()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var design = new ShieldingDesign
        {
            UnitID = unit.id, Name = " Room 3 ", Revision = 1, DesignType = "Radiographic", Status = "Draft", Designer = "",
            WorkloadDistribution = "Rad Room (all barriers)", PatientsPerWeek = 120, WorkloadPerPatient = 2.5, Notes = null,
            FloorplanImagePath = null, FloorplanData = "{\"walls\":[]}", BeamKvp = 120, TubeOutput = 4.7, CalculationMethod = "NCRP 147",
            HeadProceduresPerWeek = 0.1, BodyProceduresPerWeek = 1e-3, HeadDlp = 1050, BodyDlp = null, CtKvp = 0,
            CtContrastRepeatPercent = 33.333333333333336, NmHourlyCheck = false, OutsideDesigner = " ", OutsideCompany = "Acme", OutsideReportReference = null,
            Barriers =
            {
                new ShieldingBarrier
                {
                    Name = "Wall A", BarrierType = "Primary", AdjacentArea = "Office", Material = "Lead", Distance = 2.1, OccupancyFactor = 1,
                    UseFactor = 0.25, DesignGoal = 0.02, Thickness = "1/16\" Pb", Notes = "", WallId = "w1", Preshielding = "None",
                    PreshieldingCustom = null, RequiredThickness = 0.512345678901234, RequiredLeadEquivalent = 0, SecondaryKerma = "0.1",
                    SpecifiedThickness = "1.6 mm", RequiredByDesigner = "Yes"
                },
                new ShieldingBarrier { Name = "Door", Material = null, Distance = null }
            }
        };
        var id = ShieldingManager.AddDesign(design);
        var stored = StoredRows.Dump(Designs, $"ID = {id}", clock: ["CreatedDate", "ModifiedDate"]) + StoredRows.Dump(Barriers, $"DesignID = {id}");

        design.Notes = " checked ";
        design.NmHourlyCheck = true;
        design.PatientsPerWeek = null;
        design.Barriers.RemoveAt(1);
        design.Barriers[0].Thickness = "2 mm";
        design.Barriers.Add(new ShieldingBarrier { Name = "Floor", Distance = 4, OccupancyFactor = 0.05 });
        ShieldingManager.UpdateDesign(design);
        stored += StoredRows.Dump(Designs, $"ID = {id}", clock: ["CreatedDate", "ModifiedDate"]) + StoredRows.Dump(Barriers, $"DesignID = {id}");

        var revision = ShieldingManager.NewRevision(id);
        stored += StoredRows.Dump(Designs, $"ID = {revision}", clock: ["CreatedDate", "ModifiedDate"]) + StoredRows.Dump(Barriers, $"DesignID = {revision}");
        Assert.Equal(2, ShieldingManager.GetDesignsForUnit(unit.id).Count);
        Assert.Equal(2, ShieldingManager.GetDesignCountsByUnit()[unit.id!.Value]);

        StoredRows.Same(AddingUpdatingAndStored, stored + StoredRows.Audit(ShieldingManager.DesignEntity));
    }
}
