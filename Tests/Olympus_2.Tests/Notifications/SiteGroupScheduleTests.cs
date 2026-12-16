using System;
using System.IO;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.Notifications;

/// <summary>A scheduled report of a site group (Q31, Q80): the sites that are in the group at each run, and never every site instead.</summary>
public sealed class SiteGroupScheduleTests : IDisposable
{
    private readonly GroupSeed _s = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("group-schedule").FullName;

    public void Dispose()
    {
        _s.Dispose();
        Directory.Delete(_folder, true);
    }

    private static ExportSchedule Of(int group, ExportSource source = ExportSource.SiteAnnualSummary) =>
        new() { Source = source, GroupKey = GroupSeed.KeyOf(group), SiteName = "East Region", Recipients = ["pat@example.test"] };

    private static string Text(ExportFile file) => string.Join("\n", PdfText.PageTexts(file.Data));

    [AvaloniaFact]
    public void The_summary_covers_the_sites_of_the_group_at_the_time_of_the_run()
    {
        var schedule = Of(_s.EastRegion);
        Assert.Null(ExportSchedules.Problem(schedule, 0));
        var file = ExportSchedules.MakeFile(schedule, DateTime.Now);
        Assert.Equal("Site group summary of East Region", file.Title);
        Assert.Contains("East Clinic", Text(file));
        Assert.DoesNotContain("West Clinic", Text(file));

        HealthSystems.Assign([_s.Loose], _s.EastRegion);
        Assert.Contains("Loose Clinic", Text(ExportSchedules.MakeFile(schedule, DateTime.Now)));
    }

    [AvaloniaFact]
    public void A_group_that_is_gone_sends_nothing()
    {
        var schedules = new[] { Of(_s.EastRegion), Of(_s.EastRegion, ExportSource.QcWeeklyDigest) };
        HealthSystems.Delete(_s.EastRegion);
        foreach (var schedule in schedules)
            Assert.Contains("no longer exists", Assert.Throws<ArgumentException>(() => ExportSchedules.MakeFile(schedule, DateTime.Now)).Message);
    }

    [AvaloniaTheory]
    [InlineData(ExportSource.QcWeeklyDigest)]
    [InlineData(ExportSource.SiteAnnualSummary)]
    public void A_report_of_a_site_that_is_gone_stays_of_that_site_when_it_is_saved(ExportSource source)
    {
        var store = new ExportScheduleStore(() => Path.Combine(_folder, ExportScheduleStore.FileName));
        var user = GlobalConfig.currentUser!.UserId!.Value;
        var schedule = new ExportSchedule { Source = source, SiteId = 987654, SiteName = "Closed Clinic", Recipients = ["pat@example.test"] };
        var dialog = new ScheduleExportViewModel(new DialogManager(), schedule, false, store: store, userId: () => user, practiceAddresses: () => ["pat@example.test"]);
        Assert.Equal("Closed Clinic (no longer here)", dialog.Site.Label);
        Assert.Contains("of Closed Clinic", dialog.WhatIsSent);
        dialog.SaveCommand.Execute(null);
        var saved = Assert.Single(store.Load(user).Schedules);
        Assert.Equal((987654, "Closed Clinic"), (saved.SiteId!.Value, saved.SiteName));
        Assert.Contains("no longer exists", Assert.Throws<ArgumentException>(() => ExportSchedules.MakeFile(saved, DateTime.Now)).Message);
    }

    [AvaloniaFact]
    public void A_report_of_a_group_that_is_gone_stays_of_that_group_when_it_is_saved()
    {
        var store = new ExportScheduleStore(() => Path.Combine(_folder, ExportScheduleStore.FileName));
        var user = GlobalConfig.currentUser!.UserId!.Value;
        var schedule = Of(_s.EastRegion, ExportSource.QcWeeklyDigest);
        HealthSystems.Delete(_s.EastRegion);
        var dialog = new ScheduleExportViewModel(new DialogManager(), schedule, false, store: store, userId: () => user, practiceAddresses: () => ["pat@example.test"]) { ConfirmOutside = true };
        dialog.SaveCommand.Execute(null);
        var saved = Assert.Single(store.Load(user).Schedules);
        Assert.Equal((schedule.GroupKey, "East Region"), (saved.GroupKey, saved.SiteName));
        Assert.Contains("no longer exists", Assert.Throws<ArgumentException>(() => ExportSchedules.MakeFile(saved, DateTime.Now)).Message);
    }

    [AvaloniaFact]
    public void The_dialog_saves_the_group_and_asks_before_it_goes_to_a_site_contact()
    {
        var store = new ExportScheduleStore(() => Path.Combine(_folder, ExportScheduleStore.FileName));
        var user = GlobalConfig.currentUser!.UserId!.Value;
        var dialog = new ScheduleExportViewModel(new DialogManager(), Of(_s.EastRegion), true, store: store, userId: () => user, practiceAddresses: () => ["pat@example.test"]);
        Assert.Contains("of East Region", dialog.WhatIsSent);
        dialog.SaveCommand.Execute(null);
        Assert.Contains("Tick the box", dialog.ValidationMessage);
        dialog.ConfirmOutside = true;
        dialog.SaveCommand.Execute(null);
        var saved = Assert.Single(store.Load(user).Schedules);
        Assert.Equal((GroupSeed.KeyOf(_s.EastRegion), (int?)null), (saved.GroupKey, saved.SiteId));
    }
}
