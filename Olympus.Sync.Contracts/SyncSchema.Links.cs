namespace Olympus.Sync.Contracts;

/// <summary>The table of service engineers' answers (Q91, catalogue 76). Staff only: no client or trainee account ever receives one.</summary>
public static partial class SyncSchema
{
    private static TableDef[] LinkTableDefs() =>
    [
        Root(EngineerFixes.Table, SyncGroup.EditableRecords,
            "ID# TestIssueUid UnitUid LinkUid FollowUp UnitLabel ProblemText AskedBy EngineerName Company WorkDone Parts FixDate FileName ReceivedDate " +
            "State DecidedBy DecidedDate DecisionNote ServiceCallUid",
            note: "Q91: what a service engineer wrote through an expiring link, as it came from outside (plain text, not checked). Written by the sync service only; staff set State " +
                  "(New, then Accepted or Dismissed) once. The follow-up, the unit and the service call are named by Uid as text, so the row outlives them. Its service report is a " +
                  "RecordAttachments row on it. Only an administrator deletes one. Staff only.")
    ];
}
