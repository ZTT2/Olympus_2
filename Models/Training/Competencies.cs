using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Training;

/// <summary>The drills of Sim Physics whose results count toward a competency (the <c>Drill</c> column of <c>TrainingDrillResults</c>).</summary>
public static class DrillKinds
{
    public const string Case = "Case";
    public const string Roi = "ROI placement";
    public const string Dose = "Dose calculation";
    public const string Barrier = "Shielding barrier";
    public const string Meter = "Test-equipment mistakes";
    public const string Report = "Report writing";
    public const string Bench = "QC bench";
    public const string Survey = "Room survey";
}

/// <summary>
/// One task on the competency list (SPH.10, glossary: competency): its name, the drills that count toward it and how many passed drills
/// a supervisor needs to see before signing it.
/// </summary>
public sealed record Competency(string Key, string Name, IReadOnlyList<string> Drills, int DrillsNeeded);

/// <summary>A stored drill result (<c>TrainingDrillResults</c>).</summary>
public sealed record DrillResult(int UserId, string Competency, string Drill, double Score, bool Passed, DateTime TakenAt);

/// <summary>A stored sign-off (<c>TrainingSignOffs</c>).</summary>
public sealed record CompetencySignOff(int UserId, string Competency, int? SignedByUserId, string SignedBy, DateTime SignedAt, string? Note);

/// <summary>Where a trainee stands on one competency.</summary>
public enum CompetencyState
{
    NotStarted,
    InProgress,
    ReadyToSign,
    Signed
}

/// <summary>One competency of one account, worked out from its drill results and sign-offs (pure).</summary>
public sealed record CompetencyStatus(Competency Competency, int Passed, CompetencySignOff? SignOff)
{
    public CompetencyState State => SignOff is not null ? CompetencyState.Signed
        : Passed >= Competency.DrillsNeeded ? CompetencyState.ReadyToSign
        : Passed > 0 ? CompetencyState.InProgress : CompetencyState.NotStarted;

    /// <summary>"Signed J. Ruiz", "Ready to sign (3 of 3 drills)", "2 of 3 drills", "Not started".</summary>
    public string Text => State switch
    {
        CompetencyState.Signed => $"Signed {SignOff!.SignedBy} · {SignOff.SignedAt.ToLocalTime():yyyy-MM-dd}",
        CompetencyState.ReadyToSign => $"Ready to sign ({Math.Min(Passed, Competency.DrillsNeeded)} of {Competency.DrillsNeeded} drills)",
        CompetencyState.InProgress => $"{Passed} of {Competency.DrillsNeeded} drills",
        _ => "Not started"
    };
}

/// <summary>
/// The competency sign-off list (SPH.10): the tasks, the passed drills that count toward each, and a supervisor's signature once enough
/// drills are passed. Results are recorded for the signed-in account as it finishes a drill; a physicist or administrator signs another
/// account's competency (never their own, never a trainee).
/// </summary>
public static class Competencies
{
    public static IReadOnlyList<Competency> All { get; } =
    [
        new("ct-uniformity", "CT uniformity and noise", [DrillKinds.Roi, DrillKinds.Bench, DrillKinds.Case], 3),
        new("ct-number", "CT number accuracy", [DrillKinds.Roi, DrillKinds.Bench], 3),
        new("artifacts", "Image artifacts and their causes", [DrillKinds.Case], 4),
        new("dose", "Patient dose calculations", [DrillKinds.Dose], 5),
        new("barrier", "Shielding barrier thickness", [DrillKinds.Barrier], 3),
        new("survey", "Room survey", [DrillKinds.Survey], 2),
        new("meters", "Test equipment use", [DrillKinds.Meter], 3),
        new("report", "Report writing", [DrillKinds.Report], 2)
    ];

    public static Competency? Find(string? key) => All.FirstOrDefault(c => c.Key == key);

    /// <summary>The competencies a drill result counts toward (a CT case also counts toward CT uniformity).</summary>
    public static IReadOnlyList<Competency> For(string drill) => All.Where(c => c.Drills.Contains(drill)).ToList();

    /// <summary>The status of every competency from an account's results and sign-offs (pure).</summary>
    public static IReadOnlyList<CompetencyStatus> StatusOf(IEnumerable<DrillResult> results, IEnumerable<CompetencySignOff> signOffs)
    {
        var passed = results.Where(r => r.Passed).GroupBy(r => r.Competency).ToDictionary(g => g.Key, g => g.Count());
        var signed = signOffs.GroupBy(s => s.Competency).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.SignedAt).First());
        return All.Select(c => new CompetencyStatus(c, passed.GetValueOrDefault(c.Key), signed.GetValueOrDefault(c.Key))).ToList();
    }

    /// <summary>
    /// Why <paramref name="signer"/> may not sign <paramref name="status"/> for account <paramref name="traineeId"/>; null when it may.
    /// Physicists and administrators sign; nobody signs their own list.
    /// </summary>
    public static string? SignProblem(User? signer, int traineeId, CompetencyStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (signer is null || !signer.CanUsePhysicistApplications) return "Only a physicist or an administrator signs competencies.";
        if (signer.UserId == traineeId) return "You can't sign your own competencies.";
        if (status.State == CompetencyState.Signed) return "This competency is already signed.";
        if (status.State != CompetencyState.ReadyToSign)
            return $"{status.Competency.DrillsNeeded} passed drills are needed first ({status.Passed} so far).";
        return null;
    }

    /// <summary>Records a finished drill for <paramref name="userId"/> against every competency it counts toward.</summary>
    public static void Record(int userId, string drill, double score, bool passed, DateTime? at = null)
    {
        var when = at ?? DateTime.UtcNow;
        using var c = Db.Open();
        if (!Db.TableExists(c, "TrainingDrillResults")) return;
        using var tx = Db.BeginWrite(c);
        foreach (var competency in For(drill))
            Db.Execute(tx, """
                           INSERT INTO TrainingDrillResults (UserID, Competency, Drill, Score, Passed, TakenAt)
                           VALUES ($user, $competency, $drill, $score, $passed, $at)
                           """, ("$user", userId), ("$competency", competency.Key), ("$drill", drill), ("$score", score),
                ("$passed", passed ? 1 : 0), ("$at", when));
        tx.Commit();
    }

    /// <summary>Records a finished drill for the signed-in account (nothing when no one is signed in).</summary>
    public static void RecordForCurrentUser(string drill, double score, bool passed)
    {
        if (GlobalConfig.currentUser?.UserId is { } id) Record(id, drill, score, passed);
    }

    public static List<DrillResult> ResultsOf(int userId)
    {
        using var c = Db.Open();
        if (!Db.TableExists(c, "TrainingDrillResults")) return [];
        return Db.Query(c, "SELECT UserID, Competency, Drill, Score, Passed, TakenAt FROM TrainingDrillResults WHERE UserID = $user ORDER BY TakenAt",
            r => new DrillResult(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Str(2) ?? string.Empty, r.Real(3) ?? 0, r.Bool(4) == true,
                r.Date(5) ?? DateTime.MinValue), ("$user", userId));
    }

    public static List<CompetencySignOff> SignOffsOf(int userId)
    {
        using var c = Db.Open();
        if (!Db.TableExists(c, "TrainingSignOffs")) return [];
        return Db.Query(c, "SELECT UserID, Competency, SignedByUserID, SignedBy, SignedAt, Note FROM TrainingSignOffs WHERE UserID = $user",
            r => new CompetencySignOff(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Int(2), r.Str(3) ?? string.Empty, r.Date(4) ?? DateTime.MinValue,
                r.Str(5)), ("$user", userId));
    }

    /// <summary>Signs <paramref name="competencyKey"/> for <paramref name="traineeId"/> as <paramref name="signer"/>; throws when it may not.</summary>
    public static void SignOff(User signer, int traineeId, string competencyKey, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(signer);
        var status = StatusOf(ResultsOf(traineeId), SignOffsOf(traineeId)).FirstOrDefault(s => s.Competency.Key == competencyKey)
                     ?? throw new ArgumentException("Unknown competency.", nameof(competencyKey));
        if (SignProblem(signer, traineeId, status) is { } problem) throw new InvalidOperationException(problem);
        var trainee = UserManager.GetUser(traineeId);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var id = Db.Insert(tx, """
                               INSERT INTO TrainingSignOffs (UserID, Competency, SignedByUserID, SignedBy, SignedAt, Note)
                               VALUES ($user, $competency, $by, $name, $at, $note)
                               """, ("$user", traineeId), ("$competency", competencyKey), ("$by", signer.UserId), ("$name", signer.DisplayName),
            ("$at", DateTime.UtcNow), ("$note", string.IsNullOrWhiteSpace(note) ? null : note.Trim()));
        // Names, not local IDs: the entry links the sign-off by Uid on other computers (SyncSchema.AuditEntities).
        AuditTrail.Record(tx, AuditEntity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Signed, field: "Competency",
            newValue: $"{status.Competency.Name} for {trainee?.DisplayName ?? "(deleted account)"}", user: AuditTrail.NameOf(signer));
        tx.Commit();
    }

    /// <summary>The <c>AuditLog.Entity</c> of a competency sign-off.</summary>
    public const string AuditEntity = "TrainingSignOff";

    /// <summary>"6 of 14": the competencies signed of all of them.</summary>
    public static string Summary(IReadOnlyList<CompetencyStatus> statuses) =>
        string.Create(CultureInfo.CurrentCulture, $"{statuses.Count(s => s.State == CompetencyState.Signed)} of {statuses.Count} signed");
}
