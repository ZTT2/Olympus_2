using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The Email Report dialog (Test Results tab, site visit plan).</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchEmailDialogs = new()
    {
        [typeof(ReportEmailView)] = _ => new ReportEmailViewModel(new DialogManager(), new ReportEmailRequest("Test Hospital", "Siemens Ysio",
            new DateTime(2026, 12, 8), "Subject", [new ReportEmailItem(1, "Line", "report.pdf"), new ReportEmailItem(2, "Line 2", "report 2.pdf")],
            [new SiteContact { Name = "Pat Primary", Email = "pat@clinic.org", IsPrimary = true }], "Dr Test", CombinedFileName: "visit.pdf")),
    };
}
