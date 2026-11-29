using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus.Simulation.Phantoms;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using SkiaSharp;

namespace Olympus_2.Tests.Infrastructure;

// WP-20: the records the stress data lacked, so the Phase 2 pages can be measured: QC checks and records, image series linked to
// follow-ups, simulated studies, site photos and a floorplan with 100 barriers.
public static partial class StressData
{
    /// <summary>
    /// Five QC checks (three daily, two weekly) for every unit (or, with <paramref name="sites"/>, every unit of the first sites), with
    /// <paramref name="weeks"/> weeks of records up to yesterday (a record for every weekday of a daily check, one a week for a weekly one).
    /// Returns the number of records (about 136 a unit).
    /// </summary>
    public static int AddQc(TestDatabase db, int? sites = null, int weeks = 8)
    {
        var today = DateTime.Today;
        var created = today.AddDays(-weeks * 7 - 7);
        var records = 0;
        using var connection = db.Open();
        var units = new List<int>();
        using (var read = connection.CreateCommand())
        {
            read.CommandText = "SELECT ID FROM Units WHERE SiteID IN (SELECT ID FROM Sites ORDER BY ID LIMIT $n) ORDER BY ID";
            read.Parameters.AddWithValue("$n", sites ?? int.MaxValue);
            using var reader = read.ExecuteReader();
            while (reader.Read()) units.Add(reader.GetInt32(0));
        }

        using var transaction = connection.BeginTransaction();
        using var check = Prepare(connection, transaction, """
            INSERT INTO QcChecks (UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active)
            VALUES ($unit, $freq, $name, 0, 100, 'mm', $created, 1); SELECT last_insert_rowid();
            """, "$unit", "$freq", "$name", "$created");
        using var record = Prepare(connection, transaction, """
            INSERT INTO QcRecords (CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status)
            VALUES ($check, $unit, $date, 'Stress', $value, 'Pass')
            """, "$check", "$unit", "$date", "$value");
        var random = new Random(777);
        foreach (var unit in units)
        for (var c = 0; c < 5; c++)
        {
            var weekly = c >= 3;
            Set(check, "$unit", unit);
            Set(check, "$freq", weekly ? "Weekly" : "Daily");
            Set(check, "$name", weekly ? $"Weekly check {c - 2}" : $"Daily check {c + 1}");
            Set(check, "$created", created.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            var checkId = Convert.ToInt64(check.ExecuteScalar(), CultureInfo.InvariantCulture);
            for (var day = created.AddDays(7); day < today; day = day.AddDays(1))
            {
                if (weekly ? day.DayOfWeek != DayOfWeek.Monday : day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                Set(record, "$check", checkId);
                Set(record, "$unit", unit);
                Set(record, "$date", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                Set(record, "$value", 40 + random.NextDouble() * 20);
                record.ExecuteNonQuery();
                records++;
            }
        }

        transaction.Commit();
        return records;
    }

    /// <summary>Two image series (rows only, files not on disk) linked to every open follow-up, on the unit of its test. Returns the number of series.</summary>
    public static int AddFollowUpImageSeries(TestDatabase db)
    {
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO ImageSeries (Uid, UnitID, Kind, ScanSetting, Modality, SeriesDescription, AcquisitionDate, TechniqueJson, ImageCount, SizeBytes,
                                     Folder, Anonymised, SourceUidHash, TestSessionID, TestIssueID, CreatedBy, CreatedAt, ModifiedAt)
            SELECT lower(hex(randomblob(16))), s.UnitID, 'Artifact', 'Follow-up image', 'CT', 'Stress follow-up image', i.OpenedDate, '{}', 1, 1000,
                   'Stress/missing/' || i.ID || '_' || n.k, 1, lower(hex(randomblob(16))), i.SessionID, i.ID, 'Stress', $now, $now
            FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID CROSS JOIN (SELECT 1 AS k UNION SELECT 2) n
            """;
        command.Parameters.AddWithValue("$now", DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
        return command.ExecuteNonQuery();
    }

    /// <summary>
    /// Simulated studies on the ACR CT phantom, all Complete, each with its default reconstruction row but no files and no job run
    /// (running real Monte Carlo is far too slow): what the Studies list and the study screen read. Signs in nobody; the caller must
    /// be able to edit. Returns the study ids.
    /// </summary>
    public static List<int> AddStudies(int count = 50)
    {
        var phantom = PhantomJson.Write(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"));
        var unit = SimulatedUnitJson.Write(BuiltInDefinitions.Units.Get("generic-ct-64@1"));
        var ids = new List<int>();
        for (var i = 1; i <= count; i++)
        {
            var id = SimulationManager.CreateStudy(new SimulatedStudy
            {
                Name = $"ACR CT study {i}", BuiltInPhantomKey = "acr-ct-464@1", PhantomSnapshotJson = phantom,
                BuiltInUnitKey = "generic-ct-64@1", UnitSnapshotJson = unit, Seed = 1000 + i,
            });
            SimulationManager.Acquire(id, by: GlobalConfig.currentUser);
            SimulationManager.Complete(id, rawBytes: 1_000_000, fingerprintJson: "{}", durationSeconds: 30, by: GlobalConfig.currentUser);
            SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = id, Name = "Standard" }, by: GlobalConfig.currentUser);
            ids.Add(id);
        }

        return ids;
    }

    /// <summary>One new Draft study on the ACR CT phantom (real snapshots), for the set-up edit and the job tick.</summary>
    public static int AddDraftStudy(string name = "ACR CT draft") =>
        SimulationManager.CreateStudy(new SimulatedStudy
        {
            Name = name, BuiltInPhantomKey = "acr-ct-464@1", PhantomSnapshotJson = PhantomJson.Write(BuiltInDefinitions.Phantoms.Get("acr-ct-464@1")),
            BuiltInUnitKey = "generic-ct-64@1", UnitSnapshotJson = SimulatedUnitJson.Write(BuiltInDefinitions.Units.Get("generic-ct-64@1")), Seed = 42,
        });

    /// <summary>
    /// Writes <paramref name="count"/> JPEG photos of <paramref name="megapixels"/> megapixels into a new temp folder (delete it when done) and
    /// gives the first <paramref name="count"/> sites each one as its photo (an absolute path). Returns the folder.
    /// </summary>
    public static string AddSitePhotos(TestDatabase db, int count = 30, int megapixels = 12)
    {
        var folder = Path.Combine(GlobalConfig.assetsRoot, "olympus-baseline-photos-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var width = (int)Math.Round(Math.Sqrt(megapixels * 1_000_000 * 4.0 / 3.0));
        var height = width * 3 / 4;
        byte[] jpeg;
        using (var bitmap = new SKBitmap(width, height))
        using (var canvas = new SKCanvas(bitmap))
        {
            // Rectangles of random colours over a gradient: not so flat that the file is tiny, not noise that no camera would make.
            var random = new Random(4242);
            using (var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height), [SKColors.SteelBlue, SKColors.Sienna], SKShaderTileMode.Clamp))
            using (var paint = new SKPaint { Shader = shader })
                canvas.DrawRect(0, 0, width, height, paint);
            using var rect = new SKPaint();
            for (var i = 0; i < 4000; i++)
            {
                rect.Color = new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 160);
                canvas.DrawRect(random.Next(width), random.Next(height), random.Next(8, 400), random.Next(8, 400), rect);
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
            jpeg = data.ToArray();
        }

        using var connection = db.Open();
        var siteIds = new List<int>();
        using (var read = connection.CreateCommand())
        {
            read.CommandText = "SELECT ID FROM Sites ORDER BY ID LIMIT $n";
            read.Parameters.AddWithValue("$n", count);
            using var reader = read.ExecuteReader();
            while (reader.Read()) siteIds.Add(reader.GetInt32(0));
        }

        using var transaction = connection.BeginTransaction();
        foreach (var site in siteIds)
        {
            var path = Path.Combine(folder, $"site_{site}.jpg");
            File.WriteAllBytes(path, jpeg);
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = "UPDATE Sites SET PhotoPath = $path WHERE ID = $id";
            update.Parameters.AddWithValue("$path", path);
            update.Parameters.AddWithValue("$id", site);
            update.ExecuteNonQuery();
        }

        transaction.Commit();
        return folder;
    }

    /// <summary>A floorplan JSON with <paramref name="barriers"/> walls (a grid of rooms), a zone beside every tenth, and two linked CT gantry symbols.</summary>
    public static FloorplanModel NewFloorplan(int barriers = 100)
    {
        var model = new FloorplanModel();
        const double Cell = 4;
        var columns = 10;
        for (var i = 0; i < barriers; i++)
        {
            var horizontal = i % 2 == 0;
            var n = i / 2;
            var x = n % columns * Cell;
            var y = n / columns * Cell;
            model.Walls.Add(new FloorplanWall
            {
                Name = $"Barrier {i + 1}", X1 = x, Y1 = y, X2 = horizontal ? x + Cell : x, Y2 = horizontal ? y : y + Cell,
                BarrierType = i % 5 == 0 ? "Primary" : "Secondary", Material = "Lead", Thickness = "1.0",
            });
            if (i % 10 == 0) model.Zones.Add(new FloorplanZone { Name = $"Area {i / 10 + 1}", X = x, Y = y - Cell, Width = Cell, Height = Cell });
        }

        for (var g = 0; g < 2; g++)
        {
            var gantry = new FloorplanItem { Kind = FloorplanSymbols.CtGantry, X = 6 + g * 12, Y = 6, Width = 2, Height = 2 };
            model.Items.Add(gantry);
            model.LinkSource(gantry);
        }

        return model;
    }

    /// <summary>Saves a draft radiographic design for the unit holding a 100-barrier floorplan. Returns the design id. Needs a signed-in editor.</summary>
    public static int AddFloorplanDesign(Units unit, int barriers = 100) =>
        ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Baseline plan", Revision = 1, DesignType = "New Installation", Status = "Draft", Designer = "Stress",
            FloorplanData = NewFloorplan(barriers).ToJson(),
        });
}
