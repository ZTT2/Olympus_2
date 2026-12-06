using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Models.Simulation;

/// <summary>One scored scan in the history (D270): who scanned, what, when, and the score with its parts.</summary>
public sealed record ScanScoreRecord(int Id, int? UserId, string TraineeName, string PatientName, string StudyName, string Source,
    int Total, int MaxPoints, IReadOnlyList<ScanScorePart> Parts, double DlpMGyCm, DateTime ScannedAtUtc)
{
    public string ScoreText => $"{Total}/{MaxPoints}";
    public string WhenText => ScannedAtUtc.ToLocalTime().ToString("d MMM yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture);
    public string PartsText => string.Join(" · ", Parts.Select(p => $"{p.Name} {p.Points}/{p.Max}"));
}

/// <summary>
/// The scanner console's score history (D270): one row per scored scan, table <c>SimRadScanScores</c>. Local to the installation in v1,
/// like the scans themselves (the simulation cache). Anyone signed in adds their own scans; staff see everyone's, a trainee their own
/// (<see cref="SimMedAccess"/>).
/// </summary>
public static class ScanScoreHistory
{
    public static void CreateTables()
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      CREATE TABLE IF NOT EXISTS SimRadScanScores (
                          ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                          Uid  TEXT NOT NULL UNIQUE,
                          UserID  INTEGER,
                          TraineeName  TEXT NOT NULL,
                          PatientName  TEXT NOT NULL,
                          StudyName  TEXT NOT NULL,
                          Source  TEXT NOT NULL,
                          Total  INTEGER NOT NULL,
                          MaxPoints  INTEGER NOT NULL,
                          PartsJson  TEXT NOT NULL,
                          DlpMGyCm  REAL NOT NULL,
                          ScannedAt  TEXT NOT NULL);
                      """);
        Db.Execute(c, "CREATE INDEX IF NOT EXISTS IX_SimRadScanScores_User ON SimRadScanScores (UserID)");
    }

    /// <summary>Adds a scored scan by the signed-in account; returns its row.</summary>
    public static ScanScoreRecord Add(ScanScore score, string patientName, string studyName, string source, double dlpMGyCm)
    {
        ArgumentNullException.ThrowIfNull(score);
        var user = GlobalConfig.currentUser;
        var now = DateTime.UtcNow;
        var name = Olympus_2.Models.Audit.AuditTrail.NameOf(user);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var id = (int)Db.Insert(tx, """
                                    INSERT INTO SimRadScanScores (Uid, UserID, TraineeName, PatientName, StudyName, Source, Total, MaxPoints, PartsJson, DlpMGyCm, ScannedAt)
                                    VALUES ($uid, $user, $name, $patient, $study, $source, $total, $max, $parts, $dlp, $at)
                                    """,
            ("$uid", SyncUid.New()), ("$user", user?.UserId), ("$name", name), ("$patient", patientName), ("$study", studyName), ("$source", source),
            ("$total", score.Total), ("$max", score.Max), ("$parts", JsonSerializer.Serialize(score.Parts)), ("$dlp", dlpMGyCm), ("$at", now));
        tx.Commit();
        return new ScanScoreRecord(id, user?.UserId, name, patientName, studyName, source, score.Total, score.Max, score.Parts, dlpMGyCm, now);
    }

    /// <summary>The scored scans the signed-in account may see, newest first: staff everyone's, anyone else their own.</summary>
    public static List<ScanScoreRecord> Visible()
    {
        var user = GlobalConfig.currentUser;
        var all = SimMedAccess.IsStaff(user) || user is null;
        return Db.Query($"""
                         SELECT ID, UserID, TraineeName, PatientName, StudyName, Source, Total, MaxPoints, PartsJson, DlpMGyCm, ScannedAt
                         FROM SimRadScanScores {(all ? "" : "WHERE UserID = $user")} ORDER BY ScannedAt DESC, ID DESC
                         """,
            r => new ScanScoreRecord(r.GetInt32(0), r.Int(1), r.Str(2) ?? string.Empty, r.Str(3) ?? string.Empty, r.Str(4) ?? string.Empty,
                r.Str(5) ?? string.Empty, r.GetInt32(6), r.GetInt32(7), ReadParts(r.Str(8)), r.Real(9) ?? 0, r.Date(10) ?? DateTime.MinValue),
            ("$user", user?.UserId));
    }

    private static IReadOnlyList<ScanScorePart> ReadParts(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<ScanScorePart>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
