using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

public class ShieldingReportPreviewTests
{
    private static (ShieldingViewModel Page, int DesignId, ShieldingVerification Verification) Setup(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var id = new ShieldingManager().AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Preview design", Revision = 2 });
        var verification = new ShieldingVerification { DesignId = id, UnitId = unit.id!.Value, Notes = "Saved verification" };
        ShieldingVerificationManager.Save(verification);
        var page = new ShieldingViewModel();
        page.Source.RowSelection!.SelectedIndex = new IndexPath(0);
        page.SourceUnit.RowSelection!.SelectedIndex = new IndexPath(0);
        page.SourceDesign.RowSelection!.SelectedIndex = new IndexPath(0);
        page.SelectedVerification = Assert.Single(page.VerificationList);
        return (page, id, verification);
    }

    [AvaloniaFact]
    public async Task Both_saved_reports_open_in_the_existing_pdf_viewer_without_changing_records()
    {
        using var db = TestDatabase.Create();
        var (page, id, verification) = Setup(db);
        var designBefore = JsonSerializer.Serialize(new ShieldingManager().GetDesign(id));
        var verificationBefore = JsonSerializer.Serialize(ShieldingVerificationManager.Get(verification.Id!.Value));
        // An edited list summary must not become the source of the report.
        page.SelectedVerification!.Verification.Notes = "Unsaved summary";
        foreach (var create in new Func<Task<DocumentViewerViewModel?>>[] { page.CreateDesignReportPreviewAsync, page.CreateVerificationReportPreviewAsync })
        {
            var viewer = Assert.IsType<DocumentViewerViewModel>(await create());
            var file = viewer.FilePath;
            try
            {
                Assert.True(File.Exists(file));
                Assert.True(viewer.IsPdf);
                await viewer.LoadAsync();
                Assert.Null(viewer.Message);
                Assert.True(viewer.PageCount > 0);
                Assert.NotNull(viewer.Picture);
            }
            finally { viewer.Dispose(); }
            Assert.False(File.Exists(file));
        }
        Assert.Equal(designBefore, JsonSerializer.Serialize(new ShieldingManager().GetDesign(id)));
        Assert.Equal(verificationBefore, JsonSerializer.Serialize(ShieldingVerificationManager.Get(verification.Id.Value)));
        Assert.True(page.GenerateReportCommand.CanExecute(null));
        Assert.True(page.GenerateVerificationReportCommand.CanExecute(null));
        Assert.True(page.OpenVerificationCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Each_preview_owns_a_unique_file_and_closing_one_preserves_the_other()
    {
        using var db = TestDatabase.Create();
        var (page, _, _) = Setup(db);
        using var first = Assert.IsType<DocumentViewerViewModel>(await page.CreateDesignReportPreviewAsync());
        using var second = Assert.IsType<DocumentViewerViewModel>(await page.CreateDesignReportPreviewAsync());
        Assert.NotEqual(first.FilePath, second.FilePath);
        first.Dispose();
        Assert.False(File.Exists(first.FilePath));
        Assert.True(File.Exists(second.FilePath));
    }

    [AvaloniaFact]
    public async Task Closing_while_the_pdf_loads_releases_and_deletes_the_preview()
    {
        using var db = TestDatabase.Create();
        var (page, _, _) = Setup(db);
        using var viewer = Assert.IsType<DocumentViewerViewModel>(await page.CreateVerificationReportPreviewAsync());
        var loading = viewer.LoadAsync();
        viewer.Dispose();
        await loading;
        Assert.False(File.Exists(viewer.FilePath));
        Assert.Null(viewer.Picture);
        await viewer.LoadAsync(); // a late load after closing must not reopen the file
        Assert.False(File.Exists(viewer.FilePath));
    }

    [AvaloniaFact]
    public void Ordinary_document_viewers_keep_their_source_files()
    {
        var file = Path.Combine(Path.GetTempPath(), $"olympus-viewer-test-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(file, "Existing report");
            using var viewer = new DocumentViewerViewModel(new DialogManager(), "Existing report", file);
            viewer.Dispose();
            Assert.True(File.Exists(file));
        }
        finally { File.Delete(file); }
    }

    [AvaloniaFact]
    public async Task A_deleted_design_cannot_be_previewed_from_a_stale_selection()
    {
        using var db = TestDatabase.Create();
        var (page, id, _) = Setup(db);
        new ShieldingManager().DeleteDesign(id);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await page.CreateDesignReportPreviewAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await page.CreateVerificationReportPreviewAsync());
    }

    [AvaloniaFact]
    public async Task An_unreadable_temporary_pdf_shows_an_error_and_is_removed_on_close()
    {
        var file = Path.Combine(Path.GetTempPath(), $"olympus-viewer-test-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllText(file, "Not a PDF");
            using var viewer = new DocumentViewerViewModel(new DialogManager(), "Invalid preview", file, ownsTemporaryFile: true);
            await viewer.LoadAsync();
            Assert.NotNull(viewer.Message);
            viewer.Dispose();
            Assert.False(File.Exists(file));
        }
        finally { File.Delete(file); }
    }

    [AvaloniaFact]
    public async Task Preview_actions_require_selections_and_reject_deleted_or_unrelated_verifications()
    {
        using var db = TestDatabase.Create();
        var (page, _, verification) = Setup(db);
        Assert.True(page.ViewDesignReportCommand.CanExecute(null));
        Assert.True(page.ViewVerificationReportCommand.CanExecute(null));
        ShieldingVerificationManager.Delete(verification.Id!.Value);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await page.CreateVerificationReportPreviewAsync());
        var otherDesign = new ShieldingManager().AddDesign(new ShieldingDesign { UnitID = verification.UnitId, Name = "Other" });
        verification.Id = null;
        verification.DesignId = otherDesign;
        ShieldingVerificationManager.Save(verification);
        page.SelectedVerification = new VerificationListRow(verification);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await page.CreateVerificationReportPreviewAsync());
        page.Source.RowSelection!.Clear();
        Assert.False(page.ViewDesignReportCommand.CanExecute(null));
        Assert.False(page.ViewVerificationReportCommand.CanExecute(null));
        Assert.Null(await page.CreateDesignReportPreviewAsync());
        Assert.Null(await page.CreateVerificationReportPreviewAsync());
    }
}
