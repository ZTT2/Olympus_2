using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The site, unit, contact, visit, summary, task and user dialogs.</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchSiteDialogs = new()
    {
        [typeof(SiteEditorView)] = _ => new SiteEditorViewModel(new DialogManager(), null),
        [typeof(UnitEditorView)] = db => new UnitEditorViewModel(new DialogManager(), db.AddSiteAndUnit().Site),
        [typeof(SiteContactsView)] = db => new SiteContactsViewModel(new DialogManager(), db.AddSiteAndUnit().Site, readOnly: false),
        [typeof(SiteVisitView)] = db => new SiteVisitViewModel(new DialogManager(), db.AddSiteAndUnit().Site, _ => { }),
        [typeof(SiteSummaryView)] = db =>
        {
            var (site, unit) = db.AddSiteAndUnit();
            return new SiteSummaryViewModel(new DialogManager(), site, [unit]);
        },
        [typeof(TaskEditorView)] = _ => new TaskEditorViewModel(null, DateTime.Today, new DialogManager()),
        [typeof(UserEditorView)] = _ => new UserEditorViewModel(new DialogManager(), null),
    };
}
