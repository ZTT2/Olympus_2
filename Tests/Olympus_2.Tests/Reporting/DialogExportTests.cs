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

namespace Olympus_2.Tests.Reporting;

/// <summary>The testing dialog's export: it goes through the template entry point, uses the stamped template version and always makes a client copy.</summary>
public sealed class DialogExportTests : IDisposable
{
    private const string Marker = "ZEBRA-DIALOG-MARKER";
    private const string InternalMarker = "QUOKKA-INTERNAL-MARKER";

    private readonly TestDatabase _db;
    private readonly ReportTemplateManager _manager = new();

    public DialogExportTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static ReportBlock Text(string id, string text, string? tag = null)
    {
        var block = new ReportBlock { Type = "text", Id = id, Props = new JsonObject { ["text"] = text } };
        if (tag is not null) block.Tags.Add(tag);
        return block;
    }

    private int PublishedTemplate()
    {
        var template = _manager.CreateTemplate("Dialog export", "Any", null);
        var draft = _manager.CreateDraft(template.Id, null);
        var layout = new ReportLayout();
        layout.Body.Add(Text("b1", Marker));
        layout.Body.Add(Text("b2", InternalMarker, "internal"));
        _manager.SaveDraft(draft.Id, layout);
        Assert.True(_manager.Publish(draft.Id, "Setup").Published);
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
