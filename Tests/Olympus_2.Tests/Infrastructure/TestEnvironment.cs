using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;

// Tests share static state (GlobalConfig, the SQLite file, Avalonia's UI thread): run them one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

// Headless Avalonia app used by [AvaloniaFact] tests: the real App (themes, XAML, start-up) with
// Skia rendering, so views and bitmaps behave as they do in the running program.
[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(TestAppBuilder))]
// One app per test process, not a fresh platform and App before every [AvaloniaFact] (Avalonia's default): that start-up
// ran ~2,000 times a run and, under load, could fail a test's clean-up. So a test touching an Avalonia object is an [AvaloniaFact].
[assembly: Avalonia.Headless.AvaloniaTestIsolation(Avalonia.Headless.AvaloniaTestIsolationLevel.PerAssembly)]

namespace Olympus_2.Tests.Infrastructure;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .WithOlympusFonts()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .AfterSetup(_ => WindowsLeftOpen.Track());
}

/// <summary>
/// Runs before any test: points Olympus at a throw-away data folder (so the real database and
/// settings are never touched) and fixes the culture so number formatting is predictable.
/// </summary>
public static class TestEnvironment
{
    public static string Root { get; private set; } = string.Empty;

    /// <summary>The device key of every test database (fixed, so a failing test's file can be opened by hand).</summary>
    public static readonly DatabaseKey TestKey = DatabaseKey.FromBytes(Convert.FromHexString("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF"));

    [ModuleInitializer]
    public static void Initialise()
    {
        Root = Path.Combine(Path.GetTempPath(), "OlympusTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Environment.SetEnvironmentVariable("OLYMPUS_DATA_DIR", Root);

        // The viewer's import and warm-up folders live under the temp folder (Path.GetTempPath()/Olympus/...): point the
        // temp folder at the test root so those tests never share a folder with a running app or leave files behind.
        var temp = Path.Combine(Root, "tmp");
        Directory.CreateDirectory(temp);
        Environment.SetEnvironmentVariable(OperatingSystem.IsWindows() ? "TMP" : "TMPDIR", temp);
        if (OperatingSystem.IsWindows()) Environment.SetEnvironmentVariable("TEMP", temp);
        Environment.SetEnvironmentVariable("OLYMPUS_UI_SCALE", null);

        // Every test database hashes passwords; the full work factor would add seconds per test.
        // (Each stored hash records its own count, so verification is unaffected.)
        PasswordHasher.Iterations = 1_000;

        // No background import behind the tests that open a viewer; the warm-up has its own test.
        Olympus_2.Services.Dicom.DicomImportWarmUp.Enabled = false;

        // No built-in reference models (D118): hundreds of them would change what most tests see; ReferenceModelSeederTests turn them on.
        Olympus_2.Models.ReferenceModelSeeder.Enabled = false;
        Olympus_2.Models.ReferenceComponentSeeder.Enabled = false;
        // Nor the starter standard findings (they would change what audit and sync tests count); StandardFindingsTests turn them on.
        Olympus_2.Models.Testing.StandardFindings.Enabled = false;

        // The app starts a new database with no test suites (D380); most tests need the seeded ones, so only NewDatabaseSuitesTests turn this off.
        Olympus_2.Models.Testing.Suites.SuiteSeeder.SeedNewDatabases = true;
        // No built-in practice defaults either: each seeded database would import about 20 MB of practice templates; PracticeDefaultsTests turn them on.
        Olympus_2.Models.Testing.Suites.PracticeDefaults.Enabled = false;
        // The document search index is refreshed by the tests that need it, never by a background pass that outlives its test.
        Olympus_2.Services.DocumentIndex.BackgroundEnabled = false;
        // No remembered list filters: test databases reuse account IDs, so one test's filters would open the next test's page;
        // ListViewTests give it their own store.
        Olympus_2.Services.ListViewMemory.Store = null;

        // Demonstration Data adds only its original 17 units (what most tests check), not the whole fleet of 200 and more;
        // DemoDataFleetTests turn the fleet on.
        Olympus_2.Services.DemoDataService.FullFleet = false;

        // No background simulation work behind the study screens the tests open: no CPU benchmark (estimates use the fixed rate),
        // no CTDI table made, and no Preview Image when a Draft study opens (the Preview tests start their own, with a fake runner).
        Olympus_2.Services.Simulation.SimulationEstimates.RunBenchmark = false;
        Olympus_2.Services.Simulation.SimulationDoseTables.ComputeMissing = false;
        Olympus_2.ViewModels.Simulation.StudyScreenViewModel.PreviewOnOpen = false;
        // ... nor after a set-up change (T2): a Draft test's change would start a real Preview job that a cache test could see.
        Olympus_2.ViewModels.Simulation.StudyScreenViewModel.AutoPreviewAllowed = false;
        // No real GPU behind the default tests (Settings › Compute and acquisitions probe it): "no adapter"; ComputeSetupTests swap in fakes.
        Olympus_2.Services.Simulation.ComputeSetup.Probe = () => null;

        // A test database is thrown away, so a commit need not wait for the disk (SQLite's default does).
        Db.TestConnectionPragma = "PRAGMA synchronous = OFF";

        var culture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;

        // Test databases are encrypted like the app's (D148), with one fixed key; DatabaseEncryptionTests use their own.
        GlobalConfig.databaseKey = TestKey;

        GlobalConfig.EnsureFolders();

        // Tests run in the Modern style (the plain look the style and colour tests are written against), not the app's
        // default Crystal (D333): App start-up applies the saved style, so the test data folder saves Modern.
        File.WriteAllText(Path.Combine(GlobalConfig.appFolder, "display-settings.json"),
            $$"""{ "Style": "Modern", "DesignSystem": {{Olympus_2.Services.DesignSystem.Version}} }""");

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            WindowsLeftOpen.WriteCounts(Environment.GetEnvironmentVariable(WindowsLeftOpen.CountsFileVariable));
            try
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(Root, recursive: true);
            }
            catch
            {
                // Best effort: the OS cleans the temp folder eventually.
            }
        };
    }

    /// <summary>
    /// The connection string for a database file a test opens by itself (a copy, a backup, a scan source): no key for a
    /// plain file, else the test key (D148). Not pooled by default, so the file can be deleted afterwards.
    /// </summary>
    public static string ConnectionStringFor(string path, bool readOnly = false, bool pooling = false) =>
        Db.ConnectionStringFor(path, File.Exists(path) && Olympus_2.Services.DatabaseEncryption.IsPlainFile(path) ? null : GlobalConfig.databaseKey,
            readOnly, pooling);

    /// <summary>Sets en-US on the current thread (Avalonia's UI thread is created by the test runner).</summary>
    public static void UseInvariantNumbers()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
    }
}

/// <summary>
/// A fresh, fully migrated SQLite database for one test. Dispose to switch back to the previous one.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly string _previous;
    private readonly string? _previousCacheParent;

    public string Path { get; }

    /// <summary>The folder this test's simulation cache lives in (T1: its own, so no other test's CTDI table, stage or preview shows).</summary>
    public string SimulationCacheParent { get; }

    private TestDatabase(bool includeSuites, bool fromEmpty)
    {
        SuiteSeeder.ResetState();
        _previous = GlobalConfig.dbLocation_test;
        GlobalConfig.currentUser = null;   // each test starts signed out (a client left signed in can't write)
        Path = System.IO.Path.Combine(TestEnvironment.Root, $"test_{Guid.NewGuid():N}.db");
        GlobalConfig.dbLocation_test = Path;
        _previousCacheParent = Olympus_2.Services.Simulation.SimulationStore.CacheParentOverride;
        SimulationCacheParent = System.IO.Path.Combine(TestEnvironment.Root, $"sim_{Guid.NewGuid():N}");
        Olympus_2.Services.Simulation.SimulationStore.CacheParentOverride = SimulationCacheParent;
        if (!fromEmpty) File.Copy(EnsureTemplate(), Path);
        if (includeSuites)
        {
            // The suite seed reads the protocol folder and sets SuiteSeeder state per run, which a copied file
            // cannot reproduce, so the seed runs per test: over the copied plain template (the upgrade path,
            // about 0.3 s cheaper than building the schema), or over an empty file when the test asks for it.
            DatabaseSchema.EnsureCreated(true);
            if (fromEmpty)
            {
                ShieldingManager.CreateTables();
                ReferenceDataManager.CreateTables();
            }
        }
        else if (fromEmpty) throw new ArgumentException("A plain database always comes from the template.");
    }

    /// <summary>How many template databases have been built in this run (one per variant).</summary>
    internal static int TemplateBuilds { get; private set; }

    private static string? _plainTemplate;

    /// <summary>
    /// The ready-made database every plain test copies: built once because running the schema for each of
    /// ~900 tests took about 300 s. Tests run serially, so no lock.
    /// </summary>
    private static string EnsureTemplate()
    {
        if (_plainTemplate != null) return _plainTemplate;
        var template = System.IO.Path.Combine(TestEnvironment.Root, "template_plain.db");
        var before = GlobalConfig.dbLocation_test;
        try
        {
            GlobalConfig.dbLocation_test = template;
            DatabaseSchema.EnsureCreated(false);
            ShieldingManager.CreateTables();
            ReferenceDataManager.CreateTables();
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
                cmd.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();   // only the .db file is copied, so nothing may stay in the -wal file
        }
        finally { GlobalConfig.dbLocation_test = before; }
        TemplateBuilds++;
        _plainTemplate = template;
        return template;
    }

    /// <summary>
    /// A fresh database as it was before the test-suites upgrade. With <paramref name="includeSuites"/> it is
    /// seeded with the 14 test suites, like a real first start after the upgrade. Seeding is opt-in because it
    /// added about 45 s (21 %) to the full run when every test database had it.
    /// </summary>
    /// <param name="fromEmpty">With suites only: build the whole schema in an empty file, as a first start does,
    /// for the few tests whose subject is a new database. Otherwise the seed runs over the plain template.</param>
    public static TestDatabase Create(bool includeSuites = false, bool fromEmpty = false) => new(includeSuites, fromEmpty);

    public SqliteConnection Open()
    {
        var c = new SqliteConnection(GlobalConfig.ConnectionString);
        c.Open();
        return c;
    }

    /// <summary>Renames a table with raw SQL: the way a test makes a page's read fail, and work again.</summary>
    public void RenameTable(string from, string to)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"ALTER TABLE \"{from}\" RENAME TO \"{to}\"";
        command.ExecuteNonQuery();
    }

    /// <summary>Adds a site and one radiographic unit, returning both with their database ids.</summary>
    public (Sites Site, Units Unit) AddSiteAndUnit(string siteName = "Test Hospital", string serial = "SN-1")
    {
        EquipmentManager.AddSite(new Sites
        {
            Name = siteName, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage",
            State = "Alaska", ZIP = "99501", Shortcode = "TH"
        });
        var site = EquipmentManager.GetSites().Single(s => s.Name == siteName);
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio",
            SerialNumber = serial, Room = "3", Department = "Radiology"
        });
        var unit = EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
        return (site, unit);
    }

    /// <summary>
    /// The seeded Admin account must choose a new password at first sign-in. Tests that just need to be
    /// signed in as an administrator clear that first.
    /// </summary>
    public void SkipAdminPasswordChange()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE Users SET PasswordResetFlag = 0 WHERE Username = 'Admin'";
        cmd.ExecuteNonQuery();
    }

    /// <summary>The value stored in the Password column for <paramref name="username"/>.</summary>
    public string? StoredPassword(string username)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT Password FROM Users WHERE Username = $u";
        cmd.Parameters.AddWithValue("$u", username);
        return cmd.ExecuteScalar() as string;
    }

    public void Dispose()
    {
        GlobalConfig.dbLocation_test = _previous;
        Olympus_2.Services.Simulation.SimulationStore.CacheParentOverride = _previousCacheParent;
        SuiteSeeder.ResetState();
        SqliteConnection.ClearAllPools();
        // About half a megabyte per test otherwise stays in the temp folder until the run ends (or for good,
        // when a run is stopped).
        foreach (var file in new[] { Path, Path + "-wal", Path + "-shm" })
        {
            try { File.Delete(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* removed with Root at exit */ }
        }
    }
}
