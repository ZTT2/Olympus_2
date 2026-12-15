using System.IO.Compression;
using System.Text;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.PastResults;
using Olympus_2.ViewModels;
using DialogManager = ShadUI.DialogManager;

namespace Olympus_2.Tests.Services;

/// <summary>Hand Over Unit History (Q99): what is in the ZIP, what never is, and that nothing stays in the temporary folder.</summary>
public sealed class UnitHandoverTests : IDisposable
{
    private readonly string _root = UnitHandover.Root;

    public UnitHandoverTests() => UnitHandover.Root = Path.Combine(Path.GetTempPath(), "olympus-tests", "handover-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(UnitHandover.Root)) Directory.Delete(UnitHandover.Root, recursive: true);
        UnitHandover.Root = _root;
    }

    private static bool NothingLeft => !Directory.Exists(UnitHandover.Root) || Directory.GetFileSystemEntries(UnitHandover.Root).Length == 0;

    private sealed class Stand(Func<UnitReport, byte[]>? file = null) : IUnitHandoverContent
    {
        public Task<byte[]> TestReportPdf(Sites site, Units unit, int sessionId, CancellationToken ct) => Task.FromResult(Encoding.UTF8.GetBytes("report " + sessionId));
        public Task<byte[]> AttachedFile(UnitReport report, CancellationToken ct) => Task.FromResult(file?.Invoke(report) ?? Encoding.UTF8.GetBytes("attached"));
    }

    /// <summary>A unit with a signed, an unsigned, a draft and an imported test, a follow-up, a service call, an image series and notes that must stay out.</summary>
    internal static (Sites Site, Units Unit) Seed(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit("North Clinic");
        unit = EquipmentManager.GetUnit(unit.id!.Value)!;
        unit.Notes = "SECRET unit note";
        unit.ServiceContract = "SECRET contract 4500";
        Assert.True(EquipmentManager.EditUnit(unit));
        PastResultImports.Import(PastResultImportsTests.Plan(unit, "2021-04-03"), PastResultImportsTests.Source());
        var failed = TestingTestData.CompleteSession(unit, new DateTime(2025, 3, 4));
        failed.Notes = "Printed on the client copy";
        failed.Results[0].Status = TestStatus.Fail;
        failed.Results[0].Notes = "Repeated after a warm-up";   // a client copy prints a result's note, so the report keeps it
        TestManager.SaveSession(failed);
        TestIssues.OpenForFailures(failed, new DateTime(2025, 3, 5));
        var issue = Assert.Single(TestIssues.Get(unit.id));
        TestIssues.Update(issue.Id, issue.Severity, "SECRET colleague", new DateTime(2025, 3, 6));
        TestIssues.Resolve(issue.Id, "=HYPERLINK(\"x\") tube replaced", new DateTime(2025, 4, 1));
        TestManager.Sign(failed.Id!.Value, "Dr Test", "PhD");
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 4));
        TestingTestData.CompleteSession(unit, new DateTime(2026, 5, 4), status: TestSession.Draft);
        ServiceCalls.Add(unit.id!.Value, new DateTime(2025, 3, 20), new DateTime(2025, 4, 1), "Example Service", "Tube replaced");
        return (site, unit);
    }

    private static ImageSeries Series(int unitId) => new()
    {
        Id = 5, UnitId = unitId, ScanSetting = "Flat field", Modality = "DX", SeriesDescription = "SECRET^PATIENT", Description = "SECRET about the patient", Notes = "SECRET image note",
        StationName = "SECRET station", ImageCount = 2, SizeBytes = 3_400_000, AcquisitionDate = new DateTime(2025, 3, 4)
    };

    private static Dictionary<string, byte[]> Open(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        return archive.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        });
    }

    [AvaloniaFact]
    public async Task The_zip_holds_the_whole_history_and_none_of_our_notes()
    {
        using var db = TestDatabase.Create();
        PastResultImportsTests.SignIn(1);
        var (_, unit) = Seed(db);
        var sources = UnitHandoverData.Read(unit.id!.Value)! with { Images = [Series(unit.id.Value)], WithResolutions = true };
        var (zip, files) = await UnitHandover.BuildAsync(sources, UnitHandover.Plan(sources, [], new UnitHandoverContent()), [], null, TestContext.Current.CancellationToken);
        Assert.All(files, f => Assert.Null(f.Problem));
        Assert.True(NothingLeft);
        var content = Open(zip);
        Assert.Equal(new[]
        {
            "Follow-ups/Follow-ups.csv", "Images/Image list.csv", "Service/Service log.csv", "Test reports/2021-04-03_Past test.pdf", "Test reports/2025-03-04_Annual survey.pdf",
            "Tests/Test results.csv", "Tests/Tests.csv", "index.html"
        }, content.Keys.Order(StringComparer.Ordinal));

        string Text(string name) => name.EndsWith(".pdf", StringComparison.Ordinal) ? string.Join("\n", PdfText.PageTexts(content[name])) : Encoding.UTF8.GetString(content[name]);
        Assert.All(content.Keys, name => Assert.DoesNotContain("SECRET", Text(name)));
        Assert.Contains("Imported by Dr Test", Text("Test reports/2021-04-03_Past test.pdf"));
        var tests = Text("Tests/Tests.csv");
        Assert.Contains("Imported, not done in Olympus", tests);
        Assert.Contains("Complete, not signed", tests);
        Assert.DoesNotContain("2026-05-04", tests);   // the draft
        Assert.DoesNotContain("2026-05-04", Text("Tests/Test results.csv"));
        Assert.Contains("Imported by Dr Test", Text("Tests/Test results.csv"));
        var followUps = Text("Follow-ups/Follow-ups.csv");
        Assert.Contains("2025-04-01", followUps);
        Assert.DoesNotContain(",=HYPERLINK", followUps);   // a typed formula never runs in the receiver's spreadsheet
        Assert.DoesNotContain("\"=HYPERLINK", followUps);
        Assert.Contains("Printed on the client copy", Text("Test reports/2025-03-04_Annual survey.pdf"));   // the report is the one the client has
        Assert.DoesNotContain("Printed on the client copy", tests);
        Assert.Contains("Example Service,Tube replaced", Text("Service/Service log.csv"));
        Assert.Contains("Flat field", Text("Images/Image list.csv"));
        var index = Text("index.html");
        Assert.Contains("href=\"Test%20reports/2025-03-04_Annual%20survey.pdf\"", index);
        Assert.Contains("1 signed, 1 complete and not signed", index);
        Assert.Contains("Billing", index);
    }

    [Fact]
    public void The_image_list_never_names_an_artifact_record()
    {
        using var db = TestDatabase.Create();
        PastResultImportsTests.SignIn(1);
        var (_, unit) = db.AddSiteAndUnit();
        foreach (var kind in new[] { SeriesKinds.Test, SeriesKinds.Artifact })
            ImageSeriesManager.Register(Series(unit.id!.Value) with { Id = 0, Uid = kind, Kind = kind, ScanSetting = kind + " setting", Folder = "Images/" + kind }, [], []);
        Assert.Equal("Test setting", Assert.Single(UnitHandoverData.Read(unit.id!.Value)!.Images).ScanSetting);
    }

    [AvaloniaFact]
    public async Task How_a_follow_up_was_closed_goes_in_only_when_it_is_ticked()
    {
        using var db = TestDatabase.Create();
        PastResultImportsTests.SignIn(1);
        var (_, unit) = Seed(db);
        byte[]? saved = null;
        async Task<(string FollowUps, string Index)> Make(bool? tick)
        {
            var vm = new UnitHandoverViewModel(new DialogManager(), UnitHandoverData.Read(unit.id!.Value)!)
            {
                Content = new Stand(),
                SaveFile = async (_, name, _, make) =>
                {
                    saved = await make();
                    return name;
                }
            };
            Assert.False(vm.IncludeResolutions);
            Assert.Contains(vm.LeftOut, t => t.StartsWith("How each follow-up was closed", StringComparison.Ordinal));
            if (tick is { } on) vm.IncludeResolutions = on;
            Assert.Equal(tick is not true, vm.LeftOut.Any(t => t.StartsWith("How each follow-up was closed", StringComparison.Ordinal)));
            await vm.SaveCommand.ExecuteAsync(null);
            var files = Open(saved!);
            return (Encoding.UTF8.GetString(files["Follow-ups/Follow-ups.csv"]), Encoding.UTF8.GetString(files["index.html"]));
        }

        var without = await Make(null);
        Assert.Contains("2025-04-01", without.FollowUps);   // that it was closed, and when
        Assert.DoesNotContain("tube replaced", without.FollowUps);
        Assert.DoesNotContain("Resolution", without.FollowUps);
        Assert.Contains("How each follow-up was closed", without.Index);
        var with = await Make(true);
        Assert.Contains("tube replaced", with.FollowUps);
        Assert.DoesNotContain("How each follow-up was closed", with.Index);
    }

    [Fact]
    public async Task Only_chosen_attached_files_go_in_under_safe_names()
    {
        using var db = TestDatabase.Create();
        PastResultImportsTests.SignIn(1);
        var (site, unit) = db.AddSiteAndUnit("North <b>Clinic</b>");
        var evil = new UnitReport { Id = 1, Title = "../../evil\\<script>", FilePath = "Reports/1/a.exe;x/../b.p df", ReportType = "Other" };
        var twin = new UnitReport { Id = 2, Title = "../../evil\\<script>", FilePath = "Reports/1/c.PDF", ReportType = "Other" };
        var left = new UnitReport { Id = 3, Title = "Invoice", FilePath = "Reports/1/d.pdf", ReportType = "Other" };
        var gone = new UnitReport { Id = 4, Title = "Old survey", FilePath = "Reports/1/e.pdf", ReportType = "Annual survey" };
        var sources = new UnitHandoverSources(site, unit, [], [evil, twin, left, gone], [], [], [], "x");
        UnitReport[] chosen = [evil, twin, gone];
        var (zip, files) = await UnitHandover.BuildAsync(sources,
            UnitHandover.Plan(sources, chosen, new Stand(r => r == gone ? throw new IOException(@"C:\Users\someone\e.pdf is missing") : [1])), chosen, null, TestContext.Current.CancellationToken);
        var names = Open(zip).Keys.ToList();
        Assert.All(names, n => Assert.False(n.Contains("..", StringComparison.Ordinal) && n.Contains("../", StringComparison.Ordinal) || n.Contains('\\') || n.StartsWith('/')));
        Assert.Equal(2, names.Count(n => n.StartsWith("Attached reports/", StringComparison.Ordinal)));
        Assert.DoesNotContain(names, n => n.Contains("Invoice"));
        var index = Encoding.UTF8.GetString(Open(zip)["index.html"]);
        Assert.DoesNotContain("<script>", index);
        Assert.DoesNotContain("<b>Clinic", index);
        Assert.Contains("1 more attached report of the unit is not in this file", index);
        Assert.DoesNotContain("Invoice", index);
        Assert.Contains("Not included: The file could not be read.", index);
        Assert.DoesNotContain("someone", index);
        Assert.Single(files, f => f.Problem is not null);
        Assert.True(NothingLeft);
    }

    [Fact]
    public async Task The_temporary_folder_is_removed_when_the_person_cancels()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var report = new UnitReport { Id = 1, Title = "Survey", FilePath = "Reports/1/a.pdf" };
        var sources = new UnitHandoverSources(site, unit, [], [report], [], [], [], "x");
        using var cancel = new CancellationTokenSource();
        var entries = UnitHandover.Plan(sources, [report], new Stand(_ =>
        {
            Assert.False(NothingLeft);   // files are there while it works
            cancel.Cancel();
            return [1];
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UnitHandover.BuildAsync(sources, entries, [report], null, cancel.Token));
        Assert.True(NothingLeft);
    }

    [AvaloniaFact]
    public async Task Staff_only_and_attached_files_start_off()
    {
        using var db = TestDatabase.Create();
        PastResultImportsTests.SignIn(1);
        var (site, unit) = db.AddSiteAndUnit();
        var sources = new UnitHandoverSources(site, unit, [], [new UnitReport { Id = 1, Title = "Invoice", FilePath = "Reports/1/a.pdf" }], [], [], [], "x");
        byte[]? saved = null;
        var vm = new UnitHandoverViewModel(new DialogManager(), sources)
        {
            Content = new Stand(),
            SaveFile = async (_, name, _, make) =>
            {
                saved = await make();
                return name;
            }
        };
        Assert.False(Assert.Single(vm.AttachedReports).IsIncluded);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Contains("_Unit History.zip", vm.ResultText!);
        Assert.DoesNotContain(Open(saved!).Keys, n => n.Contains("Invoice"));

        foreach (var level in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            PastResultImportsTests.SignIn(2, level, "Other Person");
            Assert.ThrowsAny<Exception>(() => UnitHandoverData.Read(unit.id!.Value));
            saved = null;
            await vm.SaveCommand.ExecuteAsync(null);
            Assert.Contains("Only physicists and administrators", vm.Message!);
            Assert.Null(saved);
        }
    }
}
