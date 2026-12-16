using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>Export PDF of the test dialog.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Why a signed test with changes on the screen has no report: the report of a signed test shows only what is stored.</summary>
    internal const string SaveAmendmentFirst = "This signed test has changes that are not saved. Save the amendment first, then export the report.";

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        if (IsTrial) return;
        if (IsSigned && HasUnsavedChanges)
        {
            ValidationMessage = SaveAmendmentFirst;
            return;
        }

        var failed = await AttemptAsync(async () =>
        {
            var session = BuildSession(_existing?.Status ?? TestSession.Draft);
            // The dialog's export is always a client copy (it has no Internal Copy tick) and uses the session's stamped template version.
            var saved = await ExportService.SaveAsync(anchor, "Export test report",
                TestReportService.DefaultFileName(Site, Unit, session), ExportService.PdfFile,
                () => CreateExportPdfAsync(session), ExportContext.For(Site, Unit, session.TestType, session.TestDate, "Report"));
            if (saved is not null) ValidationMessage = $"Report saved: {saved}";
        }, "Could not create the report.");
        if (failed is not null) ValidationMessage = failed;
    }

    /// <summary>The dialog's export PDF: always a client copy, on the session's stamped template version.</summary>
    internal Task<byte[]> CreateExportPdfAsync(TestSession session) =>
        TestReportService.GeneratePdfAsync(Site, Unit, session, new RenderOptions(ClientCopy: true), CancellationToken.None);

    /// <summary>What the Report preview pane shows: the test as it is entered now. A signed test with changes shows without its signature, which stands for the stored values.</summary>
    internal TestSession BuildPreviewSession()
    {
        var session = BuildSession(_existing?.Status ?? TestSession.Draft);
        if (!IsSigned || !HasUnsavedChanges) return session;
        session.SignedBy = session.SignedCredentials = null;
        session.SignedDate = null;
        return session;
    }
}
