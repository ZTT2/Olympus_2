using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services;

/// <summary>What adding or removing demonstration data did.</summary>
public sealed record DemoDataResult(int Units, int Sessions, int ReferenceModels, string Message, int ImageSeries = 0,
    DemoDataExtras? Extras = null);

/// <summary>
/// Adds (and removes) made-up equipment and test history for demonstrations: five facilities with their photos and more than
/// 200 units of every modality (DemoDataService.Fleet.cs), linked to reference models whose capability fields the practice
/// suites read, and one to three years of annual tests per unit on the suites of the practice default release. On the practice
/// suites the readings come from completed practice reports, moved a little (DemoDataService.Practice.cs); on other suites
/// from each test's sample settings. Everything it creates is marked so it can be removed again: units have serial numbers
/// starting "DEMO-", reference models it created carry a note, its sites keep their demonstration address. The records of the
/// newer features (test equipment, signatures, follow-ups, QC, dosimetry, contacts, calendar tasks and shielding) are added by
/// the other parts of this class (DemoDataService.Records.cs, DemoDataService.Shielding.cs).
/// </summary>
public static partial class DemoDataService
{
    public const string SerialPrefix = "DEMO-";
    public const string Marker = "[Demonstration data]";
    public const string MainSite = "Cedar Ridge Regional Medical Center";
    public const string SecondSite = "Summit Outpatient Imaging";
    public const string DemoPhysicist = "Demo Physicist";

    // Scan settings of the synthetic image series (ruling R2: the existing disc phantom with ACR labels).
    public const string AcrCtSetting = "ACR – Adult abdomen";
    public const string WaterSetting = "Daily water";
    public const string AcrT1Setting = "ACR – T1";
    public const string AcrT2Setting = "ACR – T2";
    public const string ArtifactSetting = "Abdomen routine";
    public const string ArtifactDescription = "Ring artifact at the isocentre";

    /// <summary>The refusal for adding or removing the demonstration data as anyone but an administrator.</summary>
    public const string AdministratorRefusal = "Only an administrator can add or remove the demonstration data.";

    /// <summary>Synthetic series are written here, then saved (anonymised) through <see cref="SeriesSaver"/> and deleted.</summary>
    public static string ImageTempRoot => Path.Combine(Path.GetTempPath(), "Olympus", "DemoImages");

    private static readonly HashSet<string> CtImageUnits = new(StringComparer.OrdinalIgnoreCase) { "DEMO-CT-401", "DEMO-CT-402", "DEMO-CT-904" };
    private const string MrImageUnit = "DEMO-MR-501";
    private const string DriftUnit = "DEMO-CT-401";
    private const string ArtifactUnit = "DEMO-CT-402";

    /// <summary>True when demonstration units exist.</summary>
    public static bool IsInstalled() =>
        Db.Query("SELECT COUNT(*) FROM Units WHERE SerialNumber LIKE $p", r => r.Int(0) ?? 0, ("$p", SerialPrefix + "%"))
            .FirstOrDefault() > 0;

    /// <summary>
    /// Adds the demonstration data (facilities and units already present are left as they are). With <paramref name="includeImages"/>
    /// false the synthetic image series, the slowest part, are not written.
    /// </summary>
    public static DemoDataResult Add(DateTime? today = null, int seed = 20261106, bool includeImages = true)
    {
        // Demo data uses the built-in radionuclide table explicitly: it must not fail on (or carry) an installation's
        // radionuclide-data.json, blocked or not (A14-22).
        using var builtInTable = RadionuclideDataService.UseBuiltInTable();
        ClientAccess.EnsureAdministrator(AdministratorRefusal);
        var now = (today ?? DateTime.Today).Date;
        var siteIds = EquipmentManager.GetSites().Where(s => !string.IsNullOrWhiteSpace(s.Name) && s.SiteID is not null)
            .GroupBy(s => s.Name!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().SiteID!.Value, StringComparer.OrdinalIgnoreCase);
        var fleet = Fleet(FullFleet);
        var sitesAdded = EnsureFacilities(siteIds, fleet.Select(u => u.Site).ToHashSet(StringComparer.OrdinalIgnoreCase));

        var existingSerials = EquipmentManager.GetUnits().Select(u => u.SerialNumber ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toAdd = fleet.Where(u => siteIds.ContainsKey(u.Site) && !existingSerials.Contains(u.Serial)).ToList();

        // Reference models: an existing one of the same make and model (its blank capability fields filled in), else a new one (marked).
        var modelIds = EnsureReferenceModels(toAdd.Select(u => u.Spec), out var modelsAdded);

        // Test equipment first, so each test can record what it used.
        var instrumentsAdded = EnsureInstruments(now, out var instruments);

        // Units, each with one to three years of tests. Each unit has a random stream of its own (from its serial number),
        // so adding units to the fleet never changes another unit's history.
        var addedUnits = new List<Units>();
        var unitsAdded = 0;
        var sessionsAdded = 0;
        var imagesAdded = 0;
        foreach (var d in toAdd)
        {
            var hash = StableHash(d.Serial);
            var unit = new Units
            {
                SiteID = siteIds[d.Site], Modality = d.Spec.UnitType, Make = d.Spec.Make, Model = d.Spec.Model, SerialNumber = d.Serial,
                Room = d.Room, Department = d.Department, LocalID = d.LocalId, Owner = DemoPhysicist,
                ReferenceModelID = modelIds[d.SpecKey], TestIntervalMonths = d.IntervalMonths,
                ManufactureDate = new DateTime(now.Year - 3 - (int)(hash % 8), 1 + (int)(hash / 8 % 12), 1 + (int)(hash / 96 % 28)),
                PhotoPath = CopyPhoto(PhotoFileFor(d), GlobalConfig.assetPath_Units),
                Notes = $"{Marker} Made-up unit with generated test history, for demonstrations."
            };
            if (!EquipmentManager.AddUnit(unit)) continue;
            unitsAdded++;
            addedUnits.Add(unit);
            sessionsAdded += AddHistory(d, unit, new Random(seed ^ (int)hash), now, instruments);
            if (includeImages) imagesAdded += AddImages(unit, d.Serial);
        }
        // Each series removed its own temporary folder. The folder above them is shared by every Olympus on this
        // computer, so it is only removed when nothing is left in it: another run may be writing there right now.
        Cleanup.TryDeleteFolder(ImageTempRoot, recursive: false, log: false);   // not empty, or in use: leave it

        // The newer features, from a random stream of their own so the tests and image series above don't change.
        var extras = DemoDataExtras.None with { Instruments = instrumentsAdded, Facilities = sitesAdded };
        if (addedUnits.Count > 0)
        {
            var more = new Random(seed + 1);
            var (signed, resolved, retests) = AddSignaturesAndFollowUps(addedUnits, more, now, instruments);
            sessionsAdded += retests;
            var (qcChecks, qcRecords) = AddQc(addedUnits, more, now);
            var (designs, verifications) = AddShielding(addedUnits, more, now, instruments);
            var mainUnits = addedUnits.Where(u => u.SiteID == siteIds[MainSite] && u.id is not null && u.SerialNumber is not null)
                .ToDictionary(u => u.SerialNumber!, u => u.id!.Value, StringComparer.OrdinalIgnoreCase);
            extras = extras with
            {
                SignedTests = signed, ResolvedFollowUps = resolved, Retests = retests, QcChecks = qcChecks, QcRecords = qcRecords,
                ShieldingDesigns = designs, Verifications = verifications,
                DoseReports = AddDoseReports(siteIds[MainSite], mainUnits, now)
            };
        }
        extras = extras with { Contacts = AddContacts(siteIds), CalendarTasks = AddCalendarTasks(now), SiteGroups = EnsureDemoGroups() };

        // Existing units of the same makes and models are linked too, so they join the comparisons.
        DatabaseSchema.LinkUnitsToReferenceModels();

        var failing = addedUnits.Where(u => u.id is not null).SelectMany(u => TestManager.GetSessions(u.id!.Value))
            .Count(s => s.OverallResult == TestStatus.Fail);
        var facilities = addedUnits.Select(u => u.SiteID).Distinct().Count();
        var also = extras.Summary.Length == 0 ? "" : $" Also added {extras.Summary}.";
        return new DemoDataResult(unitsAdded, sessionsAdded, modelsAdded,
            unitsAdded == 0
                ? "The demonstration data is already there." + also
                : $"Added {unitsAdded} units at {facilities.Plural("facility", "facilities")} with {sessionsAdded} tests " +
                  $"({failing} with a failing result), {imagesAdded} image series and {modelsAdded} reference models.{also}",
            imagesAdded, extras);
    }

    /// <summary>
    /// Removes the demonstration units (with their tests), the reference models it created (and the fields it filled in on
    /// others), its facilities once they are empty, and its photos.
    /// </summary>
    public static DemoDataResult Remove()
    {
        ClientAccess.EnsureAdministrator(AdministratorRefusal);
        var units = EquipmentManager.GetUnits().Where(u => u.SerialNumber?.StartsWith(SerialPrefix, StringComparison.OrdinalIgnoreCase) == true).ToList();
        PrepareDemoRecordsForUnitRemoval(units.Where(u => u.id is not null).Select(u => u.id!.Value).ToList());
        // Follow-ups and QC aren't removed with a unit, so the demonstration ones go first (with the other marked records).
        RemoveUnitRecords(units.Where(u => u.id is not null).Select(u => u.id!.Value).ToList());
        var sessions = 0;
        foreach (var unit in units)
        {
            sessions += unit.id is { } id ? TestManager.GetSessions(id).Count : 0;
            EquipmentManager.DeleteUnit(unit.id);
        }

        var models = ReferenceDataManager.GetReferenceModels().Where(m => m.Notes.ContainsText(Marker, StringComparison.Ordinal)).ToList();
        foreach (var model in models)
        {
            // Other units that were linked to a demonstration model keep their make and model, unlinked.
            Db.Execute("UPDATE Units SET ReferenceModelID = NULL WHERE ReferenceModelID = $id", ("$id", model.Id));
            ReferenceDataManager.DeleteReferenceModel(model.Id);
        }
        ClearFilledFields();

        var instruments = RemoveDemoInstruments();
        var groups = RemoveDemoGroups();
        var sites = RemoveDemoSites();
        RemoveDemoPhotos();

        return new DemoDataResult(units.Count, sessions, models.Count,
            units.Count == 0 && models.Count == 0 && instruments == 0 && sites == 0 && groups == 0
                ? "There is no demonstration data to remove."
                : $"Removed {units.Count} units, {sessions} tests, {models.Count} reference models, {instruments} test instruments and " +
                  $"{sites.Plural("facility", "facilities")}, with their photos, image series, QC, follow-ups, shielding designs, " +
                  "dosimetry reports, site contacts, calendar tasks and site groups.");
    }

    // ------------------------------------------------------------------ image series

    /// <summary>
    /// Synthetic image series for the CT and MR demonstration units, one set per test session, linked to it; the first
    /// session's series are the baselines. DEMO-CT-401's latest series drift by +6 HU in the disc, and DEMO-CT-402 gets a
    /// ring-artifact record (linked to its open follow-up when it has one). Saved through <see cref="SeriesSaver"/>, so
    /// they are anonymised like real images.
    /// </summary>
    private static int AddImages(Units unit, string serial)
    {
        var ct = CtImageUnits.Contains(serial);
        if ((!ct && !string.Equals(serial, MrImageUnit, StringComparison.OrdinalIgnoreCase)) || unit.id is not { } unitId) return 0;
        var sessions = TestManager.GetSessions(unitId).Where(x => x.Id is not null).OrderBy(x => x.TestDate).ToList();
        var count = 0;
        for (var i = 0; i < sessions.Count; i++)
        {
            var session = sessions[i];
            var first = i == 0;
            var date = session.TestDate;
            if (ct)
            {
                var drift = string.Equals(serial, DriftUnit, StringComparison.OrdinalIgnoreCase) && !first && i == sessions.Count - 1 ? 6 : 0;
                count += SaveSeries(unitId, SeriesKinds.Test, AcrCtSetting, first, session.Id, null, null, date,
                    folder => SyntheticDicom.WriteCtSeries(folder, 8, size: 256, hu: SyntheticDicom.Disc(64, 100 + drift),
                        seriesDescription: "ACR abdomen", studyDate: date));
                count += SaveSeries(unitId, SeriesKinds.Test, WaterSetting, first, session.Id, null, null, date,
                    folder => SyntheticDicom.WriteCtSeries(folder, 4, size: 256, hu: SyntheticDicom.Disc(64, 0),
                        seriesDescription: "Daily water", studyDate: date));
            }
            else
            {
                count += SaveSeries(unitId, SeriesKinds.Test, AcrT1Setting, first, session.Id, null, null, date,
                    folder => SyntheticDicom.WriteMrSeries(folder, 4, weighting: "T1", studyDate: date, seriesDescription: "ACR T1"));
                count += SaveSeries(unitId, SeriesKinds.Test, AcrT2Setting, first, session.Id, null, null, date,
                    folder => SyntheticDicom.WriteMrSeries(folder, 4, weighting: "T2", studyDate: date, seriesDescription: "ACR T2"));
            }
        }
        if (string.Equals(serial, ArtifactUnit, StringComparison.OrdinalIgnoreCase) && sessions.Count > 0)
        {
            var date = sessions[^1].TestDate;
            var issue = TestIssues.Get(unitId).OrderBy(x => x.Id).FirstOrDefault()?.Id;
            count += SaveSeries(unitId, SeriesKinds.Artifact, ArtifactSetting, false, null, issue, ArtifactDescription, date,
                folder => SyntheticDicom.WriteCtSeries(folder, 4, size: 256, hu: SyntheticDicom.RingArtifact(SyntheticDicom.Disc(64, 40)),
                    seriesDescription: "Abdomen routine", studyDate: date));
        }
        return count;
    }

    /// <summary>Writes one synthetic series to a temporary folder, saves it to the unit and deletes the folder; 1 when saved.</summary>
    private static int SaveSeries(int unitId, string kind, string scanSetting, bool baseline, int? sessionId, int? issueId,
        string? description, DateTime date, Action<string> write)
    {
        var folder = Path.Combine(ImageTempRoot, Guid.NewGuid().ToString("N"));
        try
        {
            write(folder);
            // On the thread pool, so blocking here can't wait on a UI thread the save resumes on.
            Task.Run(async () =>
            {
                var scan = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, CancellationToken.None);
                var series = scan.Series.Single();
                await SeriesSaver.SaveAsync(new SaveSeriesRequest(series, unitId, kind, scanSetting, baseline, sessionId,
                    Array.Empty<string>(), issueId, null, description, null, null, null), null, CancellationToken.None, date.ToUniversalTime());
            }).GetAwaiter().GetResult();
            return 1;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or DicomException
                                       or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogService.Warn($"Demonstration image series \"{scanSetting}\" for unit {unitId} was not saved.", e);
            return 0;
        }
        finally
        {
            Cleanup.TryDeleteFolder(folder, log: false);
        }
    }

    // ------------------------------------------------------------------ test history

    /// <summary>
    /// One to three years of tests (the original units: three), each recording the instruments it used: an acceptance test
    /// first for a unit with fewer than three, then annual surveys up to this year. On a practice suite the readings come from
    /// one of the model's reading cases (<see cref="FillPractice"/>); otherwise from each test's sample settings. Some units'
    /// latest test is still in progress. The overdue units leave out this year's survey, and the due-soon unit's last survey was
    /// a little under a year ago.
    /// </summary>
    private static int AddHistory(FleetUnit d, Units unit, Random random, DateTime today, IReadOnlyDictionary<string, TestInstrument> instruments)
    {
        var assignment = ReleaseManager.ResolveFor((int?)null, unit).Assignment;
        if (assignment?.Resolved is not { } resolved || unit.id is not { } unitId) return 0;
        var unitType = Modalities.Normalize(unit.Modality) ?? unit.Modality ?? "";
        var cases = CasesFor(d.Spec, resolved, assignment.UnitAttributes, unitType);
        var baselines = Baselines(cases, resolved, assignment.UnitAttributes, unitType);
        var cleanest = baselines.Where(b => b.Problems == baselines[0].Problems).ToList();

        var years = d.Original ? 3 : random.Next(1, 4);
        var firstYear = today.Year - years + 1;
        var inProgress = !d.Original && random.NextDouble() < 0.06;
        // Each unit sits a little off the model's typical values, so units differ from one another (sample settings only).
        var unitBias = resolved.TestList.ToDictionary(t => t.Id, _ => Gaussian(random) * 0.5 + d.Quality * 0.9);
        var serial = unit.SerialNumber ?? "";
        var count = 0;
        for (var year = firstYear; year <= today.Year; year++)
        {
            var date = new DateTime(year, random.Next(1, 12), random.Next(1, 28));
            if (date > today) date = today.AddDays(-random.Next(3, 40));
            var skip = year == today.Year && (OverdueUnits.Contains(serial) || string.Equals(serial, DueSoonUnit, StringComparison.OrdinalIgnoreCase));
            if (year == today.Year - 1 && string.Equals(serial, DueSoonUnit, StringComparison.OrdinalIgnoreCase))
                date = today.AddYears(-1).AddDays(18);
            var acceptance = year == firstYear && years < 3;
            var session = TestSessionFactory.NewFromSuite(unitId, unitType, acceptance ? "Acceptance test" : "Annual survey",
                date, DemoPhysicist, assignment);
            session.Status = year == today.Year && inProgress ? TestSession.Draft : TestSession.Complete;
            if (cleanest.Count > 0)
            {
                FillPractice(session, resolved, cleanest[random.Next(cleanest.Count)], unitType, random, random.NextDouble() < FailShare);
                if (acceptance) session.Notes = "Acceptance testing at installation. " + session.Notes;
            }
            else
            {
                session.Notes = acceptance ? "Acceptance testing at installation (demonstration data)." : null;
                var age = year - firstYear;
                var inputs = resolved.TestList.ToDictionary(
                    t => t.Id, t => MakeInputs(t, random, unitBias[t.Id] + age * 0.08 * Math.Sign(d.Quality == 0 ? 1 : d.Quality)),
                    StringComparer.Ordinal);
                FillResults(session.Results, resolved, inputs, null, assignment.UnitAttributes, unitType);
            }
            if (skip) continue;   // after the readings, so the random sequence is unchanged
            session.Instruments = InstrumentsFor(unit.Modality ?? "", date, today, instruments);
            TestManager.SaveSession(session);
            count++;
        }

        return count;
    }

    /// <summary>
    /// Evaluates the readings of every test of the resolved suite through <see cref="SuiteTestEvaluator"/> (in dependency order, so a
    /// cross-test result sees its tests) and writes the readings, result, result status and limits onto the matching
    /// <paramref name="results"/>. <paramref name="otherInputs"/> holds the readings of tests that are not in
    /// <paramref name="inputs"/> but are needed to evaluate those that are (a retest's carried results).
    /// <paramref name="unitAttributes"/> is the test session's unit attribute snapshot, read back for the unit's modality, so
    /// tests with a unit attribute and the tests a condition left out evaluate as they do in the testing dialog.
    /// </summary>
    internal static void FillResults(IEnumerable<TestResult> results, ResolvedSuite resolved,
        IReadOnlyDictionary<string, Dictionary<string, string?>> inputs, IReadOnlyDictionary<string, Dictionary<string, string?>>? otherInputs,
        string? unitAttributes = null, string? modality = null)
    {
        var values = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
        if (otherInputs is not null) foreach (var (id, v) in otherInputs) values[id] = v;
        foreach (var (id, v) in inputs) values[id] = v;
        var pageSlots = new Dictionary<string, PageSlots>(StringComparer.Ordinal);
        var pageReaders = PageReadAnalysis.Analyze(resolved.Pages, resolved.TestList);
        foreach (var page in resolved.Pages)
        {
            var demo = PageDemoData.Fill(page);
            var entries = new PageEntries();
            foreach (var (key, value) in demo)
            {
                PageKeys.TryParse(key, out var k);
                if (k.Table is null) entries.Cell(k.Cell!, value);
                else entries.TableCell(k.Table, k.Column!, k.Row!.Value, value);
            }
            pageSlots[page.Id] = PageSlots.From(page, entries);
            foreach (var (id, readings) in inputs)
                if (page.Test == id || page.Test is null && pageReaders.Readers[page.Id].Contains(id))
                    foreach (var (key, value) in demo) readings[key] = value;
        }
        var evaluated = SuiteTestEvaluator.EvaluateSuite(resolved.TestList, resolved.Constants, values,
            unit: UnitAttributeReader.FromSnapshot(unitAttributes, modality), leftOut: resolved.LeftOutIds.ToList(), pages: pageSlots)
            .ToDictionary(e => e.TestId, StringComparer.Ordinal);
        foreach (var result in results)
        {
            if (!evaluated.TryGetValue(result.TestId, out var e) || !inputs.TryGetValue(result.TestId, out var readings)) continue;
            result.Inputs = readings;
            result.ResultValue = e.StoredValue;
            result.Status = e.Evaluation.Status;
            result.LimitMin = e.LimitMin;
            result.LimitMax = e.LimitMax;
            result.LimitMinExclusive = e.LimitMinExclusive;
            result.LimitMaxExclusive = e.LimitMaxExclusive;
            result.Notes = e.Evaluation.Status == TestStatus.Fail ? "Out of tolerance: service called (demonstration data)." : null;
        }
    }

    /// <summary>The number of sample readings of an input whose reading rule is "n".</summary>
    internal const int OpenReadingSamples = 3;

    /// <summary>
    /// The made-up readings of one suite test, from its <c>sample</c> parameters and <c>sample.style</c>. A single-reading
    /// input gets one reading under its id; a fixed-count input gets that many sample readings and an "n" input gets
    /// <see cref="OpenReadingSamples"/>, under <c>id#1</c>, <c>id#2</c>, ... (<see cref="ReadingKeys"/>).
    /// </summary>
    internal static Dictionary<string, string?> MakeInputs(SuiteTest test, Random random, double offset)
    {
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var sample = test.Sample ?? new SuiteSample();
        foreach (var input in test.Inputs)
        {
            if (test.IsChecklist)
            {
                inputs[input.Id] = random.NextDouble() < 0.975 ? TestStatus.ItemPass : TestStatus.ItemFail;
                continue;
            }

            var nominal = input.Nominal ?? 1;
            var readings = input.IsMultiReading ? input.FixedReadingCount ?? OpenReadingSamples : 1;
            for (var index = 1; index <= readings; index++)
            {
                var z = Gaussian(random);
                double value;
                if (string.Equals(sample.Style, SuiteSample.LinearityStyle, StringComparison.OrdinalIgnoreCase))
                    value = nominal * sample.Scale * (1 + z * sample.Spread + offset * sample.Spread * 0.5);
                else if (string.Equals(sample.Style, SuiteSample.RepeatStyle, StringComparison.OrdinalIgnoreCase))
                    value = nominal * (1 + z * sample.Spread * (1 + Math.Max(0, offset) * 0.6));
                else if (sample.Absolute || nominal == 0)
                    value = nominal + sample.Bias + (z + offset) * sample.Spread;
                else
                    value = nominal * (1 + sample.Bias + (z + offset) * sample.Spread);
                inputs[ReadingKeys.Key(input, index)] = Round(value).ToString(CultureInfo.InvariantCulture);
            }
        }

        return inputs;
    }

    /// <summary>Four significant figures, like a meter display.</summary>
    private static double Round(double value)
    {
        if (value == 0) return 0;
        var digits = Math.Clamp(3 - (int)Math.Floor(Math.Log10(Math.Abs(value))), 0, 6);
        return Math.Round(value, digits);
    }

    private static double Gaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = random.NextDouble();
        return Math.Clamp(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2), -3, 3);
    }

    private static bool Same(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}
