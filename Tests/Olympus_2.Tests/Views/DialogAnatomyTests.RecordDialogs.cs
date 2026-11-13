using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The record dialogs (editors for instruments, dose reports, resources and reference models; the audit trail, release notes and document viewers).</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchRecordDialogs = new()
    {
        [typeof(InstrumentEditorView)] = _ => new InstrumentEditorViewModel(new DialogManager(), null),
        [typeof(DoseReportEditorView)] = db => new DoseReportEditorViewModel(new DialogManager(), db.AddSiteAndUnit().Site, [], null),
        [typeof(ResourceEditorView)] = _ => new ResourceEditorViewModel(new DialogManager(), ModalityGroup.CT, null),
        [typeof(ReferenceModelEditorView)] = _ => new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, null),
        [typeof(AuditLogView)] = _ => new AuditLogViewModel(new DialogManager()),
        [typeof(ReleaseNotesView)] = _ => new ReleaseNotesViewModel(new DialogManager(), 1, 1, "Release 1", []),
        [typeof(DocumentViewerView)] = _ => new DocumentViewerViewModel(new DialogManager(), "Survey", "survey.pdf"),
    };
}
