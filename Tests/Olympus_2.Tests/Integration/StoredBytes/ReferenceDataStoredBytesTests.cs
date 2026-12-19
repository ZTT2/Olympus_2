using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration.StoredBytes;

/// <summary>
/// WP-62 characterisation: every ReferenceDataManager write path stores the same bytes after the move to the Db helpers.
/// The expected text was recorded on the code before the move (private <c>Db(string?)</c>: blank text is NULL, the rest trimmed).
/// </summary>
public class ReferenceDataStoredBytesTests
{
    /// <summary>Recorded on the code before WP-62 (the old write path).</summary>
    private const string ReferenceModelWritesStored = """
        -- ReferenceUnitModels
        ID=integer:1
        Modality=text:'X-Ray'
        Make=text:'Siemens'
        Model=text:'Ysio'
        UnitType=null:NULL
        Data=text:'{"maxKvp":"150"}'
        Notes=text:'first'
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        Sources=text:'{"maxKvp":{"Kind":"Typed","Value":"999","On":"9999-99-99"}}'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- ReferenceUnitModels
        ID=integer:2
        Modality=text:'CT'
        Make=text:'GE'
        Model=text:'Revolution'
        UnitType=text:'CT'
        Data=text:'{}'
        Notes=null:NULL
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        Sources=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- ReferenceUnitModels
        ID=integer:1
        Modality=text:'X-Ray'
        Make=text:'Siemens Healthineers'
        Model=text:'Ysio Max'
        UnitType=text:'X-Ray (Room)'
        Data=text:'{"dapMeter":"Yes"}'
        Notes=null:NULL
        CreatedDate=text:'9999-99-99T99:99:99.9999999Z'
        ModifiedDate=text:'9999-99-99T99:99:99.9999999Z'
        Sources=text:'{"dapMeter":{"Kind":"Typed","Value":"Yes","On":"9999-99-99"}}'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- Units
        ID=integer:1
        SiteID=text:'1'
        Modality=text:'X-Ray (Room)'
        Make=text:'Siemens Healthineers'
        Model=text:'Ysio Max'
        SerialNumber=text:'SN-1'
        ModelNumber=null:NULL
        LocalID=null:NULL
        Department=text:'Radiology'
        Photopath=null:NULL
        Room=text:'3'
        LastTested=null:NULL
        CurrentStatus=null:NULL
        Notes=null:NULL
        Owner=null:NULL
        ReferenceModelID=integer:1
        TestIntervalMonths=null:NULL
        ManufactureDate=null:NULL
        ServiceStatus=null:NULL
        InstallDate=null:NULL
        AcceptanceTestDate=null:NULL
        SoftwareVersion=null:NULL
        Location=null:NULL
        ServiceContact=null:NULL
        ServiceContract=null:NULL
        RetiredDate=null:NULL
        RetiredReason=null:NULL
        ReplacedByUnitID=null:NULL
        WarrantyEndDate=null:NULL
        ServiceContractEndDate=null:NULL
        Features=null:NULL
        DetectorSerial=null:NULL
        TubeSerial=null:NULL
        MergedIntoID=null:NULL
        MergedDate=null:NULL
        MergedBy=null:NULL
        MergedValues=null:NULL
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'1'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'Siemens Ysio, X-Ray'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:4
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'2'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'GE Revolution, CT'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:5
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Make'
        OldValue=text:'Siemens'
        NewValue=text:'Siemens Healthineers'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:6
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Model'
        OldValue=text:'Ysio'
        NewValue=text:'Ysio Max'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:7
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'UnitType'
        OldValue=null:NULL
        NewValue=text:'X-Ray (Room)'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:8
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Notes'
        OldValue=text:'first'
        NewValue=text:''
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:9
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Value dapMeter'
        OldValue=null:NULL
        NewValue=text:'Yes'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:10
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Value maxKvp'
        OldValue=text:'150'
        NewValue=null:NULL
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:12
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'ReferenceModel'
        EntityID=text:'2'
        Action=text:'Deleted'
        Field=text:'Model'
        OldValue=text:'GE Revolution, CT'
        NewValue=null:NULL
        EntityUid=null:xxxx
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:11
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Unit'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Make/Model'
        OldValue=text:'Siemens / Ysio'
        NewValue=text:'Siemens Healthineers / Ysio Max'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'

        """;

    [Fact]
    public void Reference_model_writes_store_the_same_bytes()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var model = new ReferenceModel { Modality = ModalityGroup.XRay, Make = " Siemens ", Model = "Ysio ", UnitType = "  ", Notes = " first " };
        model["maxKvp"] = "150";
        var id = ReferenceDataManager.AddReferenceModel(model);
        var other = ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution", UnitType = Modalities.CT });
        DeleteChecks.Run(db, $"UPDATE Units SET ReferenceModelID = {id} WHERE ID = {unit.id}");
        var stored = StoredRows.Dump("ReferenceUnitModels", "1 = 1", clock: ["CreatedDate", "ModifiedDate", "Sources"]);

        var loaded = ReferenceDataManager.GetReferenceModel(id)!;
        loaded.Make = " Siemens Healthineers";
        loaded.Model = "Ysio Max";
        loaded.UnitType = Modalities.XRayRoom;
        loaded.Notes = "";
        loaded["maxKvp"] = null;
        loaded["dapMeter"] = "Yes";
        ReferenceDataManager.UpdateReferenceModel(loaded);
        Assert.Equal(1, ReferenceDataManager.CountLinkedUnits(id));
        ReferenceDataManager.DeleteReferenceModel(other);
        stored += StoredRows.Dump("ReferenceUnitModels", "1 = 1", clock: ["CreatedDate", "ModifiedDate", "Sources"])
                  + StoredRows.Dump("Units", $"ID = {unit.id}", clock: ["CreatedDate", "ModifiedDate"]);

        // WP-70 (A05-03, owner-approved): the rename's audit row for the linked unit follows the model's own rows.
        StoredRows.Same(ReferenceModelWritesStored, stored + StoredRows.Audit("ReferenceModel")
                                                    + StoredRows.Dump("AuditLog", "Entity = 'Unit' AND Field = 'Make/Model'", clock: ["At"]));
    }

    /// <summary>Recorded on the code before WP-62 (the old write path).</summary>
    private const string ResourceWritesStoreStored = """
        -- Resources
        ID=integer:1
        Modality=text:'CT'
        SubType=text:'Publication'
        Title=text:'AAPM Report 233'
        FilePath=null:NULL
        Url=text:'https://example.org/report'
        Publisher=null:NULL
        Year=text:'2019'
        Description=null:NULL
        AddedDate=text:'9999-99-99T99:99:99.9999999Z'
        ReviewDate=null:NULL
        SupersededByID=null:NULL
        SharedWithClients=integer:0
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- Resources
        ID=integer:1
        Modality=text:'CT'
        SubType=text:'Publication'
        Title=text:'AAPM TG-233'
        FilePath=null:NULL
        Url=text:'https://example.org/tg233'
        Publisher=text:'AAPM'
        Year=text:'2019'
        Description=text:'Performance evaluation'
        AddedDate=text:'9999-99-99T99:99:99.9999999Z'
        ReviewDate=null:NULL
        SupersededByID=null:NULL
        SharedWithClients=integer:0
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:1
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Created'
        Field=null:NULL
        OldValue=null:NULL
        NewValue=text:'AAPM Report 233,  Publication , CT'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:2
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'SubType'
        OldValue=text:'Publication'
        NewValue=text:' Publication '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:3
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Title'
        OldValue=text:'AAPM Report 233'
        NewValue=text:'AAPM TG-233'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:4
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Url'
        OldValue=text:'https://example.org/report'
        NewValue=text:'https://example.org/tg233'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:5
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Publisher'
        OldValue=null:NULL
        NewValue=text:' AAPM '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:6
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Year'
        OldValue=text:'2019'
        NewValue=text:' 2019 '
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:7
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Changed'
        Field=text:'Description'
        OldValue=null:NULL
        NewValue=text:'Performance evaluation'
        EntityUid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        -- AuditLog
        ID=integer:8
        At=text:'9999-99-99T99:99:99.9999999Z'
        UserName=text:'(not signed in)'
        Entity=text:'Resource'
        EntityID=text:'1'
        Action=text:'Deleted'
        Field=text:'Title'
        OldValue=text:'AAPM TG-233'
        NewValue=null:NULL
        EntityUid=null:xxxx
        Hash=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'
        Uid=text:'xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx'

        """;

    [Fact]
    public void Resource_writes_store_the_same_bytes()
    {
        using var db = TestDatabase.Create();
        var item = new ResourceItem
        {
            Modality = ModalityGroup.CT, SubType = " Publication ", Title = " AAPM Report 233 ", FilePath = null,
            Url = " https://example.org/report ", Publisher = "", Year = " 2019 ", Description = "  "
        };
        var id = ReferenceDataManager.AddResource(item);
        var stored = StoredRows.Dump("Resources", $"ID = {id}", clock: ["AddedDate"]);

        item.Title = "AAPM TG-233";
        item.Publisher = " AAPM ";
        item.Url = "https://example.org/tg233";
        item.Description = "Performance evaluation";
        ReferenceDataManager.UpdateResource(item);
        stored += StoredRows.Dump("Resources", $"ID = {id}", clock: ["AddedDate"]);
        ReferenceDataManager.DeleteResource(item);
        stored += StoredRows.Dump("Resources", $"ID = {id}");

        StoredRows.Same(ResourceWritesStoreStored, stored + StoredRows.Audit("Resource", id));
    }
}
