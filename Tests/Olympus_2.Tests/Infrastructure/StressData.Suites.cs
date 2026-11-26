using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Infrastructure;

// WP-20: a suite with input pages, published and released, and a completed earlier test on it, so test entry, View Suite,
// Copy Previous and the designer can be measured. The seeded suites have no input pages.
public static partial class StressData
{
    /// <summary>The X-ray room example suite (docs/examples/xray-room-suite): 13 pages padded to <paramref name="pages"/>, and a make + model layer added beside the make layer.</summary>
    public static SuiteJsonReadResult XRayRoomSuiteFile(int pages = 20)
    {
        var path = Path.Combine(RepoRoot.Find(), "docs", "examples", "xray-room-suite", "xray-room.olympus-suite.json");
        var read = SuiteJson.Read(File.ReadAllText(path));
        Assert.True(read.Ok, "The X-ray room example suite could not be read.");
        var definition = read.Definition!;

        // Extra shared pages: copies of the shared ones, under new ids.
        var shared = definition.Pages.Where(p => p.Test is null).ToList();
        for (var i = 0; definition.Pages.Count < pages; i++)
        {
            var copy = TestPageCopier.Clone(shared[i % shared.Count]);
            copy.Id = $"{copy.Id}Extra{i + 1}";
            copy.Name = $"{copy.Name} (extra {i + 1})";
            definition.Pages.Add(copy);
        }

        // Two layers for a Siemens Ysio: the example's Siemens make layer and a Siemens / Ysio model layer.
        if (!definition.Overrides.Any(o => o.Make == "Siemens" && o.Model == "Ysio"))
        {
            var model = SuiteDefinition.FromJson(definition.ToJson()).Overrides.First(o => o.Make == "Siemens" && o.Model is null);
            model.Model = "Ysio";
            definition.Overrides.Add(model);
        }

        return read;
    }

    /// <summary>
    /// Imports, publishes and releases the X-ray room suite as the practice default (an administrator must be signed in; the
    /// database must have the suites). Returns the published version.
    /// </summary>
    public static SuiteVersion PublishXRayRoomSuite(int pages = 20)
    {
        var draft = SuiteManager.ImportDraft(XRayRoomSuiteFile(pages), "WP-20 baseline", replaceExistingDraft: true);
        var first = SuiteManager.Publish(draft.Id, "WP-20 baseline", Array.Empty<string>());
        if (!first.Published)
        {
            var warnings = first.Problems.Where(p => p.Severity == ProblemSeverity.Warning).Select(p => p.Code).Distinct().ToList();
            first = SuiteManager.Publish(draft.Id, "WP-20 baseline", warnings);
        }

        Assert.True(first.Published, "The X-ray room suite did not publish: " + string.Join("; ", first.Problems.Where(p => p.IsError).Select(p => p.Message)));
        var version = SuiteManager.GetVersion(draft.Id)!;

        var current = ReleaseManager.DefaultRelease();
        var release = ReleaseManager.CreateDraftRelease("WP-20 baseline release", null, current?.Id);
        var items = ReleaseManager.GetItems(release.Id).Where(i => i.Modality != Modalities.XRayRoom).ToList();
        items.Add(new ReleaseItem { ReleaseId = release.Id, Modality = Modalities.XRayRoom, SuiteVersionId = version.Id });
        ReleaseManager.SaveDraftRelease(release.Id, release.Name, null, release.ReportTemplate, items);
        Assert.True(ReleaseManager.PublishRelease(release.Id).Published);
        ReleaseManager.SetPracticeDefault(release.Id, acknowledgedGaps: true);
        return version;
    }

    /// <summary>The suite a unit gets (the signed-in user's release).</summary>
    public static SuiteAssignment AssignmentFor(Units unit)
    {
        var result = ReleaseManager.ResolveFor(GlobalConfig.currentUser, unit);
        Assert.NotNull(result.Assignment);
        return result.Assignment!;
    }

    /// <summary>Fills every empty reading and checklist item of a testing dialog with a plausible value (a target's own value, else 10 plus the test's number).</summary>
    public static void FillReadings(TestSessionEditorViewModel editor, int offset = 0)
    {
        foreach (var entry in editor.Tests.ToList())
        foreach (var input in entry.Inputs.ToList())
        {
            if (input.IsChecklist)
            {
                input.Value = TestStatus.ItemChoices[0];
                continue;
            }

            foreach (var reading in input.Readings.ToList())
            {
                if (!reading.IsEmpty) continue;
                var value = (input.Input.Nominal ?? 10 + entry.Index % 7) + offset * 0.01;
                reading.Value = value.ToString("0.###", CultureInfo.CurrentCulture);
            }
        }

        // Copies of every collection: a cell write refreshes the page's rows.
        foreach (var page in editor.InputPages.ToList())
        {
            foreach (var table in page.Tables.ToList())
            foreach (var row in table.Rows.ToList())
            foreach (var cell in row.Cells.ToList().Where(c => c.IsReading && c.CanEdit))
                cell.Text = (5 + row.Position % 5).ToString(CultureInfo.CurrentCulture);
            foreach (var cell in page.Cells.ToList().Where(c => c.IsReading && c.CanEdit))
                cell.Text = "7";
        }
    }

    /// <summary>Saves a Complete test of the unit's suite, dated <paramref name="daysAgo"/> days back, with every field filled: what Copy Previous reads.</summary>
    public static int SaveEarlierTest(Sites site, Units unit, SuiteAssignment assignment, int daysAgo = 90)
    {
        var date = DateTime.Today.AddDays(-daysAgo);
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, unit.Modality!, TestSession.TestTypes[0], date, null, assignment);
        var editor = new TestSessionEditorViewModel(new ShadUI.DialogManager(), site, unit, assignment.Resolved!, session, false);
        FillReadings(editor);
        var done = editor.BuildSession(TestSession.Complete);
        done.Id = null;
        TestManager.SaveSession(done);
        return done.Id!.Value;
    }
}
