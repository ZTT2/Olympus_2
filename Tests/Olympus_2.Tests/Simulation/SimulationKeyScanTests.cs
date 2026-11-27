using System.Globalization;
using System.Text.Json;
using FellowOakDicom;
using Microsoft.Data.Sqlite;
using Olympus_2.Models.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// WP-11a before-merge scan (Q17 default (b), plan rule 14), skipped unless <c>OLYMPUS_SCAN_DB</c> names a COPY of a backup: it copies
/// that file to a temp folder, opens the copy read-only and lists, by record id only, (1) the reconstructions made with an iterative
/// method (SAFIRE-style, ADMIRE-style) and quantum noise off (A11-01: they may hold an image made at another study's mAs or electronic
/// noise), and (2) the reconstructions whose stored slice thickness may differ from the run's (A11-02). For (2) set
/// <c>OLYMPUS_SCAN_ASSETS</c> to a copy of the Assets folder to read each reconstruction's DICOM Slice Thickness and list those that
/// differ; without it the scan lists the reconstructions at risk (a centre-row slice profile with scatter and noise off). Never point it
/// at the live database. <c>OLYMPUS_SCAN_OUT</c>, when set, names a file to write the result to.
/// </summary>
public class SimulationKeyScanTests
{
    private const string Sql = """
                               SELECT r.ID, s.ID, r.ParametersJson, r.Path, r.IsDefault, s.ParametersJson, s.PhysicsJson, s.FingerprintJson
                               FROM SimulationReconstructions r JOIN SimulatedStudies s ON s.ID = r.StudyID ORDER BY r.ID
                               """;

    [Fact]
    public void List_the_iterative_noise_off_and_slice_thickness_reconstructions_of_a_backup_copy()
    {
        var source = Environment.GetEnvironmentVariable("OLYMPUS_SCAN_DB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(source) || !File.Exists(source), "OLYMPUS_SCAN_DB is not set");
        var assets = Environment.GetEnvironmentVariable("OLYMPUS_SCAN_ASSETS");
        var lines = ScanCopy(source!, string.IsNullOrWhiteSpace(assets) ? null : assets);
        foreach (var line in lines) TestContext.Current.TestOutputHelper?.WriteLine(line);
        if (Environment.GetEnvironmentVariable("OLYMPUS_SCAN_OUT") is { Length: > 0 } output) File.WriteAllLines(output, lines);
    }

    [Fact]
    public void The_scan_finds_the_iterative_noise_off_and_the_stale_thickness_reconstructions_of_a_fixture()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-key-scan-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var db = Path.Combine(folder, "fixture.db");
            using (var c = new SqliteConnection($"Data Source={db};Pooling=False"))
            {
                c.Open();
                Exec(c, "CREATE TABLE SimulatedStudies (ID INTEGER PRIMARY KEY, ParametersJson TEXT NOT NULL, PhysicsJson TEXT NOT NULL, FingerprintJson TEXT)");
                Exec(c, "CREATE TABLE SimulationReconstructions (ID INTEGER PRIMARY KEY, StudyID INTEGER NOT NULL, ParametersJson TEXT NOT NULL, Path TEXT NOT NULL, IsDefault INTEGER NOT NULL)");
                const string quiet = """{"recipeSettings":{"method":"SafireStyle","quantumNoise":false,"scatter":"Off","sliceProfileSamples":1}}""";
                const string noisy = """{"recipeSettings":{"method":"Fbp","quantumNoise":true,"scatter":"Off","sliceProfileSamples":1}}""";
                Exec(c, $"INSERT INTO SimulatedStudies VALUES (1, '{{\"sliceThicknessMm\":5}}', '{{\"noise\":false}}', '{quiet}')");
                Exec(c, $"INSERT INTO SimulatedStudies VALUES (2, '{{\"sliceThicknessMm\":5}}', '{{\"noise\":true}}', '{noisy}')");
                Exec(c, "INSERT INTO SimulationReconstructions VALUES (10, 1, '{\"method\":\"SAFIRE-style\"}', 'Simulation/Studies/a', 1)");
                Exec(c, $"INSERT INTO SimulationReconstructions VALUES (11, 1, '{{\"method\":\"FBP\",\"sliceThicknessMm\":3,\"fingerprint\":{noisy.Replace("true", "false", StringComparison.Ordinal)}}}', 'Simulation/Studies/b', 0)");
                Exec(c, "INSERT INTO SimulationReconstructions VALUES (20, 2, '{\"method\":\"FBP\"}', 'Simulation/Studies/c', 1)");
            }
            SqliteConnection.ClearAllPools();
            var assets = Path.Combine(folder, "Assets");
            WriteSlice(Path.Combine(assets, "Simulation", "Studies", "a"), 5.0);
            WriteSlice(Path.Combine(assets, "Simulation", "Studies", "b"), 5.0); // asked for 3 mm, stored 5 mm: A11-02
            WriteSlice(Path.Combine(assets, "Simulation", "Studies", "c"), 5.0);

            var atRisk = ScanCopy(db, null);
            Assert.Contains("Iterative with quantum noise off: 1 (study 1 reconstruction 10)", atRisk);
            Assert.Contains("Slice thickness at risk (centre-row profile, scatter and noise off; no Assets copy given): 2 (study 1 reconstruction 10, study 1 reconstruction 11)", atRisk);
            var read = ScanCopy(db, assets);
            Assert.Contains("Stored slice thickness differs from the run's: 1 (study 1 reconstruction 11)", read);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Copies <paramref name="source"/> to a temp folder, scans the copy read-only and deletes it; the report holds counts and ids only.</summary>
    private static List<string> ScanCopy(string source, string? assetsRoot)
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-key-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var copy = Path.Combine(folder, "copy.db");
            File.Copy(source, copy);
            var iterativeQuiet = new List<string>();
            var thickness = new List<string>();
            var unreadable = new List<string>();
            int total = 0;
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = Sql;
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    total++;
                    var id = $"study {reader.GetInt64(1)} reconstruction {reader.GetInt64(0)}";
                    var parameters = reader.GetString(2);
                    var isDefault = reader.GetInt64(4) != 0;
                    var fingerprint = ReconstructionSettings.FingerprintIn(parameters) ?? (isDefault && !reader.IsDBNull(7) ? reader.GetString(7) : null);
                    var recipe = Recipe(fingerprint);
                    var method = Text(recipe, "method") is { } m ? Enum.Parse<Olympus.Simulation.Physics.Ct.ReconstructionMethod>(m, ignoreCase: true)
                        : IterativeMethods.Parse(Text(Root(parameters), "method")) ?? Olympus.Simulation.Physics.Ct.ReconstructionMethod.Fbp;
                    var noise = Bool(recipe, "quantumNoise") ?? Bool(Root(reader.GetString(6)), "noise") ?? true;
                    if (IterativeMethods.IsIterative(method) && !noise) iterativeQuiet.Add(id);
                    if (assetsRoot is null)
                    {
                        bool centreRow = Number(recipe, "sliceProfileSamples") == 1, scatterOff = string.Equals(Text(recipe, "scatter"), "Off", StringComparison.OrdinalIgnoreCase);
                        if (centreRow && scatterOff && !noise) thickness.Add(id);
                        continue;
                    }
                    var asked = Number(Root(parameters), "sliceThicknessMm") ?? Number(Root(reader.GetString(5)), "sliceThicknessMm");
                    var stored = StoredThickness(Path.Combine(assetsRoot, reader.GetString(3).Replace('/', Path.DirectorySeparatorChar)));
                    if (asked is null || stored is null) unreadable.Add(id);
                    else if (Math.Abs(asked.Value - stored.Value) > 1e-6) thickness.Add(id);
                }
            }
            SqliteConnection.ClearAllPools();
            var lines = new List<string>
            {
                $"Reconstructions scanned: {total}",
                $"Iterative with quantum noise off: {Listed(iterativeQuiet)}",
                assetsRoot is null
                    ? $"Slice thickness at risk (centre-row profile, scatter and noise off; no Assets copy given): {Listed(thickness)}"
                    : $"Stored slice thickness differs from the run's: {Listed(thickness)}",
            };
            if (assetsRoot is not null) lines.Add($"Thickness not readable (no DICOM or no value): {Listed(unreadable)}");
            return lines;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string Listed(List<string> ids) => ids.Count == 0 ? "0" : $"{ids.Count} ({string.Join(", ", ids)})";

    private static double? StoredThickness(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        var file = Directory.EnumerateFiles(folder, "*.dcm", SearchOption.AllDirectories).Order(StringComparer.Ordinal).FirstOrDefault();
        if (file is null) return null;
        var ds = DicomFile.Open(file, FileReadOption.SkipLargeTags).Dataset;
        return ds.TryGetSingleValue(DicomTag.SliceThickness, out double t) ? t : null;
    }

    private static JsonElement? Root(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Recipe(string? fingerprint) => Property(Root(fingerprint), "recipeSettings") is { ValueKind: JsonValueKind.Object } r ? r : null;

    private static JsonElement? Property(JsonElement? e, string name)
    {
        if (e is not { ValueKind: JsonValueKind.Object } o) return null;
        foreach (var p in o.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    private static string? Text(JsonElement? e, string name) => Property(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static bool? Bool(JsonElement? e, string name) => Property(e, name) is { ValueKind: JsonValueKind.True or JsonValueKind.False } v ? v.GetBoolean() : null;

    private static double? Number(JsonElement? e, string name) => Property(e, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;

    private static void Exec(SqliteConnection c, string sql)
    {
        using var command = c.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void WriteSlice(string folder, double thicknessMm)
    {
        Directory.CreateDirectory(folder);
        var ds = new DicomDataset
        {
            { DicomTag.SOPClassUID, DicomUID.CTImageStorage },
            { DicomTag.SOPInstanceUID, DicomUID.Generate() },
            { DicomTag.SliceThickness, thicknessMm.ToString(CultureInfo.InvariantCulture) },
        };
        new DicomFile(ds).Save(Path.Combine(folder, "0001.dcm"));
    }
}
