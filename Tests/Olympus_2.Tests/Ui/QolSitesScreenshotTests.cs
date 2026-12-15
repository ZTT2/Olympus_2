using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Help;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>Pictures of the QoL site tools (Q24, Q26, Q27, Q31, Q70, Q72, Q73, Q75) for the visual review: OLYMPUS_UI_SHOTS is the output folder.</summary>
public sealed class QolSitesScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    private static void Shoot(Control control, string folder, string name, string theme, double width = 1000, double height = 760)
    {
        var window = new Window { Width = width, Height = height, Content = control };
        window.Show();
        Settle();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
        window.Content = null;
        window.Close();
    }

    private static void Session(int unit, int daysAgo, bool signed, string result = "Pass") => Db.Execute("""
        INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate, SignedBy, SignedCredentials, Physicist)
        VALUES ($u, 'CT', $d, 'Complete', $r, $signed, $by, $cred, 'A. Example')
        """, ("$u", unit), ("$d", DateTime.Today.AddDays(-daysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$r", result),
        ("$signed", signed ? DateTime.Today.AddDays(-daysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null), ("$by", signed ? "A. Example" : null), ("$cred", signed ? "DABR" : null));

    private static Units Add(int site, string serial, string modality, string make, string model, string room, int? testedDaysAgo)
    {
        Assert.True(EquipmentManager.AddUnit(new Units { SiteID = site, Modality = modality, Make = make, Model = model, SerialNumber = serial, Room = room }));
        var unit = EquipmentManager.GetUnits().Single(u => u.SerialNumber == serial);
        if (testedDaysAgo is { } days)
            Db.Execute("UPDATE Units SET LastTested = $d WHERE ID = $id", ("$d", DateTime.Today.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$id", unit.id));
        return unit;
    }

    [AvaloniaFact]
    public void Screenshots_of_the_site_tools()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("QolSites")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        var temp = Directory.CreateTempSubdirectory("olympus-shots");
        try
        {
            var (north, ysio) = db.AddSiteAndUnit("North Clinic", "SN-1001");
            var (copy, _) = db.AddSiteAndUnit("North Clinic Imaging", "SN-2001");
            var (south, southUnit) = db.AddSiteAndUnit("South Hospital", "SN-3001");
            int n = north.SiteID!.Value, s = south.SiteID!.Value;
            var ct = Add(n, "SN-1002", Modalities.CT, "GE", "Revolution", "2", 20);
            var mammo = Add(n, "SN-1003", Modalities.MammoRoom, "Hologic", "Selenia Dimensions", "3", 900);
            Session(ysio.id!.Value, 0, signed: true);
            Session(ct.id!.Value, 0, signed: true);
            Session(mammo.id!.Value, 400, signed: true, "Fail");
            Session(mammo.id!.Value, 0, signed: false);
            Db.Execute("UPDATE Units SET LastTested = $d WHERE ID = $id", ("$d", DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$id", southUnit.id));
            foreach (var site in new[] { n, s })
                Db.Execute("INSERT INTO SiteContacts (SiteID, Name, Role, Phone, Email, IsPrimary) VALUES ($s, 'J. Rivera', 'Radiology manager', '555-0100', 'j.rivera@site-a.test', 1)", ("$s", site));
            SiteUnitTags.Save(SiteUnitTags.SiteEntity, n, [new TagDefinition("Rural", "Ok"), new TagDefinition("After hours", "Warn")]);
            SiteUnitTags.Save(SiteUnitTags.UnitEntity, ct.id!.Value, [new TagDefinition("Mobile", "Info")]);
            var system = HealthSystems.Save(null, "Lakeside Health", "Annual meeting in March", [n, s]);

            // Two pairs of units that were entered twice: one to merge, one merged already (the Undo Merge list).
            var ctAgain = Add(n, "SN 1002", Modalities.CT, "GE", "Revolution", "2", 200);
            Session(ctAgain.id!.Value, 200, signed: true);
            var (c, cAgain) = (Add(n, "SN-1006", Modalities.FluoroCArm, "Ziehm", "Vision", "OR 1", 90), Add(n, "SN-01006", Modalities.FluoroCArm, "Ziehm", "Vision", "OR 1", 300));
            RecordMerges.Merge(MergeKind.Unit, c.id!.Value, cAgain.id!.Value, new Dictionary<string, MergeTake>());

            // What an offboarded contact leaves behind: notices with open messages, a follow-up and export schedules.
            Db.Execute("UPDATE SiteContacts SET Receives = 'Reports; Messages' WHERE SiteID = $s", ("$s", n));
            Conversations.StartAndSend(n, "Door of room 2", "Message", null, null, "Who repairs it?", null, null, DateTime.Now);
            Conversations.StartAndSend(n, "Next visit", "Message", null, null, "Is Tuesday possible?", null, null, DateTime.Now);
            Db.Execute("INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, Responsible, OpenedDate) SELECT MAX(ID), 'noise', 'Noise', 'Major', 'J. Rivera', $d FROM TestSessions WHERE UnitID = $u",
                ("$d", DateTime.Today.AddDays(-9).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$u", ct.id));
            var schedules = new ExportScheduleStore(() => Path.Combine(temp.FullName, "exports.json"));
            schedules.Save(admin.UserId!.Value, new ExportScheduleState
            {
                Schedules =
                [
                    new ExportSchedule { Source = ExportSource.Units, ListName = "Units", Recipients = ["j.rivera@site-a.test"] },
                    new ExportSchedule { Source = ExportSource.SiteAnnualSummary, SiteId = n, SiteName = "North Clinic", Frequency = ExportFrequency.MonthlyOnDate, MonthDay = 5, Recipients = ["j.rivera@site-a.test"] }
                ]
            });

            ClientAccess.SetSites(UserManager.AddUser(new User { Username = "rae", FirstName = "Rae", LastName = "Okafor", AccessLevel = AccessLevels.Client }, "test-pass"), [n]);

            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                var merge = new MergeRecordsViewModel(new DialogManager(), MergeKind.Site, n, "North Clinic", DuplicateRecords.Sites(north, EquipmentManager.GetSites()));
                merge.Other = merge.Candidates.Single(c => c.Id == copy.SiteID);
                Shoot(new MergeRecordsView { DataContext = merge }, folder, "Sites-merge", theme, 1100, 900);
                merge.MergeCommand.Execute(null);
                Shoot(new MergeRecordsView { DataContext = merge }, folder, "Sites-merge-confirm", theme, 1100, 900);
                var names = new Dictionary<int, string> { [n] = "North Clinic", [s] = "South Hospital" };
                MergeRecordsViewModel OfUnit(Units unit) => new(new DialogManager(), MergeKind.Unit, unit.id!.Value, Units.LabelWithSerial(unit), DuplicateRecords.Units(unit, EquipmentManager.GetUnits(), names));
                var unitMerge = OfUnit(ct);
                unitMerge.Other = unitMerge.Candidates.Single(x => x.Id == ctAgain.id);
                Shoot(new MergeRecordsView { DataContext = unitMerge }, folder, "Sites-merge-unit", theme, 1100, 900);
                Shoot(new MergeRecordsView { DataContext = OfUnit(c) }, folder, "Sites-merge-undo", theme, 1100, 900);
                Shoot(new ArchiveSiteView { DataContext = new ArchiveSiteViewModel(new DialogManager(), SiteArchive.Preview(n, DateTime.Today)) }, folder, "Sites-archive", theme);
                Shoot(new ReplaceContactView { DataContext = new ReplaceContactViewModel(new DialogManager(), new ContactPerson("J. Rivera", "j.rivera@site-a.test", "555-0100"), admin, schedules) }, folder, "Sites-replace-contact", theme, 1000, 900);
                var followUps = new FollowUpsViewModel();
                Shoot(new FollowUpsView { DataContext = followUps }, folder, "Sites-follow-ups", theme, 1400, 760);
                followUps.Filters.Chip(TagFilter.Key)!.Value = "Rural";
                Shoot(new FollowUpsView { DataContext = followUps }, folder, "Sites-follow-ups-tag", theme, 1400, 760);
                Shoot(new EditTagsView { DataContext = new EditTagsViewModel(new DialogManager(), SiteUnitTags.UnitEntity, ct.id!.Value, "GE Revolution", ["Rural", "After hours"]) }, folder, "Sites-tags", theme);
                Shoot(new HealthSystemEditorView { DataContext = new HealthSystemEditorViewModel(new DialogManager(), HealthSystems.Get(system)) }, folder, "Sites-health-system-editor", theme);
                var units = EquipmentManager.GetUnits().Where(u => u.SiteID == n).ToList();
                Shoot(new SurveyLabelsView { DataContext = new SurveyLabelsViewModel(new DialogManager(), "North Clinic", SurveyLabels.Read(units), DateTime.Today, new LabelStockStore(() => Path.Combine(temp.FullName, "stock.json"))) },
                    folder, "Sites-survey-labels", theme);

                var inventory = new UnitInventoryViewModel(new DialogManager(), north, DateTime.Today, _ => { }, new UnitInventoryStore(() => Path.Combine(temp.FullName, theme + "-inventory.json")));
                inventory.Rows[0].IsHere = true;
                inventory.Rows[1].IsMoved = true;
                inventory.Rows[1].Room = "12";
                inventory.StartAddingCommand.Execute(null);
                (inventory.NewSerial, inventory.NewModality, inventory.NewMake, inventory.NewModel) = ("SN-1009", Modalities.CT, "Canon", "Aquilion");
                inventory.AddFoundCommand.Execute(null);
                Shoot(new UnitInventoryView { DataContext = inventory }, folder, "Sites-unit-inventory", theme, 1000, 900);
                inventory.StartAddingCommand.Execute(null);
                Shoot(new UnitInventoryView { DataContext = inventory }, folder, "Sites-unit-inventory-add", theme, 1000, 1100);

                var news = new WhatsNewViewModel(new DialogManager(), WhatsNew.For(admin, new Version(2, 91, 0), new Version(2, 93, 0)), new Version(2, 93, 0), true, _ => { });
                Shoot(new WhatsNewView { DataContext = news }, folder, "Sites-whats-new", theme);

                var page = new HealthSystemsViewModel();
                Shoot(new HealthSystemsView { DataContext = page }, folder, "Sites-health-systems", theme, 1400, 860);
                var workspace = new SiteWorkspaceViewModel();
                workspace.Show(n, null);
                Shoot(new SiteWorkspaceView { DataContext = workspace }, folder, "Sites-workspace-tags", theme, 1500, 900);
                var register = new EquipmentManagerViewModel();
                foreach (var column in register.Register!.Columns.Where(c => c.Key is "Tags" or "HealthSystem")) column.IsVisible = true;
                Shoot(new EquipmentManagerView { DataContext = register }, folder, "Sites-register", theme, 1500, 900);
                var visit = new SiteSurveyViewModel(new DialogManager(), north, chooseUnits: true);
                Shoot(new SiteSurveyView { DataContext = visit }, folder, "Sites-visit-start", theme, 1400, 900);
                visit.FinishCommand.Execute(null);
                Shoot(new SiteSurveyView { DataContext = visit }, folder, "Sites-visit-finish", theme, 1400, 900);
            }

            var labels = SurveyLabels.Read(EquipmentManager.GetUnits().Where(u => u.SiteID == n).ToList()).Where(u => u.Label is not null).Select(u => u.Label!).ToList();
            foreach (var key in new[] { "5163", "5160", "Dymo30252", "DK1209" })
            {
                var sheet = PdfDrawingImporter.RenderPage(LabelSheetService.GenerateSurveyPdf(labels, LabelStock.Find(key)), 0);
                using var bitmap = DicomViewerViewModel.ToBitmap(sheet.Width, sheet.Height, sheet.Bgra);
                bitmap.Save(Path.Combine(folder, $"Sites-label-{key}.png"), new PngBitmapEncoderOptions());
            }

            SiteArchive.Archive(n, "The contract ended", DateTime.Now);
            var archived = new SiteWorkspaceViewModel { StatusFilter = SiteWorkspaceViewModel.StatusArchived };
            Settle();
            archived.Show(n, null);
            Shoot(new SiteWorkspaceView { DataContext = archived }, folder, "Sites-archived-record", "Dark", 1500, 900);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            temp.Delete(recursive: true);
        }
    }
}
