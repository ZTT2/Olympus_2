using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Records;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>A tag has a colour and no status icon (Q70): a green "Rural" must not read as a pass.</summary>
public class TagChipTests
{
    private static StatusBadge[] Chips(Control view, params string[] names)
    {
        var window = new Window { Width = 1500, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var chips = view.GetVisualDescendants().OfType<StatusBadge>().Where(b => b.IsEffectivelyVisible && names.Contains(b.Text)).ToArray();
        window.Content = null;
        window.Close();
        return chips;
    }

    private static bool HasIcon(StatusBadge chip) => chip.GetVisualDescendants().OfType<LucideIcon>().Any(i => i.IsVisible);

    [AvaloniaFact]
    public void Tags_have_no_status_icon_in_the_dialog_and_in_the_Site_Workspace()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var (site, _) = db.AddSiteAndUnit("North Clinic", "SN-1");
            SiteUnitTags.Save(SiteUnitTags.SiteEntity, site.SiteID!.Value, [new TagDefinition("Rural", "Ok"), new TagDefinition("After hours", "Warn"), new TagDefinition("On hold", "Bad")]);

            var dialog = Chips(new EditTagsView { DataContext = new EditTagsViewModel(new DialogManager(), SiteUnitTags.SiteEntity, site.SiteID.Value, "North Clinic", null) }, "Rural", "After hours", "On hold");
            Assert.Equal(3, dialog.Length);
            Assert.All(dialog, c => Assert.False(HasIcon(c)));

            var workspace = new SiteWorkspaceViewModel();
            workspace.Show(site.SiteID.Value, null);
            var header = Chips(new SiteWorkspaceView { DataContext = workspace }, "Rural", "After hours", "On hold");
            Assert.NotEmpty(header);
            Assert.All(header, c => Assert.False(HasIcon(c)));
            Assert.Contains(header, c => c.Kind == StatusBadgeCell.Ok);   // its colour stays
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
