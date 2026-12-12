using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Training;

/// <summary>
/// The cases instructors make with the case builder (SPH.15; table <c>TrainingCases</c>, synced, staff only), so other staff get them
/// through sync. Lists (causes, QC numbers, hints) are stored one item per line. The case's key is <c>case-&lt;ID&gt;</c>.
/// </summary>
public static class TrainingCaseStore
{
    private const string Columns =
        "ID, Title, Modality, UnitLabel, PhantomLabel, ServiceLog, QcNumbers, Symptom, Causes, Answer, Explanation, Artifact, Strength, Part, Hints, CreatedBy";

    public static string KeyOf(int id) => $"case-{id}";

    /// <summary>Every saved case, newest first; none when the table is missing.</summary>
    public static List<PhysicsCase> GetAll()
    {
        using var c = Db.Open();
        if (!Db.TableExists(c, "TrainingCases")) return [];
        return Db.Query(c, $"SELECT {Columns} FROM TrainingCases ORDER BY ID DESC", Read);
    }

    private static PhysicsCase Read(SqliteDataReader r)
    {
        var id = r.Int(0) ?? 0;
        return new PhysicsCase
        {
            Id = id, Key = KeyOf(id), Title = r.Str(1) ?? string.Empty, Modality = r.Str(2) ?? "CT", UnitLabel = r.Str(3) ?? string.Empty,
            PhantomLabel = r.Str(4), ServiceLog = r.Str(5) ?? string.Empty, QcNumbers = Lines(r.Str(6)), Symptom = r.Str(7) ?? string.Empty,
            Causes = Lines(r.Str(8)), Answer = r.Str(9) ?? string.Empty, Explanation = r.Str(10) ?? string.Empty,
            Artifact = Enum.TryParse<ArtifactKind>(r.Str(11), out var a) ? a : ArtifactKind.None, Strength = r.Real(12) ?? 0,
            Part = Enum.TryParse<MachinePart>(r.Str(13), out var p) ? p : MachinePart.Detector, Hints = Lines(r.Str(14)), CreatedBy = r.Str(15)
        };
    }

    /// <summary>The non-blank lines of a stored list, trimmed.</summary>
    public static IReadOnlyList<string> Lines(string? text) =>
        (text ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    private static string Join(IEnumerable<string> lines) => string.Join("\n", lines.Select(l => l.Trim()).Where(l => l.Length > 0));

    /// <summary>What is missing before a case can be saved; null when it can be.</summary>
    public static string? Problem(PhysicsCase physicsCase)
    {
        ArgumentNullException.ThrowIfNull(physicsCase);
        if (string.IsNullOrWhiteSpace(physicsCase.Title)) return "Give the case a title.";
        if (physicsCase.Causes.Count < 2) return "List at least two causes to choose from.";
        if (!physicsCase.Causes.Any(physicsCase.IsAnswer)) return "The model answer must be one of the causes.";
        return null;
    }

    /// <summary>Adds the case (no <see cref="PhysicsCase.Id"/>) or updates it; returns its ID.</summary>
    public static int Save(PhysicsCase physicsCase)
    {
        if (Problem(physicsCase) is { } problem) throw new ArgumentException(problem, nameof(physicsCase));
        var now = DateTime.UtcNow;
        (string, object?)[] values =
        [
            ("$title", physicsCase.Title.Trim()), ("$modality", physicsCase.Modality), ("$unit", physicsCase.UnitLabel),
            ("$phantom", physicsCase.PhantomLabel), ("$log", physicsCase.ServiceLog), ("$qc", Join(physicsCase.QcNumbers)),
            ("$symptom", physicsCase.Symptom), ("$causes", Join(physicsCase.Causes)), ("$answer", physicsCase.Answer.Trim()),
            ("$explanation", physicsCase.Explanation), ("$artifact", physicsCase.Artifact.ToString()), ("$strength", physicsCase.Strength),
            ("$part", physicsCase.Part.ToString()), ("$hints", Join(physicsCase.Hints)), ("$by", physicsCase.CreatedBy), ("$now", now)
        ];
        using var c = Db.Open();
        if (physicsCase.Id is { } id)
        {
            Db.Execute(c, """
                          UPDATE TrainingCases SET Title = $title, Modality = $modality, UnitLabel = $unit, PhantomLabel = $phantom,
                              ServiceLog = $log, QcNumbers = $qc, Symptom = $symptom, Causes = $causes, Answer = $answer,
                              Explanation = $explanation, Artifact = $artifact, Strength = $strength, Part = $part, Hints = $hints,
                              ModifiedAt = $now
                          WHERE ID = $id
                          """, [.. values, ("$id", id)]);
            return id;
        }

        return (int)Db.Insert(c, """
                                 INSERT INTO TrainingCases (Title, Modality, UnitLabel, PhantomLabel, ServiceLog, QcNumbers, Symptom, Causes,
                                     Answer, Explanation, Artifact, Strength, Part, Hints, CreatedBy, CreatedAt, ModifiedAt)
                                 VALUES ($title, $modality, $unit, $phantom, $log, $qc, $symptom, $causes, $answer, $explanation,
                                     $artifact, $strength, $part, $hints, $by, $now, $now)
                                 """, values);
    }

    public static void Delete(int id) => Db.Execute("DELETE FROM TrainingCases WHERE ID = $id", ("$id", id));
}
