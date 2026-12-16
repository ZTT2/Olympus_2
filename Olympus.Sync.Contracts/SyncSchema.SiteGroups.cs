namespace Olympus.Sync.Contracts;

/// <summary>The tables of the site groups that came after <c>HealthSystems</c> itself (catalogue 74). Staff only.</summary>
public static partial class SyncSchema
{
    private static TableDef[] SiteGroupTableDefs() =>
    [
        Root(SiteGroupImageRules.Table, SyncGroup.EditableRecords, "ID# HealthSystemID>HealthSystems Image ModifiedDate ModifiedBy", natural: [SiteGroupImageRules.GroupColumn],
            note: "The picture of a site group (D378): a PNG of at most 256 x 256 pixels and 100 KB (SiteGroupImageRules; the service checks each write). One row per group, apart "+
                  "from HealthSystems so that a rename and a picture set on two computers both stay and an older app can't erase it. It goes with its group and never keeps or "+
                  "brings back a group. Staff only.")
    ];
}
