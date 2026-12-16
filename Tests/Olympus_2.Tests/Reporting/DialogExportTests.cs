using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Reporting;

/// <summary>The testing dialog's export: it goes through the template entry point, uses the stamped template version and always makes a client copy.</summary>
public sealed class DialogExportTests : AdminDatabaseTests
{
    private const string Marker = "ZEBRA-DIALOG-MARKER";
    private const string InternalMarker = "QUOKKA-INTERNAL-MARKER";

    private static ReportBlock Text(string id, string text, string? tag = null)
    {
        var block = new ReportBlock { Type = "text", Id = id, Props = new JsonObject { ["text"] = text } };
        if (tag is not null) block.Tags.Add(tag);
        return block;
    }

    private int PublishedTemplate()
    {
        var template = ReportTemplateManager.CreateTemplate("Dialog export", "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        var layout = new ReportLayout();
        layout.Body.Add(Text("b1", Marker));
        layout.Body.Add(Text("b2", InternalMarker, "internal"));
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Setup").Published);
        return draft.Id;
    }

    /// <summary>The session the dialog would export: built by the view model from a new session carrying the given template version.</summary>
    private static (TestSessionEditorViewModel Editor, TestSession Session) DialogSession(TestDatabase db, int? templateVersionId)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        var start = TestingTestData.NewSession(unit, assignment);
        start.TemplateVersionID = templateVersionId;
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, start);
        return (editor, editor.BuildSession(TestSession.Draft));
    }

    /// <summary>The PDF text the dialog's Export PDF button would save, made by the view model's own producer.</summary>
    private static async Task<string> ExportTextAsync(TestSessionEditorViewModel editor, TestSession session)
    {
        var pdf = await editor.CreateExportPdfAsync(session);
        return string.Join(" ", PdfText.PageTexts(pdf));
    }

    [AvaloniaFact]
    public async Task The_dialog_session_keeps_its_template_version_and_the_export_uses_that_template()
    {
        var versionId = PublishedTemplate();
        var (editor, session) = DialogSession(_db, versionId);

        Assert.Equal(versionId, session.TemplateVersionID);
        Assert.Contains(Marker, await ExportTextAsync(editor, session));
    }

    [AvaloniaFact]
    public async Task A_block_tagged_internal_is_left_out_of_the_dialog_export()
    {
        var versionId = PublishedTemplate();
        var (editor, session) = DialogSession(_db, versionId);

        var text = await ExportTextAsync(editor, session);

        Assert.Contains(Marker, text);
        Assert.DoesNotContain(InternalMarker, text);
    }

    [AvaloniaFact]
    public void Exporting_a_signed_test_keeps_its_version_and_signature()
    {
        var (site, unit) = _db.AddSiteAndUnit();
        var (_, resolved) = TestingTestData.Resolve(unit);
        var stored = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        TestManager.Sign(stored.Id!.Value, "Tester", "PhD");
        var amended = TestManager.GetSession(stored.Id!.Value)!;
        amended.AmendmentReason = "Typo in the notes";
        TestManager.SaveSession(amended);
        var signed = TestManager.GetSession(stored.Id!.Value)!;
        Assert.Equal(2, signed.Version);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, signed, readOnly: true);

        var session = editor.BuildSession(signed.Status);   // what Export PDF builds

        // Before the fix: version 1 and no signature on the exported report.
        Assert.Equal(signed.Version, session.Version);
        Assert.Equal("Tester", session.SignedBy);
        Assert.Equal("PhD", session.SignedCredentials);
        Assert.Equal(signed.SignedDate, session.SignedDate);
        Assert.True(session.IsSigned);
    }

    [AvaloniaFact]
    public async Task A_signed_test_with_unsaved_changes_has_no_report_of_the_values_on_the_screen()
    {
        var (site, unit) = _db.AddSiteAndUnit();
        var (_, resolved) = TestingTestData.Resolve(unit);
        var stored = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        TestManager.Sign(stored.Id!.Value, "Tester", "PhD");
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestManager.GetSession(stored.Id!.Value)!);
        Assert.False(editor.HasUnsavedChanges);
        Assert.True(editor.BuildPreviewSession().IsSigned);
        var before = await ExportTextAsync(editor, editor.BuildSession(TestSession.Complete));
        Assert.Contains("Tester", before);

        editor.Physicist = "Somebody Else";
        Assert.True(editor.HasUnsavedChanges);
        await editor.ExportPdfCommand.ExecuteAsync(null);
        Assert.Equal(TestSessionEditorViewModel.SaveAmendmentFirst, editor.ValidationMessage);
        var preview = editor.BuildPreviewSession();
        Assert.Equal((false, "Somebody Else"), (preview.IsSigned, preview.Physicist));

        // The report service itself reads a signed test again: what is on the screen can't get into it.
        Assert.Equal(before, await ExportTextAsync(editor, editor.BuildSession(TestSession.Complete)));
    }

    [AvaloniaFact]
    public async Task A_session_without_a_template_version_exports_the_Standard_template()
    {
        PublishedTemplate();
        var (editor, session) = DialogSession(_db, null);

        var text = await ExportTextAsync(editor, session);

        Assert.Null(session.TemplateVersionID);
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.DoesNotContain(Marker, text);
    }
}
