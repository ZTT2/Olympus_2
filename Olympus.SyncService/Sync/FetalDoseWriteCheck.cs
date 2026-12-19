using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The service's check on fetal dose requests (B3.08, D-NEW-B3G2a), for every account, administrators included: the patient only while the
/// practice allows it (<see cref="FetalDoseWrites.PatientDetailsProblem"/>); the request and the account that asked never change once stored, so
/// nobody moves a patient to another account; and a letter, once answered, changes only with a new <c>AnsweredDate</c> (a deliberate re-answer).
/// When the practice turns patient details off, <see cref="ClearPatients"/> empties the patient of every live row. History, conflicts and deleted
/// copies keep neither the patient nor the letter, only the letter's SHA-256 (<see cref="WithoutPatient"/>).
/// </summary>
public static class FetalDoseWriteCheck
{
    /// <summary>The columns that are set once: the request the row belongs to and the account that asked.</summary>
    public static IReadOnlyList<string> FixedColumns { get; } = ["RequestID", "CreatedByUserID"];

    public const string LetterColumn = "Letter", AnsweredDateColumn = "AnsweredDate";

    /// <summary>The key, beside <c>row</c>, under which a kept version notes the SHA-256 of the letter it had.</summary>
    public const string LetterHashKey = "letterSha256";

    private static readonly string SettingUid = SyncUid.Deterministic(AppSettingScope.Table, FetalDoseWrites.PatientDetailsSettingKey);

    public static bool Covers(string table) => string.Equals(table, FetalDoseWrites.Table, StringComparison.OrdinalIgnoreCase);

    public static bool Allows(Account account, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows)
    {
        var row = SyncPayload.Row(merged);
        var before = storedPayload is null ? null : SyncPayload.Row(storedPayload);
        if (FetalDoseWrites.PatientDetailsProblem(row, before, PatientDetailsOn(rows),
                isClientInsert: !AccessLevel.IsStaff(account.AccessLevel) && stored is not { Deleted: false }) is not null) return false;
        if (before is null) return true;
        if (FixedColumns.Any(c => !Same(row[c], before[c]))) return false;
        return before[AnsweredDateColumn] is null || Same(row[LetterColumn], before[LetterColumn]) || !Same(row[AnsweredDateColumn], before[AnsweredDateColumn]);
    }

    /// <summary>
    /// The practice setting that lets fetal dose requests carry the patient, from the service's own row: on without one, off only when an
    /// administrator stored an off value (<see cref="FetalDoseWrites.IsOffValue"/>).
    /// </summary>
    public static bool PatientDetailsOn(IRowWriter? rows) => rows?.Find(SettingUid) is not { } setting || IsOn(setting);

    /// <summary>
    /// After a write of the patient details setting that turned it off: every live request row loses its patient (MRN, name, birth date), with a
    /// new <c>Seq</c>, so every computer pulls the cleared row. A request keeps its reference, exams and letter.
    /// </summary>
    public static void ClearPatients(IRowWriter w, StoredRow written, StoredRow? before, DateTimeOffset now, string changedBy)
    {
        if (written.Uid != SettingUid || IsOn(written) || (before is not null && !IsOn(before))) return;
        foreach (var uid in w.LiveUidsOf(FetalDoseWrites.Table))
        {
            if (w.Find(uid) is not { Deleted: false } current) continue;
            var payload = JsonNode.Parse(current.Payload)!.AsObject();
            var fields = SyncPayload.Row(payload);
            var changed = false;
            foreach (var column in FetalDoseWrites.PatientColumns.Where(c => fields[c] is not null))
            {
                fields[column] = null;
                changed = true;
            }
            if (!changed) continue;
            w.AddHistory(current, "replaced", now);
            w.Put(current with { Seq = w.AllocateSeq(), Payload = SyncPayload.Canonical(payload), PayloadHash = SyncPayload.Hash(payload), ChangedAt = now,
                                 DeviceChangedAt = now, ChangedBy = changedBy }, null);
        }
    }

    /// <summary>A kept version without its patient and its letter; the letter's SHA-256 is noted beside the row (<see cref="LetterHashKey"/>).</summary>
    public static string WithoutPatient(string payload)
    {
        var root = JsonNode.Parse(payload)!.AsObject();
        var row = SyncPayload.Row(root);
        var changed = false;
        if (row[LetterColumn] is JsonObject { Count: 1 } blob && blob["blob"] is JsonValue v && v.TryGetValue<string>(out var base64))
        {
            try
            {
                root[LetterHashKey] = Convert.ToHexStringLower(SHA256.HashData(Convert.FromBase64String(base64)));
            }
            catch (FormatException)
            {
                root[LetterHashKey] = null;
            }
        }
        foreach (var column in FetalDoseWrites.PatientColumns.Append(LetterColumn))
            if (row[column] is not null)
            {
                row[column] = null;
                changed = true;
            }
        return changed ? SyncPayload.Canonical(root) : payload;
    }

    private static bool IsOn(StoredRow setting) =>
        setting.Deleted || !string.Equals(setting.Table, AppSettingScope.Table, StringComparison.OrdinalIgnoreCase)
        || !FetalDoseWrites.IsOffValue(SyncPayload.Row(JsonNode.Parse(setting.Payload)!.AsObject())["Value"]);

    private static bool Same(JsonNode? a, JsonNode? b) => SyncPayload.Canonical(a) == SyncPayload.Canonical(b);
}
