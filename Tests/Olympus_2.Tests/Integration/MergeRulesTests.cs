using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Which merges the app refuses before anything is changed (Q72, D361), and the lists of sites that a Save must not shorten: a client
/// account's and a shared document's sites that are archived or merged.
/// </summary>
public sealed class MergeRulesTests : IDisposable
{
    private static readonly Dictionary<string, MergeTake> Keep = [];

    private readonly TestDatabase _db;
    private readonly User _admin;
    private readonly Sites _north, _south;
    private readonly Units _ct1, _ct2;

    public MergeRulesTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = _admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        (_north, _ct1) = _db.AddSiteAndUnit("North Clinic", "CT-1");
        (_south, _ct2) = _db.AddSiteAndUnit("South Clinic", "CT-2");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private int North => _north.SiteID!.Value;
    private int South => _south.SiteID!.Value;

    private static User Client(params int[] sites)
    {
        var user = new User { Username = "ann", FirstName = "Ann", AccessLevel = AccessLevels.Client };
        UserManager.SaveAccount(user, "secret-1", sites, null, false);
        return UserManager.GetUsers().Single(u => u.Username == "ann");
    }

    private static string Refused(Action work) => Assert.Throws<InvalidOperationException>(work).Message;

    private static void AsPhysicist() => GlobalConfig.currentUser = new User { UserId = 99, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    // ------------------------------------------------------------------ units at different sites (finding 4)

    [AvaloniaFact]
    public void Units_at_different_sites_are_not_merged_and_the_dialog_says_what_to_do()
    {
        var (kept, other) = (_ct1.id!.Value, _ct2.id!.Value);
        Assert.Contains("at different sites", Refused(() => RecordMerges.Merge(MergeKind.Unit, kept, other, Keep)));

        var dialog = new MergeRecordsViewModel(new DialogManager(), MergeKind.Unit, kept, "CT-1",
            DuplicateRecords.Units(_ct1, EquipmentManager.GetUnits(), new Dictionary<int, string> { [North] = "North Clinic", [South] = "South Clinic" }));
        Assert.Contains("A report compares only with earlier tests of the same record.", dialog.Subtitle);
        dialog.Other = dialog.Candidates.Single();
        Assert.False(dialog.HasPreview);
        Assert.Contains("Move", dialog.ValidationMessage);
        Assert.Contains("merge the two sites", dialog.ValidationMessage);

        // At one site after the sites are merged. While the units are, that site merge can't be undone: each site would show the other's tests.
        RecordMerges.Merge(MergeKind.Site, North, South, Keep);
        RecordMerges.Merge(MergeKind.Unit, kept, other, Keep);
        Assert.Contains("Undo the merge of", Refused(() => RecordMerges.Undo(MergeKind.Site, South)));
        RecordMerges.Undo(MergeKind.Unit, other);
        RecordMerges.Undo(MergeKind.Site, South);
        Assert.Equal(South, EquipmentManager.GetUnit(other)!.SiteID);
    }

    // ------------------------------------------------------------------ administrators only with a client account (finding 5)

    [AvaloniaFact]
    public void With_a_client_account_at_either_site_a_physicist_reads_why_before_starting()
    {
        Client(South);
        AsPhysicist();
        Assert.Contains("only an administrator", Refused(() => RecordMerges.Merge(MergeKind.Site, North, South, Keep)));
        var dialog = new MergeRecordsViewModel(new DialogManager(), MergeKind.Site, North, "North Clinic", DuplicateRecords.Sites(_north, EquipmentManager.GetSites()));
        dialog.Other = dialog.Candidates.Single();
        Assert.False(dialog.HasPreview);
        Assert.Contains("only an administrator", dialog.ValidationMessage);

        GlobalConfig.currentUser = _admin;
        RecordMerges.Merge(MergeKind.Site, North, South, Keep);
        AsPhysicist();
        Assert.Contains("only an administrator", Refused(() => RecordMerges.Undo(MergeKind.Site, South)));
        var merged = Assert.Single(new MergeRecordsViewModel(new DialogManager(), MergeKind.Site, North, "North Clinic", []).Merged);
        Assert.False(merged.CanUndo);
        Assert.Contains("only an administrator", merged.Refusal);
    }

    [AvaloniaFact]
    public void Without_a_client_account_a_physicist_merges_and_undoes()
    {
        AsPhysicist();
        RecordMerges.Merge(MergeKind.Site, North, South, Keep);
        RecordMerges.Undo(MergeKind.Site, South);
        Assert.Equal(2, EquipmentManager.GetSites().Count);
    }

    // ------------------------------------------------------------------ lists of sites (finding 3)

    [AvaloniaFact]
    public void Saving_a_client_account_keeps_its_archived_site_and_shows_it_as_archived()
    {
        var user = Client(North, South);
        SiteArchive.Archive(South, null, DateTime.Now);

        var editor = new UserEditorViewModel(new DialogManager(), user);
        Assert.Equal(["North Clinic", "South Clinic (archived)"], editor.SiteChoices.Select(c => c.Name));
        Assert.All(editor.SiteChoices, c => Assert.True(c.IsSelected));
        editor.LastName = "Lee";
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        Assert.Equal([North, South], ClientAccess.GetSiteIds(user.UserId).Order());

        // It goes only when somebody unticks it, and it is not offered to an account that never had it.
        var again = new UserEditorViewModel(new DialogManager(), user);
        again.SiteChoices.Single(c => c.SiteId == South).IsSelected = false;
        again.SaveCommand.Execute(null);
        Assert.Equal([North], ClientAccess.GetSiteIds(user.UserId));
        Assert.Equal(["North Clinic"], new UserEditorViewModel(new DialogManager(), user).SiteChoices.Select(c => c.Name));
    }

    [AvaloniaFact]
    public void Saving_a_client_account_of_two_merged_sites_keeps_both_for_the_undo()
    {
        var user = Client(North, South);
        RecordMerges.Merge(MergeKind.Site, North, South, Keep);
        var editor = new UserEditorViewModel(new DialogManager(), user) { LastName = "Lee" };
        Assert.Equal(["North Clinic"], editor.SiteChoices.Select(c => c.Name));
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        RecordMerges.Undo(MergeKind.Site, South);
        Assert.Equal([North, South], ClientAccess.GetSiteIds(user.UserId).Order());

        // Unticking the kept site takes the account off both.
        RecordMerges.Merge(MergeKind.Site, North, South, Keep);
        ClientAccess.SetSites(user.UserId, []);
        Assert.Empty(ClientAccess.GetSiteIds(user.UserId));
    }

    [AvaloniaFact]
    public void Sharing_a_document_keeps_its_archived_and_merged_sites()
    {
        var (_, _) = _db.AddSiteAndUnit("East Clinic", "CT-3");
        var east = EquipmentManager.GetSites().Single(s => s.Name == "East Clinic").SiteID!.Value;
        var document = new ResourceItem { Modality = ModalityGroup.CT, SubType = ResourceSubTypes.For(ModalityGroup.CT)[0], Title = "CT guide", Url = "https://example.test/guide" };
        ReferenceDataManager.AddResource(document);
        DocumentShares.SetSites(document, [North, South, east]);
        SiteArchive.Archive(South, null, DateTime.Now);
        RecordMerges.Merge(MergeKind.Site, North, east, Keep);

        var dialog = new ShareDocumentViewModel(new DialogManager(), document, EquipmentManager.GetAllSites(), DocumentShares.SitesOf(document.Id!.Value));
        Assert.Equal(["North Clinic", "South Clinic (archived)"], dialog.Sites.Select(s => s.Name));
        dialog.SaveCommand.Execute(null);
        Assert.Null(dialog.ValidationMessage);
        RecordMerges.Undo(MergeKind.Site, east);
        Assert.Equal(new[] { North, South, east }.Order(), DocumentShares.SitesOf(document.Id.Value).Order());
    }

    [AvaloniaFact]
    public void A_scheduled_report_of_an_archived_or_merged_site_never_becomes_one_of_every_site()
    {
        var schedule = new ExportSchedule { Source = ExportSource.QcWeeklyDigest, SiteId = South, SiteName = "South Clinic", Format = ExportFormat.Pdf };
        ScheduleExportViewModel Dialog() => new(new DialogManager(), schedule, isNew: false, chooseSource: true);
        SiteArchive.Archive(South, null, DateTime.Now);
        Assert.Equal((South, "South Clinic (archived)"), (Dialog().Site.Value, Dialog().Site.Label));
        SiteArchive.Restore(South);
        RecordMerges.Merge(MergeKind.Site, North, South, Keep);
        Assert.Equal((North, "North Clinic"), (Dialog().Site.Value, Dialog().Site.Label));
        schedule.Source = ExportSource.SiteAnnualSummary;
        Assert.Equal("Site summary of North Clinic", ExportSchedules.MakeFile(schedule, DateTime.Now).Title);
    }
}
