using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Integration;

namespace Olympus_2.Tests.Reporting;

/// <summary>One report of the golden-test set (spec §4.2): its name (also its fixture file name), site, unit, session, key images and letterhead.</summary>
public sealed record ReportFixtureSession(string Name, Sites Site, Units Unit, TestSession Session, IReadOnlyList<ReportImage> Images, ReportLetterhead Letterhead);

/// <summary>
/// The fixed demonstration sessions whose report text is saved as the golden fixtures (spec §4.2). They are built in the
/// current test database, which the caller creates with suites and whose admin password change it skips. Everything is
/// deterministic: fixed dates in 2026, fixed values, no random numbers and no clock. Call <see cref="Create"/> once per database.
/// </summary>
public static class ReportFixtureSessions
{
    private const string SiteName = "Sample Hospital";
    private const string Physicist = "Dr Sample";
    private const string Credentials = "DABR";

    /// <summary>The letterhead of every sample report except the legacy one.</summary>
    private static readonly ReportLetterhead Practice = new("Sample Practice", new[] { "1 Main St", "555-0100" }, null);

    /// <summary>A one-pixel valid PNG, used for the key images.</summary>
    private static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private static readonly DateTime FixedUtc = new(2026, 1, 10, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The sample reports: one base session per seeded modality, then a retest, a signed and amended session, one with
    /// key images, one with test equipment, one unlinked legacy session and one on a small fixture suite.
    /// </summary>
    public static IReadOnlyList<ReportFixtureSession> Create()
    {
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var site = AddSite();
        var fixtures = new List<ReportFixtureSession>();

        Units? ctUnit = null;
        SuiteAssignment? ctAssignment = null;
        TestSession? ctSession = null;
        var index = 0;
        foreach (var modality in Modalities.All)
        {
            index++;
            var unit = AddUnit(site, modality, $"FX-{index:00}", "Room " + index.ToString(CultureInfo.InvariantCulture));
            var assignment = AssignmentFor(unit);
            var session = Filled(unit, assignment, new DateTime(2026, 2, 1).AddDays(index), "Annual survey", cycle: true);
            TestManager.SaveSession(session);
            fixtures.Add(new ReportFixtureSession(Kebab(modality) + "-base", site, unit, session, Array.Empty<ReportImage>(), Practice));
            if (modality == Modalities.CT)
            {
                ctUnit = unit;
                ctAssignment = assignment;
                ctSession = session;
            }
        }

        // A retest of the CT base session's failed results.
        var retest = TestSessionFactory.CreateRetest(ctSession!, new DateTime(2026, 2, 20), Physicist, ctAssignment!)
                     ?? throw new InvalidOperationException("The CT base session has no failed result to retest.");
        FillResults(retest, ctAssignment!.Resolved!.TestList, cycle: false);
        retest.Status = TestSession.Complete;
        TestManager.SaveSession(retest);
        fixtures.Add(new ReportFixtureSession("retest", site, ctUnit!, retest, Array.Empty<ReportImage>(), Practice));

        // Signed on 4 March 2026, then amended once (version 2).
        var signedUnit = AddUnit(site, Modalities.MRI, "FX-signed", "Room 8");
        var signed = Filled(signedUnit, AssignmentFor(signedUnit), new DateTime(2026, 3, 4), "Annual survey", cycle: true);
        TestManager.SaveSession(signed);
        TestManager.Sign(signed.Id!.Value, Physicist, Credentials, new DateTime(2026, 3, 4, 15, 0, 0, DateTimeKind.Utc));
        var amended = TestManager.GetSession(signed.Id!.Value) ?? throw new InvalidOperationException("The signed session was not saved.");
        amended.Results[0].Notes = "Amended after signing: the note was corrected.";
        amended.AmendmentReason = "Correct the note on the first result";
        TestManager.SaveSession(amended);
        fixtures.Add(new ReportFixtureSession("signed-amended", site, signedUnit, amended, Array.Empty<ReportImage>(), Practice));

        // Key images: two pictures with captions and one whose picture is missing from the store.
        var imagesUnit = AddUnit(site, Modalities.CT, "FX-images", "Room 2");
        var withImages = Filled(imagesUnit, AssignmentFor(imagesUnit), new DateTime(2026, 4, 6), "Acceptance test", cycle: true);
        TestManager.SaveSession(withImages);
        var images = new List<ReportImage>
        {
            new ReportImage(TinyPng, "Figure 1: uniformity image"),
            new ReportImage(TinyPng, "Figure 2: sensitivity profile"),
            new ReportImage(Array.Empty<byte>(), "Figure 3: picture missing from the store")
        };
        fixtures.Add(new ReportFixtureSession("key-images", site, imagesUnit, withImages, images, Practice));

        // Test equipment: one instrument with a calibration due date, one with none recorded.
        var equipmentUnit = AddUnit(site, Modalities.Ultrasound, "FX-instruments", "Room 4");
        var equipment = Filled(equipmentUnit, AssignmentFor(equipmentUnit), new DateTime(2026, 5, 11), "Annual survey", cycle: true);
        equipment.Instruments = new List<SessionInstrument>
        {
            new SessionInstrument(1, "Ion chamber", "Unfors Xi", "UX-100", new DateTime(2027, 1, 15)),
            new SessionInstrument(2, "Survey meter", "Fluke 451P", "FL-7", null)
        };
        TestManager.SaveSession(equipment);
        fixtures.Add(new ReportFixtureSession("instruments", site, equipmentUnit, equipment, Array.Empty<ReportImage>(), Practice));

        // An unlinked legacy session: no suite version, the legacy protocol of its unit type, and no letterhead.
        var legacyUnit = AddUnit(site, Modalities.CT, "FX-legacy", "Room 5");
        var legacy = TestingTestData.CompleteSession(legacyUnit, new DateTime(2026, 6, 1));
        fixtures.Add(new ReportFixtureSession("legacy", site, legacyUnit, legacy, Array.Empty<ReportImage>(), ReportLetterhead.None));

        // A small fixture suite: a multi-reading input with all three readings entered, an Informational test, and a unit with no room.
        var fixtureAssignment = FixtureSuiteAssignment();
        var multiUnit = AddUnit(site, Modalities.Ultrasound, "FX-multi", null);
        var multi = Filled(multiUnit, fixtureAssignment, new DateTime(2026, 6, 10), "Acceptance test", cycle: true);
        TestManager.SaveSession(multi);
        fixtures.Add(new ReportFixtureSession("multi-reading", site, multiUnit, multi, Array.Empty<ReportImage>(), Practice));

        return fixtures;
    }

    /// <summary>Adds the sample site and returns it with its database id.</summary>
    private static Sites AddSite()
    {
        var added = EquipmentManager.AddSite(new Sites
        {
            Name = SiteName, FacilityName = "Sample Health", AddressLine1 = "1 Main St", City = "Providence", State = "Rhode Island",
            ZIP = "02903", Shortcode = "SH"
        });
        if (!added) throw new InvalidOperationException("The sample site could not be added.");
        return EquipmentManager.GetSites().Single(s => s.Name == SiteName);
    }

    /// <summary>Adds a unit of the modality with the given serial number and room (null for no room), and returns it with its database id.</summary>
    private static Units AddUnit(Sites site, string modality, string serial, string? room)
    {
        var unit = new Units
        {
            SiteID = site.SiteID, Modality = modality, Make = "Sample Make", Model = "Sample Model", SerialNumber = serial, Room = room
        };
        if (!EquipmentManager.AddUnit(unit)) throw new InvalidOperationException($"The sample unit {serial} could not be added.");
        return EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
    }

    /// <summary>The suite assignment a unit is tested with today (the practice default release).</summary>
    private static SuiteAssignment AssignmentFor(Units unit) =>
        new ReleaseManager().ResolveFor((int?)null, unit).Assignment
        ?? throw new InvalidOperationException($"No test suite is released for {unit.Modality}.");

    /// <summary>A new session on the assignment with every result filled and the session marked complete (not yet saved).</summary>
    private static TestSession Filled(Units unit, SuiteAssignment assignment, DateTime date, string testType, bool cycle)
    {
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, unit.Modality!, testType, date, Physicist, assignment);
        FillResults(session, assignment.Resolved!.TestList, cycle);
        session.Status = TestSession.Complete;
        return session;
    }

    /// <summary>
    /// Stores readings and statuses in the session's results, by test id: every reading of each input (all of a fixed
    /// count, three of an open-ended one), a value, the limits of the test, and a note on some. With <paramref name="cycle"/>
    /// the statuses cycle through Pass, Pass, Fail, Incomplete and Not performed; otherwise they are Pass. Informational
    /// tests are Recorded and checklists Pass.
    /// </summary>
    private static void FillResults(TestSession session, IReadOnlyList<SuiteTest> tests, bool cycle)
    {
        var statuses = new[] { TestStatus.Pass, TestStatus.Pass, TestStatus.Fail, TestStatus.Incomplete, TestStatus.NotPerformed };
        var byId = tests.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var sequence = 0;
        for (var position = 0; position < session.Results.Count; position++)
        {
            var result = session.Results[position];
            if (!byId.TryGetValue(result.TestId, out var test)) continue;

            double? first = null;
            foreach (var input in test.Inputs)
            {
                if (test.IsChecklist)
                {
                    result.Inputs[input.Id] = TestStatus.ItemPass;
                    continue;
                }

                var count = input.IsMultiReading ? Math.Min(input.FixedReadingCount ?? 3, 20) : 1;
                for (var reading = 1; reading <= count; reading++)
                {
                    var value = 1.5 + 0.25 * (sequence++ % 12);
                    first ??= value;
                    result.Inputs[ReadingKeys.Key(input, reading)] = value.ToString("0.0#", CultureInfo.InvariantCulture);
                }
            }

            result.ResultValue = test.IsChecklist ? null : first;
            result.LimitMin = test.IsInformational || test.IsChecklist ? null : Literal(test.Limits?.Min);
            result.LimitMax = test.IsInformational || test.IsChecklist ? null : Literal(test.Limits?.Max);
            result.Status = test.IsInformational ? TestStatus.Recorded
                : test.IsChecklist || !cycle ? TestStatus.Pass
                : statuses[position % statuses.Length];
            if (position % 4 == 0) result.Notes = "Measured twice; the two readings agree.";
        }
    }

    private static double? Literal(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Saves the small fixture suite as a published version of the ultrasound suite (version 900, not in any release) and
    /// returns the assignment that tests a unit with it. The suite is one multi-reading test, an Informational test.
    /// </summary>
    private static SuiteAssignment FixtureSuiteAssignment()
    {
        var suite = new SuiteManager().GetSuiteByModality(Modalities.Ultrasound) ?? throw new InvalidOperationException("The ultrasound suite is missing.");
        var definition = FixtureDefinition();
        var text = definition.ToJson();
        var version = new SuiteVersion
        {
            SuiteId = suite.Id, State = SuiteStates.Published, VersionNumber = 900, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = SuiteDefinition.Hash(text),
            CreatedDate = FixedUtc, PublishedDate = FixedUtc
        };
        int id;
        using (var connection = Db.Open())
        using (var transaction = connection.BeginTransaction())
        {
            id = SuiteManager.InsertVersion(transaction, version);
            transaction.Commit();
        }

        var stored = new SuiteManager().GetVersion(id) ?? throw new InvalidOperationException("The fixture suite version was not saved.");
        var resolved = SuiteResolver.Resolve(stored.ParseDefinition(), null, null, UnitAttributeReader.FromSnapshot(null, Modalities.Ultrasound));
        return new SuiteAssignment(stored, null, AssignmentSources.Default, null, null, null, suite, resolved, null);
    }

    private static SuiteDefinition FixtureDefinition() => new()
    {
        Equipment = new List<string> { "Ion chamber" },
        Tests = new List<SuiteTest>
        {
            new()
            {
                Id = "fixture-output", Name = "Output over several readings", Section = "Output", Kind = SuiteTest.Numeric,
                Criteria = "The mean of the three readings is within 5 % of 10 mGy.", Formula = "mean(reading)", ResultUnit = "mGy", Decimals = 2,
                Inputs = new List<SuiteInput> { new() { Id = "reading", Label = "Reading", Unit = "mGy", Nominal = 10, Readings = "3" } },
                Limits = new SuiteLimits { Min = "9.5", Max = "10.5" }
            },
            new()
            {
                Id = "fixture-temperature", Name = "Room temperature", Section = "Environment", Kind = SuiteTest.Informational,
                Formula = "temp", ResultUnit = "degC", Decimals = 1,
                Inputs = new List<SuiteInput> { new() { Id = "temp", Label = "Room temperature", Unit = "degC" } }
            }
        }
    };

    /// <summary>A name in lower-kebab-case: "X-ray Room" becomes "x-ray-room".</summary>
    private static string Kebab(string text) => Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
}

/// <summary>Normalises the text of a report page so the fixtures and the golden test compare the same thing on any machine.</summary>
public static class ReportFixtureText
{
    private static readonly Regex Whitespace = new(@"\s+");
    private static readonly Regex FooterTime = new(@"Generated .+? by Olympus");
    private static readonly Regex SignatureTime = new(@"Signed (?:[A-Za-z]+, )?[A-Za-z]+ \d{1,2}, \d{4} \d{1,2}:\d{2} [AP]M");

    /// <summary>
    /// The page text with every run of white space (including the narrow no-break space) collapsed to one space and
    /// trimmed, the footer time replaced by "Generated &lt;time&gt; by Olympus", and the signature time by "Signed &lt;time&gt;".
    /// </summary>
    /// <param name="pageText">The text of one page, as <see cref="PdfText.PageTexts"/> gives it.</param>
    public static string Normalise(string pageText)
    {
        var text = Whitespace.Replace(pageText, " ").Trim();
        text = FooterTime.Replace(text, "Generated <time> by Olympus");
        return SignatureTime.Replace(text, "Signed <time>");
    }
}
