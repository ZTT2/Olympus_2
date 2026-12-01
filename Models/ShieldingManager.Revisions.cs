using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>
/// The lock on an Approved design (WP-03e, architecture.md D127): <see cref="UpdateDesign"/> refuses it, <see cref="NewRevision"/>
/// copies it to a Draft with the next revision number, and <see cref="ReturnToDraft"/> is the administrator's way back.
/// </summary>
public static partial class ShieldingManager
{
    /// <summary>The stored statuses that lock a design: Approved, and Archived (an archived design was approved, or is retired).</summary>
    internal const string ApprovedStatus = "Approved", ArchivedStatus = "Archived";

    /// <summary>A stored status that locks the design (Approved or Archived).</summary>
    public static bool IsLockedStatus(string? status) =>
        string.Equals(status, ApprovedStatus, StringComparison.OrdinalIgnoreCase) || string.Equals(status, ArchivedStatus, StringComparison.OrdinalIgnoreCase);

    /// <summary>What a save of an Archived design is refused with.</summary>
    public const string ArchivedLockMessage = "This design is archived and locked. Start a new revision to change it.";

    /// <summary>What a save of an Approved design is refused with (also shown in the editor when it opens one).</summary>
    public const string ApprovedLockMessage = "This design is approved and locked. Start a new revision to change it.";

    /// <summary>Throws <see cref="LockMessage"/> when the STORED design is Approved or Archived, inside the caller's transaction.</summary>
    private static void EnsureNotApproved(SqliteTransaction transaction, int designId)
    {
        var stored = Olympus_2.Data.Db.Query(transaction, "SELECT Status FROM ShieldingDesigns WHERE ID = $id", r => r.Str(0), ("$id", designId));
        if (stored is [var status] && IsLockedStatus(status))
            throw new InvalidOperationException(LockMessage(status));
    }

    /// <summary>Why an Approved or Archived design can't be deleted (D127).</summary>
    internal static string DeleteLockMessage(string designLabel, string? status) =>
        $"The design \"{designLabel}\" is {status?.ToLowerInvariant()}. Return it to Draft first to delete it.";

    /// <summary>
    /// Throws when the unit has an Approved or Archived design, naming it (D127): a unit is deleted with its designs, so it
    /// can't be deleted while one of them is locked. Read inside the caller's transaction.
    /// </summary>
    internal static void EnsureNoLockedDesigns(SqliteTransaction transaction, int unitId, string unitLabel)
    {
        var locked = Olympus_2.Data.Db.Query(transaction,
            "SELECT Name, Revision, Status FROM ShieldingDesigns WHERE UnitID = $u AND Status IN ($a, $r) ORDER BY ID",
            r => (Name: r.Str(0), Revision: r.Int(1), Status: r.Str(2)), ("$u", unitId), ("$a", ApprovedStatus), ("$r", ArchivedStatus));
        if (locked.Count == 0) return;
        var first = locked[0];
        throw new InvalidOperationException(
            $"This unit ({unitLabel}) has the {first.Status?.ToLowerInvariant()} shielding design \"{DesignLabel(first.Name, first.Revision)}\"" +
            (locked.Count > 1 ? $" and {locked.Count - 1} more approved or archived" : "") +
            ". Return it to Draft first to delete the unit.");
    }

    /// <summary>The refusal for a locked status.</summary>
    public static string LockMessage(string? status) =>
        string.Equals(status, ArchivedStatus, StringComparison.OrdinalIgnoreCase) ? ArchivedLockMessage : ApprovedLockMessage;

    /// <summary>
    /// Copies a design and its barriers to a new Draft with the next revision number (one above the highest revision of
    /// the unit's designs with the same name) and returns its ID. The source is not changed. The floorplan image, the
    /// imported drawing and inserted images are copied to new files first, because the editor rewrites a design's files
    /// in place when it saves; the copies are removed again if the database write fails. One transaction, one audit row
    /// (on the new design) naming the source revision.
    /// </summary>
    public static int NewRevision(int designId)
    {
        ClientAccess.EnsureCanEdit();
        var source = LoadDesign(designId) ?? throw new InvalidOperationException("This shielding design no longer exists.");
        EnsureNmNotBlocked(source);

        var copies = new List<string>();
        var revision = CopyForRevision(source, copies);
        try
        {
            using var connection = Olympus_2.Data.Db.Open();
            using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
            var highest = Olympus_2.Data.Db.Query(transaction,
                "SELECT MAX(Revision) FROM ShieldingDesigns WHERE UnitID = $unit AND TRIM(LOWER(Name)) = TRIM(LOWER($name))",
                r => r.Int(0), ("$unit", source.UnitID), ("$name", source.Name ?? string.Empty)).FirstOrDefault();
            revision.Revision = Math.Max(highest ?? 0, source.Revision ?? 0) + 1;
            InsertDesign(transaction, revision);
            AuditTrail.Record(transaction, DesignEntity, revision.DesignID!.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
                "Revision", null, $"{DesignLabel(revision.Name, revision.Revision)} from {DesignLabel(source.Name, source.Revision)}, unit {UnitLabelOrBlank(transaction, revision.UnitID)}");
            transaction.Commit();
        }
        catch
        {
            foreach (var copy in copies) Services.ImageService.DeleteStored(copy, GlobalConfig.assetPath_Shielding, directlyIn: true);
            throw;
        }

        return revision.DesignID!.Value;
    }

    /// <summary>
    /// Takes an Approved or Archived design back to Draft: administrators only, with a reason, audited (Status Approved →
    /// "Draft (reason: …)"). The stored status is checked inside the transaction.
    /// </summary>
    public static void ReturnToDraft(int designId, string reason)
    {
        ClientAccess.EnsureCanEdit();
        ClientAccess.EnsureAdministrator("Only an administrator can take an approved shielding design back to Draft.");
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Give a reason for taking the design back to Draft.", nameof(reason));

        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        var stored = Olympus_2.Data.Db.Query(transaction, "SELECT Status FROM ShieldingDesigns WHERE ID = $id", r => r.Str(0), ("$id", designId));
        if (stored is not [var status] || !IsLockedStatus(status))
            throw new InvalidOperationException("Only an approved or archived design can be taken back to Draft.");
        Olympus_2.Data.Db.Execute(transaction, "UPDATE ShieldingDesigns SET Status = $draft, ModifiedDate = $modified WHERE ID = $id",
            ("$draft", DraftStatus), ("$id", designId), ("$modified", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, DesignEntity, designId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "Status", status, $"{DraftStatus} (reason: {reason.Trim()})");
        transaction.Commit();
    }

    /// <summary>
    /// Archives an Approved design: a status-only change (Status and ModifiedDate; nothing else is written), guarded by
    /// <c>Status = 'Approved'</c>, with one Changed audit row (Status Approved → Archived). An archived design stays locked.
    /// </summary>
    public static void ArchiveDesign(int designId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Olympus_2.Data.Db.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        var changed = Olympus_2.Data.Db.Execute(transaction,
            "UPDATE ShieldingDesigns SET Status = $archived, ModifiedDate = $modified WHERE ID = $id AND Status = $approved",
            ("$archived", ArchivedStatus), ("$approved", ApprovedStatus), ("$id", designId),
            ("$modified", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
        if (changed != 1) throw new InvalidOperationException("Only an approved design can be archived here.");
        AuditTrail.Record(transaction, DesignEntity, designId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
            "Status", ApprovedStatus, ArchivedStatus);
        transaction.Commit();
    }

    /// <summary>The Draft copy of <paramref name="source"/> with its own copies of the floorplan files (added to <paramref name="copies"/>).</summary>
    private static ShieldingDesign CopyForRevision(ShieldingDesign source, List<string> copies)
    {
        string? Copy(string? stored)
        {
            // A missing file stays missing in the copy. Stored paths are untrusted (a restored database, sync): a file outside
            // Assets is never copied in, nor looked for.
            if (GlobalConfig.ResolveAssetFileIn(stored, GlobalConfig.assetsRoot) is not { } file) return null;
            var name = Path.GetFileNameWithoutExtension(file);
            var prefix = name.Contains('_') ? name[..name.IndexOf('_')] : "floorplan";
            Directory.CreateDirectory(GlobalConfig.assetPath_Shielding);
            var target = Path.Combine(GlobalConfig.assetPath_Shielding, $"{prefix}_{Guid.NewGuid():N}{Path.GetExtension(file)}");
            File.Copy(file, target);
            var path = GlobalConfig.ToStoredAssetPath(target);
            copies.Add(path);
            return path;
        }

        var plan = FloorplanModel.FromJson(source.FloorplanData);
        string? planData = source.FloorplanData;
        try
        {
            var imagePath = Copy(source.FloorplanImagePath);
            if (!string.IsNullOrWhiteSpace(planData))
            {
                plan.UnderlayPath = Copy(plan.UnderlayPath);
                foreach (var item in plan.Items.Where(i => !string.IsNullOrWhiteSpace(i.ImagePath)))
                    item.ImagePath = Copy(item.ImagePath);
                planData = plan.ToJson();
            }

            return new ShieldingDesign
            {
                UnitID = source.UnitID, Name = source.Name, Revision = source.Revision, DesignType = source.DesignType, Status = DraftStatus,
                Designer = source.Designer, WorkloadDistribution = source.WorkloadDistribution, PatientsPerWeek = source.PatientsPerWeek,
                WorkloadPerPatient = source.WorkloadPerPatient, Notes = source.Notes, FloorplanImagePath = imagePath, FloorplanData = planData,
                BeamKvp = source.BeamKvp, TubeOutput = source.TubeOutput, CalculationMethod = source.CalculationMethod,
                HeadProceduresPerWeek = source.HeadProceduresPerWeek, BodyProceduresPerWeek = source.BodyProceduresPerWeek,
                HeadDlp = source.HeadDlp, BodyDlp = source.BodyDlp, CtKvp = source.CtKvp, CtContrastRepeatPercent = source.CtContrastRepeatPercent,
                NmHourlyCheck = source.NmHourlyCheck, OutsideDesigner = source.OutsideDesigner, OutsideCompany = source.OutsideCompany,
                OutsideReportReference = source.OutsideReportReference,
                Barriers = source.Barriers.Select(b => new ShieldingBarrier
                {
                    Name = b.Name, BarrierType = b.BarrierType, AdjacentArea = b.AdjacentArea, Material = b.Material, Distance = b.Distance,
                    OccupancyFactor = b.OccupancyFactor, UseFactor = b.UseFactor, DesignGoal = b.DesignGoal, Thickness = b.Thickness,
                    Notes = b.Notes, WallId = b.WallId, Preshielding = b.Preshielding, PreshieldingCustom = b.PreshieldingCustom,
                    SecondaryKerma = b.SecondaryKerma, RequiredThickness = b.RequiredThickness, RequiredLeadEquivalent = b.RequiredLeadEquivalent,
                    SpecifiedThickness = b.SpecifiedThickness, RequiredByDesigner = b.RequiredByDesigner
                }).ToList()
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var copy in copies) Services.ImageService.DeleteStored(copy, GlobalConfig.assetPath_Shielding, directlyIn: true);
            Services.LogService.Error("Could not copy the floorplan files for a new revision", e);
            throw new InvalidOperationException("Could not copy the floorplan files for the new revision. Nothing was changed.", e);
        }
    }
}
