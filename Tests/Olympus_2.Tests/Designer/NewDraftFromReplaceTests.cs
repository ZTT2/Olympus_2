using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// New Draft From... replacing an existing draft (WP-05, A23-04): the old draft is deleted and the new one inserted in one
/// transaction, so a failed insert leaves the old draft in place. One test per manager, through its list view model.
/// </summary>
public sealed class NewDraftFromReplaceTests : AdminDatabaseTests
{
    [Fact]
    public async Task A_suite_draft_stays_when_the_draft_replacing_it_cannot_be_inserted()
    {
        var vm = new SuiteListViewModel { Confirm = (_, _) => Task.FromResult(true) };
        vm.SelectedSuite = vm.Suites.First(s => s.Modality == "CT");
        var suiteId = vm.SelectedSuite!.Id;
        var published = SuiteManager.GetLatestPublished(suiteId)!;
        var oldDraft = SuiteManager.CreateDraft(suiteId, null);
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.Id == published.Id);

        DeleteChecks.Run(_db, "CREATE TRIGGER block_draft BEFORE INSERT ON TestSuiteVersions BEGIN SELECT RAISE(ABORT, 'blocked'); END");
        await vm.NewDraftFromCommand.ExecuteAsync(null);
        Assert.Equal(oldDraft.Id, SuiteManager.GetDraft(suiteId)?.Id);     // before WP-05: deleted, and nothing in its place
        DeleteChecks.Run(_db, "DROP TRIGGER block_draft");

        vm.SelectedVersion = vm.Versions.First(v => v.Version.Id == published.Id);
        await vm.NewDraftFromCommand.ExecuteAsync(null);
        var replaced = SuiteManager.GetDraft(suiteId)!;
        Assert.NotEqual(oldDraft.Id, replaced.Id);
        Assert.Equal(published.Id, replaced.BasedOnVersionId);
        Assert.Null(SuiteManager.GetVersion(oldDraft.Id));
    }

    [Fact]
    public async Task A_template_draft_stays_when_the_draft_replacing_it_cannot_be_inserted()
    {
        var vm = new TemplateListViewModel { Confirm = (_, _) => Task.FromResult(true) };
        var standard = vm.SelectedTemplate!;
        var version1 = ReportTemplateManager.GetStandardVersion1()!;
        var oldDraft = ReportTemplateManager.CreateDraft(standard.Id, null);
        vm.Reload();
        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == version1.Id);

        DeleteChecks.Run(_db, "CREATE TRIGGER block_draft BEFORE INSERT ON ReportTemplateVersions BEGIN SELECT RAISE(ABORT, 'blocked'); END");
        await vm.NewDraftFromCommand.ExecuteAsync(null);
        Assert.Equal(oldDraft.Id, Assert.Single(ReportTemplateManager.GetVersions(standard.Id), v => v.State == SuiteStates.Draft).Id);
        DeleteChecks.Run(_db, "DROP TRIGGER block_draft");

        vm.SelectedVersion = vm.Versions.Single(v => v.VersionId == version1.Id);
        await vm.NewDraftFromCommand.ExecuteAsync(null);
        var replaced = Assert.Single(ReportTemplateManager.GetVersions(standard.Id), v => v.State == SuiteStates.Draft);
        Assert.NotEqual(oldDraft.Id, replaced.Id);
        Assert.Equal(version1.Id, replaced.BasedOnVersionId);
    }
}
