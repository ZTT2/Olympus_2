using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The Dashboard's export dialogs: Export to Calendar and Billing Export; the site's Annual Summary / Regulatory Pack.</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchExportDialogs = new()
    {
        [typeof(CalendarExportView)] = _ => new CalendarExportViewModel(new DialogManager(), seesEveryonesTasks: true),
        [typeof(BillingExportView)] = _ => new BillingExportViewModel(new DialogManager(), DateTime.Today),
        [typeof(SiteAnnualExportView)] = db => new SiteAnnualExportViewModel(new DialogManager(), db.AddSiteAndUnit().Site, SiteAnnualExportKind.Pack, DateTime.Today),
    };
}
