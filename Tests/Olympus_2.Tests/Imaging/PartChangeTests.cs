using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Imaging;

/// <summary>Q13: new software, a new detector or a new X-ray tube is spotted from the unit's saved images.</summary>
public class PartChangeTests
{
    private static readonly Units Unit = new() { id = 1, SoftwareVersion = "VA50A", DetectorSerial = "D-100" };

    private static SeriesParts Series(int id, string? software = null, string? detector = null, string? tube = null, string? checkedFields = null, string? device = null) =>
        new(id, new DateTime(2026, 12, id), new DateTime(2026, 12, id, 12, 0, 0), device, null, software, detector, tube, checkedFields);

    private static IReadOnlyList<PartChange> Find(Units unit, params SeriesParts[] series) => PartChanges.Find(unit, series, _ => null);

    [Fact]
    public void The_newest_images_decide_and_the_same_value_written_differently_is_not_a_change()
    {
        Assert.Empty(Find(Unit, Series(1, "syngo CT VA50A", "D 100")));
        Assert.Empty(Find(Unit, Series(1, "VA40A"), Series(2, "syngo CT VA50A")));   // only the newest counts
        var change = Assert.Single(Find(Unit, Series(1, "syngo CT VA50A"), Series(2, "syngo CT VA60A")));
        Assert.True(change.IsChange);
        Assert.Equal("Software version: VA50A before, syngo CT VA60A on the images of 2026-12-02.", change.Text);
    }

    [Fact]
    public void A_field_the_unit_never_had_is_only_filled_in_unless_older_images_say_otherwise()
    {
        Assert.False(Assert.Single(Find(Unit, Series(1, tube: "T1"))).IsChange);
        var change = Assert.Single(Find(Unit, Series(1, tube: "T1"), Series(2, tube: "T2")));
        Assert.Equal(("T1", "T2", true), (change.Before, change.Seen, change.IsChange));
    }

    [Fact]
    public void It_stays_quiet_when_checked_typed_later_or_from_another_device()
    {
        Assert.Empty(Find(Unit, Series(2, "VA60A", checkedFields: "SoftwareVersion")));
        Assert.Empty(PartChanges.Find(Unit, new[] { Series(2, "VA60A") }, _ => new DateTime(2026, 12, 3)));
        Assert.Empty(Find(new Units { id = 1, SerialNumber = "12345", SoftwareVersion = "VA50A" }, Series(2, "VA60A", device: "99999")));
    }

    [Theory]
    [InlineData("0019,10B2", "0019,10B2")]
    [InlineData("(0019, 10b2)", "0019,10B2")]
    [InlineData("001910B2", "0019,10B2")]
    [InlineData("tube", null)]
    [InlineData("0019", null)]
    [InlineData("0019,10xx", null)]
    public void A_field_is_typed_in_any_common_form(string typed, string? stored) => Assert.Equal(stored, DevicePartTags.Normalise(typed));

    private static DicomDataset WithParts(DicomDataset ds, string software, string tube)
    {
        ds.AddOrUpdate(DicomTag.SoftwareVersions, "syngo CT", software);
        ds.AddOrUpdate(DicomTag.DetectorID, "DET-7");
        ds.Add(new DicomLongString(new DicomTag(0x0019, 0x1010, DicomDictionary.Default.GetPrivateCreator("ACME CT")), tube));
        return ds;
    }

    private static async Task<int> Save(int unitId, string software, string tube)
    {
        using var folder = new TempFolder();
        SeriesSaverTests.WriteSeries(folder.Path, 1, ds => WithParts(ds, software, tube));
        var series = await SeriesSaverTests.Scan(folder.Path);
        return (await SeriesSaver.SaveAsync(SeriesSaverTests.Request(series, unitId), null, TestContext.Current.CancellationToken)).SeriesId;
    }

    [AvaloniaFact]
    public async Task Saving_a_series_shows_the_change_and_the_buttons_update_the_unit_and_plan_the_test()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            CalendarTaskRepository.EnsureTables();
            unit.SerialNumber = "SYN-DEVICE";   // what the synthetic images name
            unit.SoftwareVersion = "VA50A";
            unit.TubeSerial = "T-OLD";
            EquipmentManager.EditUnit(unit);
            DevicePartTags.Save("Olympus Synthetic", null, "0019,1010");
            await Save(unit.id!.Value, "VA60A", "T-NEW");

            var notice = new PartChangeViewModel();
            var window = new Avalonia.Controls.Window { Width = 900, Height = 400, Content = new PartChangeCard { DataContext = notice } };
            window.Show();
            await notice.LoadAsync(EquipmentManager.GetUnit(unit.id!.Value));
            Dispatcher.UIThread.RunJobs();
            string[] Shown() => window.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToArray();
            Assert.Contains("The images show a change on this unit", Shown());
            Assert.Contains(Shown(), t => t.Contains("X-ray tube serial: T-OLD before, T-NEW on the images of 2026-11-07."));
            Assert.Contains(Shown(), t => t.Contains("Detector serial: DET-7"));

            notice.UpdateUnitCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var saved = EquipmentManager.GetUnit(unit.id!.Value)!;
            Assert.Equal(("syngo CT; VA60A", "DET-7", "T-NEW"), (saved.SoftwareVersion, saved.DetectorSerial, saved.TubeSerial));
            Assert.Contains("Unit updated. Is a post-service test due?", Shown());

            notice.TestDate = DateTime.Today.AddDays(3);
            notice.PlanTestCommand.Execute(null);
            Assert.StartsWith("Post-service test planned for", notice.Message);
            var description = Db.Query("SELECT Description FROM CalendarTasks WHERE UnitID = $u", r => r.Str(0), ("$u", unit.id)).Single();
            Assert.Contains("T-OLD before, T-NEW", description);

            await notice.LoadAsync(saved);
            Assert.False(notice.HasChanges);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Not_a_change_is_remembered_until_newer_images_say_something_else()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            unit.SerialNumber = "SYN-DEVICE";   // what the synthetic images name
            unit.SoftwareVersion = "VA50A";
            unit.DetectorSerial = "DET-7";
            EquipmentManager.EditUnit(unit);
            await Save(unit.id!.Value, "VA60A", "x");
            var notice = new PartChangeViewModel();
            await notice.LoadAsync(unit);
            Assert.True(notice.HasChanges);
            notice.DismissCommand.Execute(null);
            Assert.False(notice.IsShown);
            await notice.LoadAsync(unit);
            Assert.False(notice.HasChanges);
            Assert.Equal("VA50A", EquipmentManager.GetUnit(unit.id!.Value)!.SoftwareVersion);

            await Save(unit.id!.Value, "VA70A", "x");
            await notice.LoadAsync(unit);
            Assert.Contains("VA70A", notice.Lines);
        }
    }

    [Fact]
    public void Only_an_administrator_sets_the_fields_and_a_wrong_field_is_refused()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        SignInAsAdmin(db);
        Assert.Throws<ArgumentException>(() => DevicePartTags.Save("Siemens", "detector", null));
        DevicePartTags.Save("Siemens", null, "(0019,1010)");
        Assert.Equal("0019,1010", DevicePartTags.For("SIEMENS Healthineers", DevicePartTags.Load()).Tube);
        GlobalConfig.currentUser = AddAccount("phys", AccessLevels.Physicist);
        try { Assert.Throws<UnauthorizedAccessException>(() => DevicePartTags.Save("Siemens", null, null)); }
        finally { SignInAsAdmin(); }
    }
}
