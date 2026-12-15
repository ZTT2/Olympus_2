using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using DialogManager = ShadUI.DialogManager;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Q21: one finding raised for every unit it touches in one step, each follow-up linked and tracked on its own.</summary>
public class SharedFindingTests
{
    private static readonly DateTime T0 = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);

    private static Units AddUnit(Units like, string model, string? modality = null, int? siteId = null)
    {
        var unit = like.Clone();
        unit.id = null;
        unit.SiteID = siteId ?? like.SiteID;
        unit.Model = model;
        unit.SerialNumber = model;
        unit.Modality = modality ?? like.Modality;
        EquipmentManager.AddUnit(unit);
        return EquipmentManager.GetUnits().Single(u => u.Model == model);
    }

    private static int Raise(params Units[] units) =>
        TestIssues.OpenForUnits(new SharedFinding("Cover cracked", TestIssues.Major), units.Select(u => u.id!.Value), null, T0)[0];

    [Fact]
    public void Each_unit_gets_its_own_follow_up_and_resolving_one_leaves_the_others_open()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var (b, c) = (AddUnit(unit, "B"), AddUnit(unit, "C"));
            var ids = TestIssues.OpenForUnits(new SharedFinding("Cover cracked", TestIssues.Critical, "Vendor"), new[] { unit.id!.Value, b.id!.Value, c.id!.Value }, null, T0);
            Assert.Equal(3, ids.Count);
            foreach (var u in new[] { unit, b, c })
            {
                var issue = Assert.Single(TestIssues.Get(u.id!.Value));
                Assert.Equal(("Cover cracked", TestIssues.Critical, "Vendor", 0), (issue.TestName, issue.Severity, issue.Responsible, issue.SessionId));
            }

            TestIssues.Resolve(ids[0], "Cover replaced", T0.AddDays(1));
            Assert.Empty(TestIssues.Get(unit.id!.Value));
            Assert.Single(TestIssues.Get(b.id!.Value));
            Assert.Equal(3, TestIssues.WithFinding(TestIssues.GetByIds(ids)[0].FindingKey).Count);
        }
    }

    [Fact]
    public void A_unit_that_already_has_the_finding_open_gets_no_second_follow_up()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var b = AddUnit(unit, "B");
            var source = Raise(unit);
            TestIssues.OpenForUnits(new SharedFinding("Cover cracked", TestIssues.Major), new[] { b.id!.Value }, source, T0);
            Assert.Throws<ArgumentException>(() =>
                TestIssues.OpenForUnits(new SharedFinding("Cover cracked", TestIssues.Major), new[] { b.id!.Value, unit.id!.Value }, source, T0));
            Assert.Single(TestIssues.Get(b.id!.Value));
            Assert.Single(TestIssues.Get(unit.id!.Value));
        }
    }

    [Fact]
    public void Undo_takes_back_only_follow_ups_nobody_used_and_a_deleted_unit_takes_its_own()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var b = AddUnit(unit, "B");
            var ids = TestIssues.OpenForUnits(new SharedFinding("Cover cracked", TestIssues.Major), new[] { unit.id!.Value, b.id!.Value }, null, T0);
            TestIssues.Update(ids[0], TestIssues.Major, null, T0);   // the site was told
            Assert.Equal(1, TestIssues.RemoveUnused(ids));
            Assert.Single(TestIssues.Get(unit.id!.Value));
            Assert.Empty(TestIssues.Get(b.id!.Value));
            EquipmentManager.DeleteUnit(unit.id);
            Assert.Equal(0L, Db.Query("SELECT COUNT(*) FROM TestIssues", r => r.GetInt64(0)).Single());
        }
    }

    [Fact]
    public void A_client_account_is_refused()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                GlobalConfig.currentUser = AddAccount("client", AccessLevels.Client);
                Assert.ThrowsAny<Exception>(() => Raise(unit));
            }
            finally { SignInAsAdmin(); }
            Assert.Empty(TestIssues.Get(unit.id!.Value));
        }
    }

    [AvaloniaFact]
    public void The_dialog_starts_at_the_same_site_and_modality_and_its_button_says_how_many()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var (b, c, mri) = (AddUnit(unit, "B"), AddUnit(unit, "C"), AddUnit(unit, "M", "MRI"));
            var source = TestIssues.GetByIds(new[] { Raise(unit) })[0];
            var dialog = new SharedFindingViewModel(new DialogManager(), SitesAndUnits.Read(), source);
            var window = new Avalonia.Controls.Window { Width = 1200, Height = 900, Content = new SharedFindingView { DataContext = dialog } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new[] { "B", "C" }, dialog.Shown.Select(u => u.Unit.Model));
            Assert.False(dialog.CreateCommand.CanExecute(null));
            foreach (var box in window.GetVisualDescendants().OfType<CheckBox>()) box.IsChecked = true;
            dialog.Modality = SharedFindingViewModel.AllModalities;
            dialog.Shown.Single(u => u.Unit.Model == "M").IsTicked = true;
            dialog.Search = "B";   // a hidden unit stays ticked and is counted
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("3 of 3 units ticked, 2 not shown by the filters", dialog.TickedText);
            var button = window.GetVisualDescendants().OfType<Button>().Single(x => x.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Create 3 follow-ups"));
            button.Command!.Execute(null);
            Assert.All(new[] { b, c, mri }, u => Assert.Single(TestIssues.Get(u.id!.Value)));
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_sheet_lists_the_other_units_and_how_each_stands()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var (b, c) = (AddUnit(unit, "B"), AddUnit(unit, "C"));
            var ids = TestIssues.OpenForUnits(new SharedFinding("Cover cracked", TestIssues.Major), new[] { unit.id!.Value, b.id!.Value, c.id!.Value }, null, T0);
            TestIssues.Resolve(ids[2], "Replaced", T0);
            var page = new FollowUpsViewModel();
            var view = new FollowUpsView { DataContext = page };
            var window = new Avalonia.Controls.Window { Width = 1600, Height = 1000, Content = view };
            window.Show();
            page.Selected = page.Items.Single(r => r.Issue.Id == ids[0]);
            Dispatcher.UIThread.RunJobs();
            var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Assert.Contains("Also on 2 other units, 1 still open", texts);
            Assert.Contains("Same finding · 2 units", texts);   // the list holds the open ones
            Assert.Contains("Same on Other Units…", texts);
            window.Close();
        }
    }
}
