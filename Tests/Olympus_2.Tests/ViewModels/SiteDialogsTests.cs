using System;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Site Workspace's merge, archive and tag paths as the user meets them (Q70, Q72, Q75).</summary>
public sealed class SiteDialogsTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly Sites _north;
    private readonly Units _unit;

    public SiteDialogsTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        (_north, _unit) = _db.AddSiteAndUnit("North Clinic", "SN-1");
    }

    public void Dispose() => _db.Dispose();

    [AvaloniaFact]
    public void A_merge_asks_twice_takes_the_chosen_values_and_can_be_undone()
    {
        var (other, otherUnit) = _db.AddSiteAndUnit("North Clinc", "SN-2");
        MergeRecordsViewModel Dialog() => new(new DialogManager(), MergeKind.Site, _north.SiteID!.Value, "North Clinic", DuplicateRecords.Sites(_north, EquipmentManager.GetSites()));
        var vm = Dialog();
        vm.Other = null;   // the best match is chosen when the dialog opens
        vm.MergeCommand.Execute(null);
        Assert.Contains("Choose the other site", vm.ValidationMessage);
        vm.Other = vm.Candidates.Single(c => c.Id == other.SiteID);

        Assert.Equal("Merge into North Clinic", vm.PrimaryText);
        Assert.Contains("Units 1", vm.KeptRow!.Holds);
        vm.SwapCommand.Execute(null);
        Assert.Equal("Merge into North Clinc", vm.PrimaryText);
        vm.SwapCommand.Execute(null);

        vm.MergeCommand.Execute(null);
        Assert.True(vm.IsConfirming);
        Assert.Equal(2, EquipmentManager.GetSites().Count);   // asked, not done
        vm.Choices.Single(c => c.Label.Contains("ame", StringComparison.Ordinal)).TakesOther = true;
        Assert.False(vm.IsConfirming);                        // a new choice asks again
        vm.MergeCommand.Execute(null);
        vm.MergeCommand.Execute(null);

        Assert.Null(vm.ValidationMessage);
        Assert.Equal("North Clinc", Assert.Single(EquipmentManager.GetSites()).Name);
        Assert.Equal(_north.SiteID, EquipmentManager.GetUnit(otherUnit.id!.Value)!.SiteID);

        var again = Dialog();
        var merged = Assert.Single(again.Merged);
        Assert.True(merged.CanUndo, merged.Refusal);
        RecordMerges.Undo(MergeKind.Site, merged.Record.Id);
        Assert.Equal(new[] { "North Clinc", "North Clinic" }, EquipmentManager.GetSites().Select(s => s.Name).Order());
        Assert.Equal(other.SiteID, EquipmentManager.GetUnit(otherUnit.id!.Value)!.SiteID);
    }

    [AvaloniaFact]
    public void Clients_and_trainees_neither_merge_nor_archive()
    {
        var (other, _) = _db.AddSiteAndUnit("South Hospital", "SN-2");
        foreach (var access in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = new User { UserId = 77, Username = "x", AccessLevel = access };
            Assert.ThrowsAny<UnauthorizedAccessException>(() => RecordMerges.Merge(MergeKind.Site, _north.SiteID!.Value, other.SiteID!.Value, new System.Collections.Generic.Dictionary<string, MergeTake>()));
            Assert.ThrowsAny<UnauthorizedAccessException>(() => SiteArchive.Archive(_north.SiteID!.Value, "", DateTime.Now));
        }
    }

    [AvaloniaFact]
    public void An_archived_site_opens_under_its_filter_with_restore_and_without_start_visit()
    {
        _db.AddSiteAndUnit("South Hospital", "SN-2");
        var archive = new ArchiveSiteViewModel(new DialogManager(), SiteArchive.Preview(_north.SiteID!.Value, DateTime.Today)) { Reason = "The contract ended" };
        Assert.Contains("1 unit", archive.KeptText);
        archive.ArchiveCommand.Execute(null);
        Assert.Null(archive.ValidationMessage);

        var page = new SiteWorkspaceViewModel();
        Assert.Equal(new[] { "South Hospital" }, page.Nodes.Where(n => n.IsSite).Select(n => n.Title));
        page.StatusFilter = SiteWorkspaceViewModel.StatusArchived;
        page.Show(_north.SiteID!.Value, null);
        Assert.DoesNotContain(page.MoreActions, a => a.Label is "Delete Site…" or "Archive Site…" or "Merge Duplicate Site…");
        Assert.NotEqual("Start Visit", page.PrimaryAction?.Label);
        Assert.Contains("archived", page.ArchivedText, StringComparison.OrdinalIgnoreCase);

        page.RestoreSiteCommand.Execute(null);
        Assert.NotNull(EquipmentManager.GetSite(_north.SiteID!.Value)!.ArchivedDate);   // it asks first
        page.RestoreConfirmed(_north.SiteID!.Value, "North Clinic");
        Assert.Equal(2, page.Nodes.Count(n => n.IsSite));
        Assert.Equal("Start Visit", page.PrimaryAction?.Label);
        Assert.Null(EquipmentManager.GetSite(_north.SiteID!.Value)!.ArchivedDate);
    }

    [AvaloniaFact]
    public void Tags_show_on_the_record_and_filter_the_tree()
    {
        _db.AddSiteAndUnit("South Hospital", "SN-2");
        var tags = new EditTagsViewModel(new DialogManager(), Olympus_2.Models.Records.SiteUnitTags.SiteEntity, _north.SiteID!.Value, "North Clinic");
        Assert.Equal(new[] { "After hours", "Mobile", "Rural" }, tags.Tags.Select(t => t.Name).Order());
        tags.Tags.Single(t => t.Name == "Rural").IsOn = true;
        tags.NewName = "Teaching site";
        tags.AddTagCommand.Execute(null);
        tags.SaveCommand.Execute(null);
        Assert.Null(tags.ValidationMessage);

        var page = new SiteWorkspaceViewModel();
        Assert.Equal(new[] { "All tags", "Rural", "Teaching site" }, page.TagOptions);
        page.TagChoice = "Rural";
        Assert.Contains(page.Nodes, n => n.Title == "North Clinic");
        page.Show(_north.SiteID!.Value, _unit.id);
        Assert.Contains(page.HeaderBadges, b => b.Text == "Teaching site");   // a unit has its site's tags
        page.ClearFilterCommand.Execute(null);
        Assert.Equal("All tags", page.TagChoice);
    }
}
