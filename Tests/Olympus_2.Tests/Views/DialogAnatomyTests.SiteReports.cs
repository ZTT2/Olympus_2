using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    private static Units ExampleUnit() => new() { id = 1, SiteID = 1, Modality = "CT", Make = "Example", Model = "Vision 2", SerialNumber = "SN-1" };

    /// <summary>The dialogs of a site's reports (QoL D2): unit changes, down marks, visit ratings, the year's reports.</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchSiteReports = new()
    {
        [typeof(UnitChangeReportView)] = _ => new UnitChangeReportViewModel(new DialogManager(), [new ReportSite(1, "Test Hospital", [ExampleUnit()])], 1, null),
        [typeof(AnswerDownMarkView)] = _ => new AnswerDownMarkViewModel(new DialogManager(), ExampleUnit(), new UnitDownStatus(UnitDownState.ReportedDown,
            new UnitDownMark(1, 1, SiteReportWrites.Down, "No X-rays", 2, "Jo Example", DateTime.Now, DateTime.Now))),
        [typeof(PlanUnitTestView)] = _ => new PlanUnitTestViewModel(new DialogManager(), ExampleUnit(), "Plan the Acceptance Test", "Lead", "Acceptance test", "acceptance test"),
        [typeof(RateVisitView)] = _ => new RateVisitViewModel(new DialogManager(), new ClientReport(1, ExampleUnit(), "Test Hospital", DateTime.Today, "Pass", DateTime.Today, DateTime.Today)),
        [typeof(SignedReportsDownloadView)] = _ => new SignedReportsDownloadViewModel(new DialogManager(), [], null),
    };
}
