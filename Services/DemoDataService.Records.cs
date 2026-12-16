using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services;

/// <summary>What Demonstration Data added beyond units, tests and image series (see <see cref="DemoDataService"/>).</summary>
public sealed record DemoDataExtras(
    int Instruments, int SignedTests, int ResolvedFollowUps, int Retests, int QcChecks, int QcRecords,
    int DoseReports, int ShieldingDesigns, int Verifications, int Contacts, int CalendarTasks, int Facilities = 0, int SiteGroups = 0)
{
    public static readonly DemoDataExtras None = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>"10 instruments, 41 signed tests, …" for the result message; empty when nothing was added.</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            void Add(int n, string one, string many) { if (n > 0) parts.Add(n.Plural(one, many)); }
            Add(Facilities, "facility", "facilities");
            Add(SiteGroups, "site group", "site groups");
            Add(Instruments, "test instrument", "test instruments");
            Add(SignedTests, "signed test", "signed tests");
            Add(ResolvedFollowUps, "resolved follow-up", "resolved follow-ups");
            Add(Retests, "retest", "retests");
            Add(QcRecords, "QC record", "QC records");
            Add(DoseReports, "dosimetry report", "dosimetry reports");
            Add(ShieldingDesigns, "shielding design", "shielding designs");
            Add(Verifications, "shielding verification", "shielding verifications");
            Add(Contacts, "site contact", "site contacts");
            Add(CalendarTasks, "calendar task", "calendar tasks");
            return string.Join(", ", parts);
        }
    }
}

/// <summary>
/// Demonstration records for the features added after the first version: test equipment (and what each demo test
/// used), signatures, follow-ups and retests, due-date states, daily and weekly QC, dosimetry reports, site contacts
/// and calendar tasks. Everything is marked (<see cref="Marker"/> in notes or descriptions, MRNs starting
/// <see cref="DoseMrnPrefix"/>) so <see cref="Remove"/> deletes exactly what was added.
/// </summary>
public static partial class DemoDataService
{
    public const string DoseMrnPrefix = "DEMO-";
    public const string DemoCredentials = "MS, DABR";
    public const string DemoTechnologist = "Demo Technologist";

    /// <summary>Units whose current-year test is left out, so they are overdue.</summary>
    private static readonly HashSet<string> OverdueUnits = new(StringComparer.OrdinalIgnoreCase) { "DEMO-XR-103", "DEMO-PX-903" };

    /// <summary>Unit whose last test was a little under a year ago, so it is due soon.</summary>
    private const string DueSoonUnit = "DEMO-US-601";

    /// <summary>Units with daily or weekly QC checklists (the ACR starting checks for their modality).</summary>
    private static readonly string[] QcUnits = { "DEMO-CT-401", "DEMO-CT-402", "DEMO-CT-904", "DEMO-MG-701", "DEMO-MG-905", "DEMO-MR-501", "DEMO-NM-801" };

    /// <summary>QC units whose last few days or last week were not done, so the dashboard shows QC missed.</summary>
    private static readonly HashSet<string> QcLapsedUnits = new(StringComparer.OrdinalIgnoreCase) { "DEMO-MG-905", "DEMO-MR-501" };

    // ------------------------------------------------------------------ test equipment

    private sealed record DemoInstrument(string Name, string Category, string Make, string Model, string Serial,
        int? CalibratedMonthsAgo, int CalibrationYears = 1, bool Retired = false, string? Nuclide = null, double? Activity = null,
        string? ActivityUnit = null, DateTime? ActivityReference = null, double? MaxReading = null, string? ReadingUnit = null,
        int DueOffsetDays = 0);

    private const string MultiMeter = "RaySafe X2 R/F and MAM";
    private const string OldMultiMeter = "Unfors Xi";
    private const string Electrometer = "Radcal Accu-Gold+";
    private const string PencilChamber = "CT pencil chamber (10 cm)";
    private const string SurveyMeter = "Ludlum 9DP survey meter";
    private const string CheckSource = "Cs-137 check source";
    private const string CtPhantom = "ACR CT phantom (Gammex 464)";
    private const string MammoPhantom = "ACR mammography phantom";
    private const string MriPhantom = "ACR large MRI phantom";
    private const string UsPhantom = "Ultrasound QA phantom";
    private const string Thermometer = "Thermometer / barometer";
    private const string LuminanceMeter = "Luminance meter";

    private static readonly DemoInstrument[] DemoInstruments =
    {
        new(MultiMeter, "Multi-function meter (kVp, dose, time, HVL)", "RaySafe", "X2 R/F + MAM", "DEMO-X2-1187", 4),
        new(OldMultiMeter, "Multi-function meter (kVp, dose, time, HVL)", "Unfors", "Xi", "DEMO-XI-0412", 48, Retired: true),
        new(Electrometer, "Electrometer", "Radcal", "AGMS-DM+", "DEMO-AG-5531", 7),
        new(PencilChamber, "Ion chamber", "Radcal", "10X6-3CT", "DEMO-CT3-0927", 7),
        // Expired a month ago and not used since: the Dashboard's calibration warnings show it.
        new("Spare 6 cc ion chamber", "Ion chamber", "Radcal", "10X6-6", "DEMO-6CC-2210", 13),
        // Due in about three weeks.
        new(SurveyMeter, TestInstrument.SurveyMeterCategory, "Ludlum", "9DP", "DEMO-9DP-3381", 12, DueOffsetDays: 21,
            MaxReading: 5000, ReadingUnit: ReadingUnits.MicroSievertPerHour),
        new(CheckSource, TestInstrument.CheckSourceCategory, "Eckert & Ziegler", "RV-137", "DEMO-CS-0057", 3,
            Nuclide: "Cs-137", Activity: 5, ActivityUnit: ActivityUnits.MilliCurie, ActivityReference: new DateTime(2019, 3, 1)),
        new(CtPhantom, "Phantom", "Sun Nuclear", "Gammex 464", "DEMO-464-118", null),
        new(MammoPhantom, "Phantom", "Sun Nuclear", "Gammex 156", "DEMO-156-090", null),
        new(MriPhantom, "Phantom", "JM Specialty Parts", "ACR large", "DEMO-MRL-204", null),
        new(UsPhantom, "Phantom", "CIRS", "040GSE", "DEMO-040-776", null),
        new(Thermometer, "Thermometer / barometer", "Fluke", "1620A", "DEMO-1620-45", 2),
        new(LuminanceMeter, "Photometer", "RaySafe", "Solo Light", "DEMO-LUX-3302", 5)
    };

    /// <summary>The demonstration instruments, added once (found again by their note on later runs). Returns how many were added.</summary>
    private static int EnsureInstruments(DateTime today, out Dictionary<string, TestInstrument> byName)
    {
        byName = DemoInstrumentsInDatabase().ToDictionary(i => i.Name, StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var d in DemoInstruments)
        {
            if (byName.ContainsKey(d.Name)) continue;
            DateTime? calibrated = d.CalibratedMonthsAgo is { } months ? today.AddMonths(-months) : null;
            DateTime? due = calibrated?.AddYears(d.CalibrationYears).AddDays(d.DueOffsetDays);
            var instrument = new TestInstrument
            {
                Name = d.Name, Category = d.Category, Make = d.Make, Model = d.Model, SerialNumber = d.Serial,
                CalibrationDate = calibrated, CalibrationDue = due,
                CalibratedBy = calibrated is null ? null : d.Category == TestInstrument.CheckSourceCategory ? "Leak test: Demo Physicist" : "Demo Calibration Laboratory",
                CertificateNumber = calibrated is null ? null : $"DEMO-CAL-{1000 + added * 37}",
                IsRetired = d.Retired, Nuclide = d.Nuclide, Activity = d.Activity, ActivityUnit = d.ActivityUnit,
                ActivityReferenceDate = d.ActivityReference, MaxReading = d.MaxReading, ReadingUnit = d.ReadingUnit,
                Notes = $"{Marker} Made-up instrument for demonstrations."
            };
            InstrumentManager.Save(instrument);
            byName[d.Name] = instrument;
            added++;
        }
        return added;
    }

    private static List<TestInstrument> DemoInstrumentsInDatabase() =>
        InstrumentManager.GetInstruments(includeRetired: true).Where(i => i.Notes.ContainsText(Marker, StringComparison.Ordinal)).ToList();

    /// <summary>The demonstration instruments a test of this modality uses, by name (<paramref name="meter"/> is the multi-function meter).</summary>
    private static string[] InstrumentNamesFor(string modality, string meter) =>
        Modalities.Is(modality, Modalities.CT) ? new[] { Electrometer, PencilChamber, CtPhantom, Thermometer } :
        Modalities.Is(modality, Modalities.MRI) ? new[] { MriPhantom, Thermometer } :
        Modalities.Is(modality, Modalities.Ultrasound) ? new[] { UsPhantom } :
        Modalities.Is(modality, Modalities.NMGammaCamera) || Modalities.Is(modality, Modalities.NMPET) ? new[] { SurveyMeter, CheckSource } :
        Modalities.Is(modality, Modalities.MammoRoom) || Modalities.Is(modality, Modalities.MammoStereotactic) ? new[] { meter, MammoPhantom } :
        Modalities.Is(modality, Modalities.MammoMonitor) ? new[] { LuminanceMeter } :
        Modalities.Is(modality, Modalities.XRayCabinet) ? new[] { meter, SurveyMeter } :
        new[] { meter };

    /// <summary>
    /// The instruments of a sample test of this modality (the report designer's canvas): the demonstration instruments, made up in
    /// memory (no database), with a calibration due date some months after <paramref name="testDate"/>.
    /// </summary>
    internal static List<SessionInstrument> SampleInstruments(string modality, DateTime testDate)
    {
        var byName = DemoInstruments.ToDictionary(i => i.Name, StringComparer.OrdinalIgnoreCase);
        return InstrumentNamesFor(modality, MultiMeter).Select((name, i) =>
        {
            var d = byName[name];
            DateTime? due = d.CalibratedMonthsAgo is null ? null : testDate.AddMonths(4 + 2 * i);
            return new SessionInstrument(i + 1, d.Name, $"{d.Make} {d.Model}", d.Serial, due);
        }).ToList();
    }

    /// <summary>
    /// What a demo test of this modality used, as recorded on the test date: the calibration due date is the instrument's
    /// calibration anniversary that followed the test (so no test used expired equipment), and tests more than three
    /// years old used the multi-function meter that has since been retired.
    /// </summary>
    private static List<SessionInstrument> InstrumentsFor(string modality, DateTime testDate, DateTime today,
        IReadOnlyDictionary<string, TestInstrument> instruments)
    {
        var names = InstrumentNamesFor(modality, testDate < today.AddYears(-3) ? OldMultiMeter : MultiMeter);

        var used = new List<SessionInstrument>();
        foreach (var name in names)
        {
            if (!instruments.TryGetValue(name, out var i) || i.Id is not { } id) continue;
            DateTime? due = null;
            if (i.CalibrationDue is { } d)
            {
                while (d.AddYears(-1) > testDate) d = d.AddYears(-1);
                while (d <= testDate) d = d.AddYears(1);
                due = d;
            }
            used.Add(new SessionInstrument(id, i.Name, i.MakeModel, i.SerialNumber, due));
        }
        return used;
    }

    // ------------------------------------------------------------------ signing, follow-ups, retests

    /// <summary>
    /// For the units just added: follow-ups get a severity, who was told and (for all but the latest test) a fix;
    /// up to two units with a failed latest test get a passing retest of the failed items; then every completed test
    /// is signed except the latest test of every third unit, which is left to sign. DEMO-CT-402's follow-ups are left
    /// as they are, because its ring-artifact series is linked to the first open one.
    /// </summary>
    private static (int Signed, int Resolved, int Retests) AddSignaturesAndFollowUps(IReadOnlyList<Units> units, Random random,
        DateTime today, IReadOnlyDictionary<string, TestInstrument> instruments)
    {
        var resolved = 0;
        var retests = 0;
        var signed = 0;
        string[] responsible = { "Vendor field service", "Site biomedical engineering", "Radiology manager", "Vendor field service" };

        foreach (var unit in units)
        {
            if (unit.id is not { } unitId) continue;
            var sessions = TestManager.GetSessions(unitId).Where(s => s.Id is not null && s.IsComplete).OrderBy(s => s.TestDate).ToList();
            if (sessions.Count == 0) continue;
            var dates = sessions.ToDictionary(s => s.Id!.Value, s => s.TestDate);

            // The follow-ups were opened when each test was saved (today); date them from their test instead.
            Db.Execute($"UPDATE TestIssues SET OpenedDate = (SELECT s.TestDate FROM TestSessions s WHERE s.ID = TestIssues.SessionID) " +
                       $"WHERE VerificationID IS NULL AND SessionID IN ({string.Join(",", dates.Keys)})");

            var skipIssues = string.Equals(unit.SerialNumber, ArtifactUnit, StringComparison.OrdinalIgnoreCase);
            var latest = sessions[^1];
            if (!skipIssues)
            {
                foreach (var issue in TestIssues.Get(unitId))
                {
                    if (!dates.TryGetValue(issue.SessionId, out var testDate)) continue;
                    var severity = random.NextDouble() < 0.3 ? TestIssues.Minor : random.NextDouble() < 0.85 ? TestIssues.Major : TestIssues.Critical;
                    TestIssues.Update(issue.Id, severity, responsible[random.Next(responsible.Length)], testDate.AddDays(random.Next(0, 3)));
                    if (issue.SessionId == latest.Id) continue;
                    TestIssues.Resolve(issue.Id, $"{Pick(random, FixDescriptions)} (demonstration data).", testDate.AddDays(random.Next(10, 45)));
                    resolved++;
                }

                // A retest of only the failed items, for two units whose latest test failed.
                if (retests < 2 && !CtImageUnits.Contains(unit.SerialNumber ?? "") && latest.OverallResult == TestStatus.Fail
                    && AddRetest(unit, latest, random, today, instruments) is { } retest)
                {
                    retests++;
                    foreach (var issue in TestIssues.Get(unitId).Where(i => i.SessionId == latest.Id))
                    {
                        TestIssues.Resolve(issue.Id, "Repaired by the vendor; the retest passed (demonstration data).", retest.TestDate);
                        resolved++;
                    }
                    sessions.Add(retest);
                }
            }

            var leaveLatestUnsigned = IndexOf(units, unit) % 3 == 0;
            for (var i = 0; i < sessions.Count; i++)
            {
                if (i == sessions.Count - 1 && leaveLatestUnsigned) continue;
                var s = sessions[i];
                TestManager.Sign(s.Id!.Value, DemoPhysicist, DemoCredentials, s.TestDate.AddDays(random.Next(1, 6)).AddHours(15).ToUniversalTime());
                signed++;
            }
        }
        return (signed, resolved, retests);
    }

    private static readonly string[] FixDescriptions =
    {
        "Generator recalibrated by the vendor; values within tolerance at the check",
        "Collimator light field realigned",
        "Detector recalibrated (gain and offset maps)",
        "Faulty component replaced; checked after the repair",
        "Software updated by the vendor and the setting corrected"
    };

    /// <summary>A completed retest of the latest test's failed items, two weeks later, re-measured until they pass.</summary>
    private static TestSession? AddRetest(Units unit, TestSession latestSummary, Random random, DateTime today,
        IReadOnlyDictionary<string, TestInstrument> instruments)
    {
        if (latestSummary.Id is not { } latestId || TestManager.GetSession(latestId) is not { } latest) return null;
        if (SuiteManager.GetVersion(latest.SuiteVersionId) is not { } version) return null;
        // The retest runs on the original test's stamped suite version and layers.
        var assignment = new SuiteAssignment(version, null, AssignmentSources.Retest, latest.OverrideMake, latest.OverrideModel, null,
            SuiteManager.GetSuiteByModality(Modalities.Normalize(unit.Modality)), null, latest.UnitAttributes);
        var unitType = Modalities.Normalize(unit.Modality) ?? unit.Modality ?? "";
        var resolved = SuiteResolver.Resolve(version.ParseDefinition(), latest.OverrideMake, latest.OverrideModel,
            UnitAttributeReader.FromSnapshot(latest.UnitAttributes, unitType));
        var date = latest.TestDate.AddDays(14);
        if (date > today) date = today;
        var retest = TestSessionFactory.CreateRetest(latest, date, DemoPhysicist, assignment);
        if (retest is null) return null;

        var tests = resolved.TestList.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var results = retest.Results.Where(r => tests.ContainsKey(r.TestId)).ToList();
        // Tests that are not retested keep the readings of the original test, so a result that needs them still evaluates.
        var kept = latest.Results.Where(r => results.All(x => !string.Equals(x.TestId, r.TestId, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(r => r.TestId, r => new Dictionary<string, string?>(r.Inputs, StringComparer.OrdinalIgnoreCase), StringComparer.Ordinal);
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var inputs = results.ToDictionary(r => r.TestId, r => MakeInputs(tests[r.TestId], random, 0), StringComparer.Ordinal);
            FillResults(results, resolved, inputs, kept, latest.UnitAttributes, unitType);
            if (results.All(r => r.Status != TestStatus.Fail)) break;
        }
        if (results.Count == 0) return null;
        retest.Results = results;
        retest.Status = TestSession.Complete;
        retest.Notes = "Retest of the failed items after the repair (demonstration data).";
        retest.Instruments = InstrumentsFor(unit.Modality ?? "", date, today, instruments);
        TestManager.SaveSession(retest);
        if (retest.Id is { } id) TestIssues.LinkRetest(latestId, id);
        return retest;
    }

    // ------------------------------------------------------------------ daily and weekly QC

    /// <summary>The ACR starting checks on each QC unit, with about six weeks of records (a few missed or out of limits).</summary>
    private static (int Checks, int Records) AddQc(IReadOnlyList<Units> units, Random random, DateTime today)
    {
        var checksAdded = 0;
        var records = 0;
        foreach (var unit in units.Where(u => QcUnits.Contains(u.SerialNumber, StringComparer.OrdinalIgnoreCase)))
        {
            if (unit.id is not { } unitId) continue;
            var lapsed = QcLapsedUnits.Contains(unit.SerialNumber ?? "");
            foreach (var template in QualityControl.StandardChecks(unit.Modality))
            {
                var check = new QcCheck
                {
                    UnitId = unitId, Frequency = template.Frequency, Name = template.Name, LowLimit = template.LowLimit,
                    HighLimit = template.HighLimit, Units = template.Units, CreatedDate = today.AddDays(-60)
                };
                var checkId = QualityControl.AddCheck(check);
                checksAdded++;

                if (check.Frequency == QcCheck.Daily)
                {
                    for (var day = today.AddDays(-42); day < today; day = day.AddDays(1))
                    {
                        if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                        if (lapsed && day >= today.AddDays(-3)) continue;
                        if (random.NextDouble() < 0.04) continue;   // missed
                        records += RecordQc(checkId, check, day, random);
                    }
                }
                else
                {
                    var lastWeek = QualityControl.StartOfWeek(today).AddDays(lapsed ? -14 : -7);
                    for (var week = QualityControl.StartOfWeek(today).AddDays(-42); week <= lastWeek; week = week.AddDays(7))
                        records += RecordQc(checkId, check, week.AddDays(random.Next(0, 3)), random);
                }
            }
        }
        return (checksAdded, records);
    }

    private static int RecordQc(int checkId, QcCheck check, DateTime day, Random random)
    {
        var (value, note) = QcValue(check.Name, random);
        QualityControl.Record(checkId, day, value, DemoTechnologist, note);
        return 1;
    }

    /// <summary>A plausible reading for one of the standard checks; about one in forty is out of limits.</summary>
    private static (double Value, string? Note) QcValue(string name, Random random)
    {
        var bad = random.NextDouble() < 0.025;
        var z = Gaussian(random);
        string? note = bad ? "Repeated after recalibration; service informed (demonstration data)." : null;
        double v = name switch
        {
            _ when name.Contains("mean CT number", StringComparison.OrdinalIgnoreCase) => bad ? 8.4 : Math.Round(0.6 + z * 1.6, 1),
            _ when name.Contains("noise", StringComparison.OrdinalIgnoreCase) => Math.Round(4.9 + z * 0.25, 2),
            _ when name.Contains("Artifacts", StringComparison.OrdinalIgnoreCase) => bad ? 1 : 0,
            _ when name.Contains("fibers", StringComparison.OrdinalIgnoreCase) => bad ? 1.5 : random.NextDouble() < 0.5 ? 4.5 : 5,
            _ when name.Contains("speck", StringComparison.OrdinalIgnoreCase) => bad ? 2.5 : random.NextDouble() < 0.7 ? 4 : 3.5,
            _ when name.Contains("masses", StringComparison.OrdinalIgnoreCase) => bad ? 1.5 : random.NextDouble() < 0.6 ? 4 : 3.5,
            _ when name.Contains("Centre frequency", StringComparison.OrdinalIgnoreCase) => Math.Round(63_876_420 + z * 35),
            _ when name.Contains("Transmitter", StringComparison.OrdinalIgnoreCase) => Math.Round(112 + z * 0.8, 1),
            _ when name.Contains("diameter", StringComparison.OrdinalIgnoreCase) => bad ? 192.6 : Math.Round(190 + z * 0.4, 1),
            _ when name.Contains("uniformity", StringComparison.OrdinalIgnoreCase) => Math.Round(2.8 + z * 0.35, 2),
            _ when name.Contains("1 = yes", StringComparison.OrdinalIgnoreCase) => bad ? 0 : 1,
            _ => Math.Round(1 + z * 0.05, 2)
        };
        return (v, note);
    }

    // ------------------------------------------------------------------ dosimetry

    private sealed record DemoDose(string Serials, string ExamType, string Method, int DaysAgo, string Patient, int Age,
        (string Key, string Value)[] Inputs, string Notes);

    private static readonly DemoDose[] DemoDoses =
    {
        new("DEMO-XR-101", DoseReport.Radiography, DoseWorksheet.RadiographOutput, 21, "Demo Patient, Alex", 34,
            new[] { ("kvp", "81"), ("output", "0.052"), ("refDistance", "100"), ("mas", "20"), ("fsd", "80"), ("bsf", "1.35"), ("exposures", "3") },
            "Lumbar spine, three views. Entrance dose requested by the referring physician."),
        new("DEMO-RF-110", DoseReport.Fluoroscopy, DoseWorksheet.FluoroRateTime, 48, "Demo Patient, Blair", 61,
            new[] { ("rate", "18"), ("refDistance", "60"), ("minutes", "6.5"), ("fsd", "52"), ("bsf", "1.3") },
            "Barium swallow with extended screening."),
        new("DEMO-CA-301", DoseReport.Fluoroscopy, DoseWorksheet.FluoroReferenceKerma, 75, "Demo Patient, Casey", 58,
            new[] { ("kar", "2840"), ("kap", "186"), ("firp", "54"), ("fsd", "48"), ("bsf", "1.3"), ("table", "0.8") },
            "Prolonged procedure; reference air kerma above the 3 Gy notification level was not reached. Skin check advised."),
        new("DEMO-CT-401", DoseReport.Ct, DoseWorksheet.CtDlp, 12, "Demo Patient, Devon", 46,
            new[] { ("ctdi", "14.2"), ("length", "42"), ("region", "Abdomen"), ("phantom", "32"), ("ap", "24"), ("lat", "33") },
            "Abdomen and pelvis with contrast. SSDE for the patient file."),
        new("DEMO-CT-402", DoseReport.Fetal, DoseWorksheet.FetalCtInRange, 30, "Demo Patient, Emery", 29,
            new[] { ("ga", "11"), ("ctdi", "9.8") },
            "Trauma CT before the pregnancy was known; the uterus was within the scanned range."),
        new("DEMO-XR-102", DoseReport.Fetal, DoseWorksheet.FetalFromEntrance, 95, "Demo Patient, Finley", 31,
            new[] { ("ga", "7"), ("esd", "2.4"), ("fraction", "0.22") },
            "AP pelvis; entrance dose from the radiography worksheet.")
    };

    /// <summary>Six dosimetry reports at the main site, worked out with the real worksheet (once; MRNs start DEMO-).</summary>
    private static int AddDoseReports(int siteId, IReadOnlyDictionary<string, int> unitIds, DateTime today)
    {
        var existing = Db.Query("SELECT COUNT(*) FROM DoseReports WHERE PatientMRN LIKE $p", r => r.Int(0) ?? 0, ("$p", DoseMrnPrefix + "%"))
            .FirstOrDefault();
        if (existing > 0) return 0;
        var added = 0;
        foreach (var d in DemoDoses)
        {
            if (!unitIds.TryGetValue(d.Serials, out var unitId)) continue;
            var inputs = d.Inputs.ToDictionary(x => x.Key, x => (string?)x.Value, StringComparer.OrdinalIgnoreCase);
            var calculation = DoseWorksheet.Calculate(d.ExamType, d.Method, inputs);
            var examDate = today.AddDays(-d.DaysAgo);
            var report = new DoseReport
            {
                SiteId = siteId, PatientMrn = $"{DoseMrnPrefix}{1001 + added:0000}", PatientName = d.Patient,
                PatientDob = examDate.AddYears(-d.Age).AddDays(-37 * (added + 1)), ExamType = d.ExamType, ExamDate = examDate,
                Physicist = DemoPhysicist, Method = d.Method, Inputs = inputs,
                Results = calculation.Results.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase),
                Notes = $"{d.Notes} {Marker}", UnitIds = new List<int> { unitId }
            };
            DoseReports.Save(report);
            added++;
        }
        return added;
    }

    // ------------------------------------------------------------------ site contacts

    private static readonly (string Site, string Name, string Role, string Phone, string Email)[] DemoContacts =
    {
        (MainSite, "Jordan Demo", "Radiology Manager", "(555) 010-2001", "jordan.demo@example.com"),
        (MainSite, "Riley Demo", "Lead CT Technologist", "(555) 010-2002", "riley.demo@example.com"),
        ("Lakeshore Community Hospital", "Casey Demo", "Director of Imaging", "(555) 010-2501", "casey.demo@example.com"),
        ("Lakeshore Community Hospital", "Avery Demo", "Radiation Safety Officer", "(555) 010-2502", "avery.demo@example.com"),
        (SecondSite, "Morgan Demo", "Imaging Director", "(555) 010-3001", "morgan.demo@example.com"),
        (SecondSite, "Taylor Demo", "Radiation Safety Officer", "(555) 010-3002", "taylor.demo@example.com"),
        ("Bellwether Women's Imaging Center", "Quinn Demo", "Lead Mammographer", "(555) 010-3501", "quinn.demo@example.com"),
        ("Bellwether Women's Imaging Center", "Harper Demo", "Center Manager", "(555) 010-3502", "harper.demo@example.com"),
        ("Pinecrest Multi-Specialty Clinic", "Rowan Demo", "Practice Administrator", "(555) 010-4001", "rowan.demo@example.com"),
        ("Pinecrest Multi-Specialty Clinic", "Sage Demo", "Dental Office Manager", "(555) 010-4002", "sage.demo@example.com")
    };

    /// <summary>Two contacts per site (once). The first is primary only when the site has no contacts of its own.</summary>
    private static int AddContacts(IReadOnlyDictionary<string, int> siteIds)
    {
        var added = 0;
        foreach (var group in DemoContacts.GroupBy(c => c.Site))
        {
            if (!siteIds.TryGetValue(group.Key, out var siteId)) continue;
            var current = SiteContacts.ForSite(siteId);
            if (current.Any(c => c.Notes.ContainsText(Marker, StringComparison.Ordinal))) continue;
            var first = current.Count == 0;
            foreach (var c in group)
            {
                SiteContacts.Save(new SiteContact
                {
                    SiteId = siteId, Name = c.Name, Role = c.Role, Phone = c.Phone, Email = c.Email, IsPrimary = first,
                    Notes = $"{Marker} Made-up contact."
                });
                first = false;
                added++;
            }
        }
        return added;
    }

    // ------------------------------------------------------------------ calendar

    /// <summary>A few tasks for the signed-in account, on the default board and the dashboard calendar (once; none when nobody is signed in).</summary>
    private static int AddCalendarTasks(DateTime today)
    {
        if (GlobalConfig.currentUser is not { UserId: { } userId } user) return 0;
        if (DemoCalendarTaskIds().Count > 0) return 0;

        var board = Models.Boards.TaskBoardManager.GetDefaultBoard();
        int Column(Models.Boards.BoardColumnType type) => board?.FirstOf(type)?.Id ?? 0;
        int? Unit(string? serial) => serial is null
            ? null
            : Db.Query("SELECT ID FROM Units WHERE SerialNumber = $s", r => r.Int(0), ("$s", serial)).FirstOrDefault();

        // Cards in every kind of column of the default board: dated and not, linked to a unit and not, one finished
        // and waiting for approval.
        var toDo = Models.Boards.BoardColumnType.ToDo;
        var tasks = new (string Name, DateTime Start, DateTime End, string Description, Models.Boards.BoardColumnType Column, bool Dated, string? UnitSerial)[]
        {
            ("Annual survey: CT 2 (DEMO-CT-402)", NextWeekday(today.AddDays(7)).AddHours(8), NextWeekday(today.AddDays(7)).AddHours(12),
                $"Annual physics survey at {MainSite}, room 121. Bring the electrometer, pencil chamber and ACR CT phantom.", toDo, true, "DEMO-CT-402"),
            ("Shielding follow-up: Room 101 west wall", NextWeekday(today.AddDays(3)).AddHours(13), NextWeekday(today.AddDays(3)).AddHours(14),
                "Re-survey the west wall after the contractor adds lead behind the cabinet penetration.", Models.Boards.BoardColumnType.InProgress, true, null),
            ("Send the survey meter for calibration", today.AddDays(14), today.AddDays(15),
                "The Ludlum 9DP is due for calibration this month.", toDo, true, null),
            ("Review MR 1 weekly QC", NextWeekday(today.AddDays(-5)).AddHours(10), NextWeekday(today.AddDays(-5)).AddHours(11),
                "Weekly QC was missed last week; check with the MR lead technologist.", toDo, true, "DEMO-MR-501"),
            ("Order a replacement ACR phantom insert", today, today.AddDays(1),
                "The low-contrast insert is scratched. No date yet: order when the quote arrives.", toDo, false, null),
            ("Draft the annual QC summary for clients", today, today.AddDays(1),
                "One page per site: tests done, follow-ups open and closed.", toDo, false, null),
            ("Check last month's dosimetry report", NextWeekday(today.AddDays(-2)).AddHours(9), NextWeekday(today.AddDays(-2)).AddHours(10),
                "Finished: waiting for an administrator's approval.", Models.Boards.BoardColumnType.Done, true, null)
        };
        foreach (var t in tasks)
        {
            var id = CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = t.Name, StartAt = t.Start, EndAt = t.End, Description = $"{t.Description} {Marker}",
                AssignedUserId = userId, AssignedUserName = user.DisplayName,
                IsScheduled = t.Dated, UnitId = Unit(t.UnitSerial),
                ColumnId = t.Column == Models.Boards.BoardColumnType.Done ? 0 : Column(t.Column)
            }, Array.Empty<TaskAttachment>(), Array.Empty<int>(), user);
            // A new task never starts in a Done column: the finished example is moved there, which completes it.
            if (t.Column == Models.Boards.BoardColumnType.Done && Column(t.Column) is var done and not 0)
                CalendarTaskRepository.MoveTask(id, done, 0, user);
        }
        return tasks.Length;
    }

    private static List<int> DemoCalendarTaskIds() =>
        TableExists("CalendarTasks")
            ? Db.Query("SELECT ID FROM CalendarTasks WHERE Description LIKE $m", r => r.Int(0) ?? 0, ("$m", "%" + Marker + "%"))
            : new List<int>();

    /// <summary>
    /// Demo tests and verifications are signed examples, but their rows are synthetic and must be removable with
    /// the demo units. Preserve the normal signed-record protection for anything not signed by the demo identity.
    /// </summary>
    private static void PrepareDemoRecordsForUnitRemoval(IReadOnlyCollection<int> unitIds)
    {
        if (unitIds.Count == 0) return;
        var units = string.Join(",", unitIds);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var otherSignedTests = Db.ScalarLong(transaction, $"""
            SELECT COUNT(*) FROM TestSessions
            WHERE UnitID IN ({units}) AND SignedDate IS NOT NULL
              AND (Physicist IS NOT $by OR SignedBy IS NOT $by OR SignedCredentials IS NOT $credentials)
            """, ("$by", DemoPhysicist), ("$credentials", DemoCredentials));
        var otherSignedVerifications = Db.ScalarLong(transaction, $"""
            SELECT COUNT(*) FROM ShieldingVerifications
            WHERE UnitID IN ({units}) AND SignedDate IS NOT NULL
              AND (SignedBy IS NOT $by OR SignedCredentials IS NOT $credentials
                   OR DesignID NOT IN (SELECT ID FROM ShieldingDesigns WHERE UnitID IN ({units}) AND Notes LIKE $marker))
            """, ("$by", DemoPhysicist), ("$credentials", DemoCredentials), ("$marker", "%" + Marker + "%"));
        if (otherSignedTests + otherSignedVerifications > 0)
            throw new InvalidOperationException(
                "Demonstration units contain signed records that were not created as demonstration data and cannot be removed.");

        Db.Execute(transaction, $"""
            UPDATE TestSessions SET SignedBy = NULL, SignedCredentials = NULL, SignedDate = NULL
            WHERE UnitID IN ({units}) AND SignedDate IS NOT NULL AND Physicist = $by AND SignedBy = $by AND SignedCredentials = $credentials
            """, ("$by", DemoPhysicist), ("$credentials", DemoCredentials));
        Db.Execute(transaction, $"""
            UPDATE ShieldingVerifications SET Status = 'Complete', SignedBy = NULL, SignedCredentials = NULL,
                SignedDate = NULL, ModifiedDate = $modified
            WHERE UnitID IN ({units}) AND SignedDate IS NOT NULL AND SignedBy = $by AND SignedCredentials = $credentials
              AND DesignID IN (SELECT ID FROM ShieldingDesigns WHERE UnitID IN ({units}) AND Notes LIKE $marker)
            """, ("$by", DemoPhysicist), ("$credentials", DemoCredentials), ("$marker", "%" + Marker + "%"),
            ("$modified", DateTime.UtcNow));
        // Approved and archived designs are locked against deletion (D127): the demonstration's own go back to Draft first.
        Db.Execute(transaction, $"""
            UPDATE ShieldingDesigns SET Status = 'Draft'
            WHERE UnitID IN ({units}) AND Status IN ('Approved', 'Archived') AND Notes LIKE $marker
            """, ("$marker", "%" + Marker + "%"));
        transaction.Commit();
    }

    private static DateTime NextWeekday(DateTime day)
    {
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        return day.Date;
    }

    // ------------------------------------------------------------------ removal

    /// <summary>
    /// Deletes the records of the newer features that belong to the given demonstration units (follow-ups, QC) and
    /// the marked records that don't belong to a unit (dosimetry reports, contacts, calendar tasks). Instruments are
    /// removed by <see cref="RemoveDemoInstruments"/> once the units (and so their tests) are gone.
    /// </summary>
    private static void RemoveUnitRecords(IReadOnlyCollection<int> unitIds)
    {
        if (unitIds.Count > 0)
        {
            var units = string.Join(",", unitIds);
            Db.Execute($"DELETE FROM TestIssues WHERE (VerificationID IS NULL AND SessionID IN (SELECT ID FROM TestSessions WHERE UnitID IN ({units}))) " +
                       $"OR VerificationID IN (SELECT ID FROM ShieldingVerifications WHERE UnitID IN ({units})) " +
                       $"OR QcRecordID IN (SELECT ID FROM QcRecords WHERE UnitID IN ({units})) OR (SessionID = 0 AND UnitID IN ({units}))");
            Db.Execute($"DELETE FROM QcRecords WHERE UnitID IN ({units})");
            Db.Execute($"DELETE FROM QcChecks WHERE UnitID IN ({units})");
        }

        foreach (var id in Db.Query("SELECT ID FROM DoseReports WHERE PatientMRN LIKE $p", r => r.Int(0) ?? 0, ("$p", DoseMrnPrefix + "%")))
            DoseReports.Delete(id);

        foreach (var id in Db.Query("SELECT ID FROM SiteContacts WHERE Notes LIKE $m", r => r.Int(0) ?? 0, ("$m", "%" + Marker + "%")))
            SiteContacts.Delete(id);

        var tasks = DemoCalendarTaskIds();
        if (tasks.Count > 0)
        {
            Db.Execute($"DELETE FROM CalendarTaskAttachments WHERE TaskID IN ({string.Join(",", tasks)})");
            Db.Execute($"DELETE FROM CalendarTaskUnits WHERE TaskID IN ({string.Join(",", tasks)})");
            Db.Execute($"DELETE FROM CalendarTasks WHERE ID IN ({string.Join(",", tasks)})");
        }
    }

    /// <summary>Deletes the marked instruments; one still used by a record that isn't demonstration data is retired instead.</summary>
    private static int RemoveDemoInstruments()
    {
        var count = 0;
        foreach (var instrument in DemoInstrumentsInDatabase())
        {
            if (InstrumentManager.UsageCount(instrument.Id!.Value) == 0) InstrumentManager.Delete(instrument.Id.Value);
            else if (!instrument.IsRetired)
            {
                instrument.IsRetired = true;
                InstrumentManager.Save(instrument);
            }
            count++;
        }
        return count;
    }

    private static bool TableExists(string name) =>
        Db.Query("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n", r => r.Int(0) ?? 0, ("$n", name)).FirstOrDefault() > 0;

    private static T Pick<T>(Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];

    private static int IndexOf(IReadOnlyList<Units> units, Units unit)
    {
        for (var i = 0; i < units.Count; i++) if (ReferenceEquals(units[i], unit)) return i;
        return -1;
    }
}
