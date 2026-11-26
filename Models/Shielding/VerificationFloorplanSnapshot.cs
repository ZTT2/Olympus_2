using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Shielding;

/// <summary>
/// The floor plan a shielding verification was surveyed on (WP-03e, architecture.md D127): the design's
/// <see cref="ShieldingDesign.FloorplanData"/> (the plan JSON as stored, with its file paths) and
/// <see cref="ShieldingDesign.FloorplanImagePath"/> at the last save before signing. Stored as JSON in
/// <c>ShieldingVerifications.FloorplanSnapshot</c>; null there means a verification saved before snapshots existed.
/// </summary>
public sealed record VerificationFloorplanSnapshot(string? FloorplanData, string? FloorplanImagePath)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    /// <summary>The snapshot of a design as it is now.</summary>
    public static VerificationFloorplanSnapshot Of(ShieldingDesign design) => new(design.FloorplanData, design.FloorplanImagePath);

    /// <summary>
    /// The snapshot a report or the verification editor draws: a Complete or Signed verification's stored one; null (draw
    /// today's design) for a Draft, which is still being surveyed, and for a row saved before snapshots existed.
    /// </summary>
    public static VerificationFloorplanSnapshot? DrawnFor(ShieldingVerification verification) =>
        verification.IsComplete ? FromJson(verification.FloorplanSnapshot) : null;

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>The stored snapshot, or null when there is none or it can't be read.</summary>
    public static VerificationFloorplanSnapshot? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<VerificationFloorplanSnapshot>(json, Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Takes the snapshot of the stored design, read inside the caller's transaction (an empty one if the design is gone),
    /// with its image files copied into the verification's own folder (<see cref="Services.VerificationFloorplanFiles.Copy"/>).
    /// </summary>
    internal static VerificationFloorplanSnapshot Take(SqliteTransaction transaction, int designId, int verificationId,
        Services.VerificationFloorplanFiles.PendingCopies copies)
    {
        var rows = Db.Query(transaction, "SELECT FloorplanData, FloorplanImagePath FROM ShieldingDesigns WHERE ID = $id",
            r => new VerificationFloorplanSnapshot(r.Str(0), r.Str(1)), ("$id", designId));
        return copies.Track(Services.VerificationFloorplanFiles.Copy(verificationId, rows.Count > 0 ? rows[0] : new VerificationFloorplanSnapshot(null, null)));
    }

    /// <summary>
    /// The snapshot's JSON with every file path cut to its file name, for the audit trail: a re-save that copies the same
    /// drawing into a new folder is not a change.
    /// </summary>
    internal static string? AuditForm(string? json)
    {
        if (FromJson(json) is not { } snapshot) return json;
        static string? Name(string? path) => string.IsNullOrWhiteSpace(path) ? path : System.IO.Path.GetFileName(path.Replace('\\', '/'));
        var plan = string.IsNullOrWhiteSpace(snapshot.FloorplanData) ? null : FloorplanModel.FromJson(snapshot.FloorplanData);
        if (plan is not null)
        {
            plan.UnderlayPath = Name(plan.UnderlayPath);
            foreach (var item in plan.Items) item.ImagePath = Name(item.ImagePath);
        }

        return new VerificationFloorplanSnapshot(plan?.ToJson() ?? snapshot.FloorplanData, Name(snapshot.FloorplanImagePath)).ToJson();
    }
}
