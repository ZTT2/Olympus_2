using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Services;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>
    ///     The designer dialogs that follow the shared anatomy. Not listed, on purpose: FormulaDialogView (it stretches with
    ///     the window instead of using a DialogWidth token), LeaveScreenView and ExistingFilesView (confirm prompts with two
    ///     real choices, so no DialogFooter), PublishSuiteView (a full screen hosted by the Test Suites page, not a dialog
    ///     card) and InputPageEntryView (a control inside the session editor, not a dialog). TryDraftView left this table when Try
    ///     draft on unit became a side sheet (TST-09; SuiteToolbarTests and TryDraftTests check the sheet).
    /// </summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchDesignerDialogs = new()
    {
        [typeof(NewTestPatternView)] = _ => new NewTestPatternViewModel(new DialogManager(), ["General"], [], test => { }),
        [typeof(MeterImportPreviewView)] = _ =>
        {
            var table = MeterImportFixture.Table();
            return new MeterImportPreviewViewModel("kvp\n70", table, new MeterImportFixture.Cells(table));
        },
        // A draft template version needs the report template tables (they come with the suites upgrade) and an administrator.
        [typeof(PublishTemplateView)] = db =>
        {
            DatabaseSchema.EnsureCreated(true);
            db.SkipAdminPasswordChange();
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var template = ReportTemplateManager.CreateTemplate("Anatomy", "Any", null);
            var draft = ReportTemplateManager.CreateDraft(template.Id, null);
            return new PublishTemplateViewModel(new DialogManager(), draft.Id);
        },
    };
}
