using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>What adding or removing demonstration data did.</summary>
public sealed record DemoDataResult(int Units, int Sessions, int ReferenceModels, string Message);

/// <summary>
/// Adds (and removes) made-up equipment and test history for demonstrations: reference models across
/// the modalities, units at the "Prov Test" site (plus a few at "Providence Imaging Center" so models
/// have a fleet to compare with), and several years of completed tests generated from each protocol's
/// sample settings. Everything it creates is marked so it can be removed again: units have serial
/// numbers starting "DEMO-", and reference models it created carry a note.
/// </summary>
public static class DemoDataService
{
    public const string SerialPrefix = "DEMO-";
    public const string Marker = "[Demonstration data]";
    public const string MainSite = "Prov Test";
    public const string SecondSite = "Providence Imaging Center";
    public const string DemoPhysicist = "Demo Physicist";

    private sealed record DemoModel(string Group, string UnitType, string Make, string Model, (string Key, string Value)[] Values);

    private sealed record DemoUnit(string Site, string Serial, string UnitType, string Make, string Model, string Room,
        string Department, string LocalId, double Quality = 0);

    private static readonly DemoModel[] DemoModels =
    {
        new(ModalityGroup.XRay, Modalities.XRayRoom, "Siemens", "Ysio Max", new[] { ("maxKvp", "150"), ("detectorType", "DR flat panel") }),
        new(ModalityGroup.XRay, Modalities.XRayRoom, "Carestream", "DRX-Evolution Plus", new[] { ("maxKvp", "150"), ("detectorType", "DR flat panel") }),
        new(ModalityGroup.XRay, Modalities.XRayPortable, "GE", "AMX Navigate", new[] { ("maxKvp", "125"), ("generatorType", "Battery / capacitor") }),
        new(ModalityGroup.Fluoroscopy, Modalities.FluoroRoom, "Siemens", "Luminos dRF Max", new[] { ("detectorType", "Flat panel") }),
        new(ModalityGroup.Fluoroscopy, Modalities.FluoroCArm, "GE", "OEC Elite CFD", new[] { ("detectorType", "Flat panel"), ("kapMeter", "Yes") }),
        new(ModalityGroup.CT, Modalities.CT, "GE", "Revolution EVO", new[] { ("detectorRows", "64"), ("bore", "70") }),
        new(ModalityGroup.CT, Modalities.CT, "Siemens", "SOMATOM go.Up", new[] { ("detectorRows", "32"), ("bore", "70") }),
        new(ModalityGroup.MRI, Modalities.MRI, "Siemens", "MAGNETOM Altea", new[] { ("fieldStrength", "1.5"), ("bore", "70") }),
        new(ModalityGroup.Ultrasound, Modalities.Ultrasound, "GE", "LOGIQ E10", new[] { ("formFactor", "Cart") }),
        new(ModalityGroup.Mammography, Modalities.MammoRoom, "Hologic", "Selenia Dimensions", new[] { ("tomosynthesis", "Yes"), ("targetFilter", "W/Rh, W/Ag") }),
        new(ModalityGroup.NuclearMedicine, Modalities.NMGammaCamera, "Siemens", "Symbia Intevo", new[] { ("heads", "2"), ("hybridCt", "Yes") })
    };

    private static readonly DemoUnit[] DemoUnits =
    {
        new(MainSite, "DEMO-XR-101", Modalities.XRayRoom, "Siemens", "Ysio Max", "101", "Radiology", "XR 1"),
        new(MainSite, "DEMO-XR-102", Modalities.XRayRoom, "Carestream", "DRX-Evolution Plus", "102", "Radiology", "XR 2"),
        new(MainSite, "DEMO-XR-103", Modalities.XRayRoom, "Siemens", "Ysio Max", "103", "Emergency", "XR ED", Quality: -1.2),
        new(MainSite, "DEMO-PX-201", Modalities.XRayPortable, "GE", "AMX Navigate", "—", "Radiology", "Portable 1"),
        new(MainSite, "DEMO-RF-110", Modalities.FluoroRoom, "Siemens", "Luminos dRF Max", "110", "Radiology", "R/F 1"),
        new(MainSite, "DEMO-CA-301", Modalities.FluoroCArm, "GE", "OEC Elite CFD", "OR 3", "Surgery", "C-arm 1"),
        new(MainSite, "DEMO-CT-401", Modalities.CT, "GE", "Revolution EVO", "120", "Radiology", "CT 1"),
        new(MainSite, "DEMO-CT-402", Modalities.CT, "Siemens", "SOMATOM go.Up", "121", "Emergency", "CT 2"),
        new(MainSite, "DEMO-MR-501", Modalities.MRI, "Siemens", "MAGNETOM Altea", "130", "Radiology", "MR 1"),
        new(MainSite, "DEMO-US-601", Modalities.Ultrasound, "GE", "LOGIQ E10", "140", "Radiology", "US 1"),
        new(MainSite, "DEMO-MG-701", Modalities.MammoRoom, "Hologic", "Selenia Dimensions", "150", "Breast Imaging", "Mammo 1"),
        new(MainSite, "DEMO-NM-801", Modalities.NMGammaCamera, "Siemens", "Symbia Intevo", "160", "Nuclear Medicine", "NM 1"),
        // A second site, so each model has other units to be compared with.
        new(SecondSite, "DEMO-XR-901", Modalities.XRayRoom, "Siemens", "Ysio Max", "1", "Imaging", "PIC XR 1"),
        new(SecondSite, "DEMO-XR-902", Modalities.XRayRoom, "Siemens", "Ysio Max", "2", "Imaging", "PIC XR 2", Quality: 0.6),
        new(SecondSite, "DEMO-PX-903", Modalities.XRayPortable, "GE", "AMX Navigate", "—", "Imaging", "PIC Portable"),
        new(SecondSite, "DEMO-CT-904", Modalities.CT, "GE", "Revolution EVO", "5", "Imaging", "PIC CT"),
        new(SecondSite, "DEMO-MG-905", Modalities.MammoRoom, "Hologic", "Selenia Dimensions", "7", "Imaging", "PIC Mammo")
    };

    /// <summary>True when demonstration units exist.</summary>
    public static bool IsInstalled() =>
        Db.Query("SELECT COUNT(*) FROM Units WHERE SerialNumber LIKE $p", r => r.Int(0) ?? 0, ("$p", SerialPrefix + "%"))
            .FirstOrDefault() > 0;

    /// <summary>Adds the demonstration data (units already present are left as they are).</summary>
    public static DemoDataResult Add(DateTime? today = null, int seed = 20261106)
    {
        ClientAccess.EnsureCanEdit();
        var now = (today ?? DateTime.Today).Date;
        var equipment = new EquipmentManager();
        var sites = equipment.GetSites();
        var siteIds = sites.Where(s => !string.IsNullOrWhiteSpace(s.Name) && s.SiteID is not null)
            .GroupBy(s => s.Name!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().SiteID!.Value, StringComparer.OrdinalIgnoreCase);
        if (!siteIds.ContainsKey(MainSite))
            return new DemoDataResult(0, 0, 0, $"There is no site called \"{MainSite}\". Add it in the Equipment Manager first.");

        // Reference models: reuse one with the same make and model, otherwise create it (marked).
        var references = new ReferenceDataManager();
        var existing = references.GetReferenceModels();
        var modelIds = new Dictionary<(string, string), int>();
        var modelsAdded = 0;
        foreach (var m in DemoModels)
        {
            var match = existing.FirstOrDefault(r => string.Equals(r.Modality, m.Group, StringComparison.OrdinalIgnoreCase) &&
                                                     Same(r.Make, m.Make) && Same(r.Model, m.Model));
            if (match?.Id is { } id)
            {
                modelIds[(m.Make, m.Model)] = id;
                continue;
            }

            var model = new ReferenceModel
            {
                Modality = m.Group, Make = m.Make, Model = m.Model, UnitType = m.UnitType,
                Notes = $"{Marker} Sample reference model for demonstrating testing and comparisons."
            };
            foreach (var (key, value) in m.Values) model[key] = value;
            modelIds[(m.Make, m.Model)] = references.AddReferenceModel(model);
            modelsAdded++;
        }

        // Units, each with a few years of tests.
        var random = new Random(seed);
        var existingSerials = equipment.GetUnits().Select(u => u.SerialNumber ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unitsAdded = 0;
        var sessionsAdded = 0;
        foreach (var d in DemoUnits)
        {
            if (!siteIds.TryGetValue(d.Site, out var siteId) || existingSerials.Contains(d.Serial)) continue;
            var unit = new Units
            {
                SiteID = siteId, Modality = d.UnitType, Make = d.Make, Model = d.Model, SerialNumber = d.Serial,
                Room = d.Room, Department = d.Department, LocalID = d.LocalId, Owner = DemoPhysicist,
                ReferenceModelID = modelIds[(d.Make, d.Model)],
                Notes = $"{Marker} Made-up unit with generated test history, for demonstrations."
            };
            if (!equipment.AddUnit(unit)) continue;
            unitsAdded++;
            sessionsAdded += AddHistory(unit, d.Quality, random, now);
        }

        // Existing units of the same makes and models are linked too, so they join the comparisons.
        DatabaseSchema.LinkUnitsToReferenceModels();

        var second = siteIds.ContainsKey(SecondSite) ? "" : $" (no \"{SecondSite}\" site, so its units were skipped)";
        return new DemoDataResult(unitsAdded, sessionsAdded, modelsAdded,
            unitsAdded == 0
                ? "The demonstration data is already there."
                : $"Added {unitsAdded} units with {sessionsAdded} tests and {modelsAdded} reference models{second}.");
    }

    /// <summary>Removes the demonstration units (with their tests) and the reference models it created.</summary>
    public static DemoDataResult Remove()
    {
        ClientAccess.EnsureCanEdit();
        var equipment = new EquipmentManager();
        var units = equipment.GetUnits().Where(u => u.SerialNumber?.StartsWith(SerialPrefix, StringComparison.OrdinalIgnoreCase) == true).ToList();
        var sessions = 0;
        foreach (var unit in units)
        {
            sessions += unit.id is { } id ? TestManager.GetSessions(id).Count : 0;
            equipment.DeleteUnit(unit.id);
        }

        var models = new ReferenceDataManager().GetReferenceModels().Where(m => m.Notes?.Contains(Marker, StringComparison.Ordinal) == true).ToList();
        foreach (var model in models)
        {
            // Other units that were linked to a demonstration model keep their make and model, unlinked.
            Db.Execute("UPDATE Units SET ReferenceModelID = NULL WHERE ReferenceModelID = $id", ("$id", model.Id));
            new ReferenceDataManager().DeleteReferenceModel(model.Id);
        }

        return new DemoDataResult(units.Count, sessions, models.Count,
            units.Count == 0 && models.Count == 0
                ? "There is no demonstration data to remove."
                : $"Removed {units.Count} units, {sessions} tests and {models.Count} reference models.");
    }

    // ------------------------------------------------------------------ test history

    /// <summary>An acceptance test at installation, then annual surveys up to this year.</summary>
    private static int AddHistory(Units unit, double quality, Random random, DateTime today)
    {
        var protocol = TestProtocolService.For(unit.Modality);
        if (protocol is null || unit.id is not { } unitId) return 0;

        var installYear = today.Year - random.Next(2, 6);
        // Each unit sits a little off the model's typical values, so units differ from one another.
        var unitBias = protocol.Tests.ToDictionary(t => t.Id, _ => Gaussian(random) * 0.5 + quality * 0.9);
        var count = 0;
        for (var year = installYear; year <= today.Year; year++)
        {
            var date = new DateTime(year, random.Next(2, 11), random.Next(1, 28));
            if (date > today) date = today.AddDays(-random.Next(3, 40));
            if (year == installYear) date = new DateTime(year, random.Next(1, 4), random.Next(1, 28));
            var session = new TestSession
            {
                UnitId = unitId,
                UnitType = protocol.UnitType,
                ProtocolName = protocol.Name,
                ProtocolVersion = protocol.Version,
                TestDate = date,
                TestType = year == installYear ? "Acceptance test" : "Annual survey",
                Physicist = DemoPhysicist,
                Status = TestSession.Complete,
                Notes = year == installYear ? "Acceptance testing at installation (demonstration data)." : null
            };
            var age = year - installYear;
            foreach (var test in protocol.Tests)
                session.Results.Add(MakeResult(test, random, unitBias[test.Id] + age * 0.08 * Math.Sign(quality == 0 ? 1 : quality)));
            TestManager.SaveSession(session);
            count++;
        }

        return count;
    }

    private static TestResult MakeResult(TestDefinition test, Random random, double offset)
    {
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var sample = test.Sample ?? new TestSample();
        foreach (var input in test.Inputs)
        {
            if (test.IsChecklist)
            {
                inputs[input.Id] = random.NextDouble() < 0.975 ? TestStatus.ItemPass : TestStatus.ItemFail;
                continue;
            }

            var nominal = input.Nominal ?? 1;
            var z = Gaussian(random);
            double value;
            if (TestMethods.Is(test.Method, TestMethods.Linearity))
                value = nominal * sample.Scale * (1 + z * sample.Spread + offset * sample.Spread * 0.5);
            else if (TestMethods.Is(test.Method, TestMethods.Cov))
                value = nominal * (1 + z * sample.Spread * (1 + Math.Max(0, offset) * 0.6));
            else if (sample.Absolute || nominal == 0)
                value = nominal + sample.Bias + (z + offset) * sample.Spread;
            else
                value = nominal * (1 + sample.Bias + (z + offset) * sample.Spread);
            inputs[input.Id] = Round(value).ToString(CultureInfo.InvariantCulture);
        }

        var evaluation = TestEvaluator.Evaluate(test, inputs);
        return new TestResult
        {
            TestId = test.Id, TestName = test.Name, Section = test.Section, Method = test.Method,
            ResultValue = evaluation.Value is { } v ? Math.Round(v, Math.Clamp(test.Decimals + 2, 0, 8)) : null,
            ResultUnit = test.ResultUnit, Decimals = test.Decimals, Status = evaluation.Status,
            LimitMin = test.Limits?.Min, LimitMax = test.Limits?.Max,
            Notes = evaluation.Status == TestStatus.Fail ? "Out of tolerance: service called (demonstration data)." : null,
            Inputs = inputs
        };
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
