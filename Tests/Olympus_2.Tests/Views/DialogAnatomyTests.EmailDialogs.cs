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
        [typeof(ServiceDeskEmailView)] = _ => new ServiceDeskEmailViewModel(new DialogManager(), new Olympus_2.Services.ServiceDeskSource(
            new Units { id = 1, Make = "Example", Model = "Ray 1", SerialNumber = "SN-1" }, "Test Hospital", null, new DateTime(2026, 12, 8),
            [new Olympus_2.Services.ServiceDeskFinding("kVp accuracy", "measured 7.1 %; the limit is at most 5.0 %", ["kVp: 85.7 (set 80)"], null, null)],
            [], [], "Example", "desk@example.com", "Dr Test")),
        [typeof(ExpiringLinkView)] = _ => new ExpiringLinkViewModel(new DialogManager(), new ExpiringLinkSubject(Olympus.Sync.Contracts.ExpiringLinks.EngineerFix, "u", "Example Ray 1 · Test Hospital",
            ["Site: Test Hospital", "Unit: Example Ray 1"], "Service record", Problem: "kVp accuracy: measured 7.1 %."), new ExpiringLinkAppTests.FakeLinks()),
    };
}
