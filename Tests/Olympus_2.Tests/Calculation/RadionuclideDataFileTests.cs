using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Calculation;

/// <summary>
/// How radionuclide-data.json is read (A14-22): the tolerant reader (names ignore case, comments and trailing commas, each
/// bad entry skipped and reported, unknown members reported), the block on nuclear medicine shielding when the file can't
/// be parsed at all, and what the file now changes compared with the reader before A14-22.
/// </summary>
public class RadionuclideDataFileTests
{
    /// <summary>A hand-edited file: a comment and a trailing comma, changing Tc-99m's half-life.</summary>
    internal const string Commented = """
        // edited by hand
        {
          "Nuclides": [
            { "Name": "Tc-99m", "HalfLifeHours": 7.0, },
          ]
        }
        """;

    internal static void WithFile(string text, Action check)
    {
        try
        {
            File.WriteAllText(RadionuclideDataService.FilePath, text);
            RadionuclideDataService.Reload();
            check();
        }
        finally
        {
            File.Delete(RadionuclideDataService.FilePath);
            RadionuclideDataService.Reload();
        }
    }

    private static NmBarrierInputs NmInputs(string nuclide = "Tc-99m") =>
        new([new NmSourceInput("Uptake 1", nuclide, 370, 20, 0, 1, false, null, false, 2)], "Lead", 1, 0.1);

    [Fact]
    public void A_file_with_a_comment_and_a_trailing_comma_is_ignored_by_the_old_reader_and_applied_by_the_new_one()
    {
        Assert.Null(RadionuclideDataService.LegacyRead(Commented));

        WithFile(Commented, () =>
        {
            var tc = RadionuclideDataService.Get("Tc-99m")!;
            Assert.Equal(7.0, tc.HalfLifeHours);
            Assert.True(tc.HasUserEnteredValues);
            var status = RadionuclideDataService.FileStatus;
            Assert.False(status.Blocked);
            Assert.Equal(1, status.AppliedEntries);
            var change = Assert.Single(status.Changes);
            Assert.Equal("Tc-99m (HalfLifeHours)", change.Text);
            Assert.Contains(RadionuclideDataService.FileName, RadionuclideDataService.Notice);
            Assert.Contains("1 entry now apply", RadionuclideDataService.Notice);
            Assert.Contains("user-entered", RadionuclideDataService.Notice);
            Assert.True(NmShieldingCalculator.Calculate(NmInputs()).Ok);
        });
    }

    [Fact]
    public void Names_ignore_case()
    {
        const string text = """{ "nuclides": [ { "name": "tc-99m", "halflifehours": 7.0, "fits": { "Wood": { "alpha": 0.01, "beta": -0.005, "gamma": 1 } } } ] }""";
        Assert.Empty(RadionuclideDataService.LegacyRead(text)!.Nuclides);   // the old reader matched names exactly

        WithFile(text, () =>
        {
            var tc = RadionuclideDataService.Get("Tc-99m")!;
            Assert.Equal(7.0, tc.HalfLifeHours);
            Assert.Equal("radionuclide-data.json (user-entered)", tc.DataSource("Wood"));
            Assert.Equal(new[] { "HalfLifeHours", "Fits.Wood" }, RadionuclideDataService.FileStatus.Changes.Single().Fields);
        });
    }

    [Fact]
    public void A_bad_entry_is_skipped_and_reported_and_the_rest_are_kept()
    {
        const string text = """
            {
              "Nuclides": [
                { "Name": "Tc-99m", "HalfLifeHours": -1 },
                { "Name": "I-131", "ExposureRateConstant": "high" },
                { "Name": "F-18", "Lead": { "Hvl": 4, "Qvl": 3, "Tvl": 12, "Cvl": 25, "Mvl": 38 } },
                { "Name": "Cs-137", "ExposureRateConstant": 3.5, "Checked": "2026-11-01" },
                { "Name": "Cs-137", "ExposureRateConstant": 9 },
                { "HalfLifeHours": 3 },
                { "Name": "Xx-1", "ExposureRateConstant": 1 }
              ],
              "Version": 2
            }
            """;
        WithFile(text, () =>
        {
            var status = RadionuclideDataService.FileStatus;
            Assert.False(status.Blocked);
            Assert.Equal(1, status.AppliedEntries);
            Assert.Equal(6.015, RadionuclideDataService.Get("Tc-99m")!.HalfLifeHours);
            Assert.Equal(3.5, RadionuclideDataService.Get("Cs-137")!.ExposureRateConstant);
            Assert.Null(RadionuclideDataService.Get("Xx-1"));
            var problems = string.Join("\n", status.Problems);
            Assert.Contains("Nuclides[0] (Tc-99m): HalfLifeHours must be a positive number.", problems);
            Assert.Contains("Nuclides[1] (I-131) could not be read", problems);
            Assert.Contains("Nuclides[2] (F-18): Lead: Hvl, Qvl, Tvl, Cvl and Mvl must all be given, positive and increasing.", problems);
            Assert.Contains("Nuclides[3] (Cs-137): unknown member 'Checked' was ignored.", problems);
            Assert.Contains("Nuclides[4] (Cs-137): Cs-137 is listed more than once", problems);
            Assert.Contains("Nuclides[5] has no Name", problems);
            Assert.Contains("Nuclides[6] (Xx-1): Xx-1 is not a built-in nuclide, so it needs HalfLifeHours.", problems);
            Assert.Contains("Unknown member 'Version' was ignored.", problems);
            Assert.Contains("more (see the log)", RadionuclideDataService.Notice);
            Assert.Contains("1 entry apply", RadionuclideDataService.StatusText);
        });
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "Nuclides": { "Name": "Tc-99m" } }""")]
    [InlineData("[]")]
    public void A_file_that_cannot_be_parsed_blocks_nuclear_medicine_shielding_until_it_is_fixed_or_removed(string text)
    {
        WithFile(text, () =>
        {
            Assert.True(RadionuclideDataService.FileStatus.Blocked);
            Assert.Equal(RadionuclideTable.Entries.Count, RadionuclideDataService.All.Count);   // everything else uses the built-ins
            var blocked = RadionuclideDataService.BlockedMessage!;
            Assert.Contains("Fix or remove the file, then press Reload in Settings › About", blocked);
            var r = NmShieldingCalculator.Calculate(NmInputs());
            Assert.False(r.Ok);
            Assert.Equal(blocked, r.Problem);
            Assert.StartsWith(blocked, RadionuclideDataService.Notice);
            Assert.Contains("blocked", RadionuclideDataService.StatusText);

            var nm = new ShieldingDesign { Name = "PET", CalculationMethod = ShieldingOptions.MethodNuclearMedicine };
            var data = new ShieldingReportData(new Sites(), new Units(), nm, null, null);
            Assert.Equal(blocked, Assert.Throws<InvalidOperationException>(() => ShieldingReportService.GeneratePdf(data)).Message);
        });

        RadionuclideDataService.Reload();
        Assert.Null(RadionuclideDataService.BlockedMessage);   // removed: unblocked
        Assert.True(NmShieldingCalculator.Calculate(NmInputs()).Ok);
    }

    [Fact]
    public void A_report_names_the_values_the_file_now_gives_for_its_nuclides()
    {
        WithFile(Commented, () =>
        {
            var note = RadionuclideDataService.AppliedNoteFor(["Uptake", "tc-99m"])!;
            var date = File.GetLastWriteTime(RadionuclideDataService.FilePath).ToString("d", System.Globalization.CultureInfo.CurrentCulture);
            Assert.Equal($"Radionuclide data file applied from {date}; values from it: Tc-99m (HalfLifeHours)", note);
            Assert.Null(RadionuclideDataService.AppliedNoteFor(["F-18"]));

            var plan = new FloorplanModel();
            plan.Sources.Add(new FloorplanSource { Kind = FloorplanSourceKinds.NmSourceLocation, Nuclide = "Tc-99m" });
            var nm = new ShieldingDesign { CalculationMethod = ShieldingOptions.MethodNuclearMedicine };
            Assert.Equal(note, ShieldingReportService.RadionuclideDataNote(new ShieldingReportData(new Sites(), new Units(), nm, plan, null)));
            Assert.Null(ShieldingReportService.RadionuclideDataNote(new ShieldingReportData(new Sites(), new Units(), new ShieldingDesign(), plan, null)));
        });
    }

    [Fact]
    public void The_template_and_a_file_the_old_reader_read_change_nothing()
    {
        File.Delete(RadionuclideDataService.FilePath);
        RadionuclideDataService.Reload();   // writes the template
        Assert.False(RadionuclideDataService.FileStatus.Exists);
        RadionuclideDataService.Reload();   // reads it
        Assert.True(RadionuclideDataService.FileStatus.Exists);
        Assert.Empty(RadionuclideDataService.FileStatus.Changes);
        Assert.Empty(RadionuclideDataService.FileStatus.Problems);
        Assert.Null(RadionuclideDataService.Notice);

        WithFile("""{ "Nuclides": [ { "Name": "Tc-99m", "HalfLifeHours": 7.0 } ] }""", () =>
        {
            Assert.Equal(7.0, RadionuclideDataService.Get("Tc-99m")!.HalfLifeHours);
            Assert.Empty(RadionuclideDataService.FileStatus.Changes);
            Assert.Null(RadionuclideDataService.Notice);
            Assert.Null(RadionuclideDataService.AppliedNoteFor(["Tc-99m"]));
        });
    }

    [Fact]
    public void Legacy_and_new_readers_compared_for_an_installation_copy()
    {
        // Before-merge comparison (A14-22, rule 14): OLYMPUS_RADIONUCLIDE_DATA_COPY names a read-only copy of an
        // installation's radionuclide-data.json; never the live data folder.
        var path = Environment.GetEnvironmentVariable("OLYMPUS_RADIONUCLIDE_DATA_COPY");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(path), "OLYMPUS_RADIONUCLIDE_DATA_COPY is not set");
        var text = File.ReadAllText(path!);
        var legacy = RadionuclideDataService.LegacyRead(text);
        var read = RadionuclideDataService.Read(text);
        var empty = new RadionuclideDataFile();
        var changes = read.BlockReason is null
            ? RadionuclideDataService.Compare(RadionuclideDataService.Build(empty), RadionuclideDataService.Build(legacy ?? empty),
                RadionuclideDataService.Build(read.File))
            : [];
        TestContext.Current.SendDiagnosticMessage(
            $"old reader: {(legacy is null ? "ignores the file" : $"reads {legacy.Nuclides.Count} entries")}; " +
            $"new reader: {(read.BlockReason is { } b ? $"blocked ({b})" : $"{read.AppliedEntries} entries apply, {read.Problems.Count} problems")}; " +
            $"changes: {(changes.Count == 0 ? "none" : string.Join("; ", changes.Select(c => c.Text)))}");
    }
}

/// <summary>The lead-equivalent review list's "Radionuclide data file now read" section (A14-22).</summary>
public class RadionuclideDataReviewTests
{
    [AvaloniaFact]
    public void Approved_nm_designs_and_complete_or_signed_check_source_verifications_using_an_affected_nuclide_are_listed()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            int Design(string status, string nuclide)
            {
                var plan = new FloorplanModel();
                plan.Sources.Add(new FloorplanSource { Kind = FloorplanSourceKinds.NmSourceLocation, Nuclide = nuclide, Label = "Uptake 1" });
                return ShieldingManager.AddDesign(new ShieldingDesign
                {
                    UnitID = unit.id, Name = $"NM {status} {nuclide}", Status = status, DesignType = ShieldingOptions.DesignTypes[0],
                    CalculationMethod = ShieldingOptions.MethodNuclearMedicine, FloorplanData = plan.ToJson()
                });
            }

            int Verification(int designId, string status, string nuclide)
            {
                var v = new ShieldingVerification
                {
                    DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7), Method = VerificationMethods.CheckSource,
                    SourceNuclide = nuclide, Status = status
                };
                ShieldingVerificationManager.Save(v);
                return v.Id!.Value;
            }

            var approved = Design("Approved", "Tc-99m");
            Design("Draft", "Tc-99m");                                         // not approved: not listed
            var other = Design("Approved", "F-18");                            // not affected: not listed
            var complete = Verification(other, VerificationStatuses.Complete, "Tc-99m");
            Verification(other, VerificationStatuses.Draft, "Tc-99m");         // a draft is not listed
            Verification(other, VerificationStatuses.Complete, "Cs-137");      // not affected

            RadionuclideDataFileTests.WithFile(RadionuclideDataFileTests.Commented, () =>
            {
                var entries = RadionuclideDataReview.Scan();
                Assert.Equal(new (int, int?)[] { (approved, null), (other, complete) }, entries.Select(e => (e.DesignId, e.VerificationId)));
                Assert.Equal("Tc-99m (HalfLifeHours)", entries[0].Changes.Single().Text);
                Assert.Equal(VerificationStatuses.Complete, ShieldingVerificationManager.Get(complete)!.Status);   // not re-evaluated or saved

                var dialog = new ShieldingLeadEquivalentReviewViewModel(new DialogManager());
                Assert.True(dialog.HasRadionuclideData);
                Assert.False(dialog.ShowEmpty);
                Assert.Equal("Design · NM Approved Tc-99m (Approved)", dialog.RadionuclideData[0].Title);
                Assert.Contains($"#{complete}, Complete", dialog.RadionuclideData[1].Title);
                Assert.Equal("Tc-99m (HalfLifeHours)", dialog.RadionuclideData[1].ChangesText);
                Assert.Equal(2, new ShieldingViewModel().LeadEquivalentReviewCount);
            });

            Assert.Empty(RadionuclideDataReview.Scan());   // file removed: nothing changes, nothing listed
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_nm_screens_and_settings_show_the_notice()
    {
        RadionuclideDataFileTests.WithFile("{ not json", () =>
        {
            var settings = new SettingsViewModel();
            Assert.True(settings.HasRadionuclideDataNotice);
            Assert.Equal(RadionuclideDataService.Notice, settings.RadionuclideDataNotice);
            Assert.Equal(RadionuclideDataService.FilePath, settings.RadionuclideDataFile);
        });
        Assert.False(new SettingsViewModel().HasRadionuclideDataNotice);
    }
}
