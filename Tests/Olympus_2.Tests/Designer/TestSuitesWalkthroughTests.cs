using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Designer;

/// <summary>The Stage A "done walkthrough" on the managers and view models (no UI): from a new test suite to an imported draft.</summary>
public sealed class TestSuitesWalkthroughTests : IDisposable
{
    private readonly TestDatabase _db;

    public TestSuitesWalkthroughTests()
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

    private SuiteVersion PublishDraft(int draftId, string note)
    {
        var dialog = new PublishSuiteViewModel(new DialogManager(), draftId) { ChangeNote = note };
        Assert.False(dialog.HasErrors);
        foreach (var w in dialog.Warnings) w.IsAcknowledged = true;
        dialog.PublishCommand.Execute(null);
        Assert.NotNull(dialog.PublishedVersionNumber);
        return SuiteManager.GetLatestPublished(SuiteManager.GetVersion(draftId)!.SuiteId)!;
    }

    [Fact]
    public async Task Create_edit_publish_release_pin_compare_export_import()
    {
        // 1. Create a test suite (a modality that has none; otherwise the seeded CT suite).
        var modality = Modalities.All.FirstOrDefault(m => SuiteManager.GetSuiteByModality(m) is null);
        var suite = modality is null ? SuiteManager.GetSuiteByModality("CT")! : SuiteManager.CreateSuite(modality, "Walkthrough suite", null);
        if (SuiteManager.GetDraft(suite.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        var firstDraft = SuiteManager.CreateDraft(suite.Id, null);

        // 2. Add two tests, the second with a cross-test result formula.
        var draft = new SuiteDraftViewModel(firstDraft.Id, SuiteDefinition.FromJson(firstDraft.Definition));
        draft.AddTestCommand.Execute(null);
        draft.AddTestCommand.Execute(null);
        Assert.Equal(2, draft.Definition.Tests.Count);
        var first = draft.Definition.Tests[0];
        var second = draft.Definition.Tests[1];
        first.Id = "alpha";
        first.Name = "Alpha";
        first.Inputs.Add(new SuiteInput { Id = "a", Label = "A reading", Nominal = 10 });
        first.Formula = "{a.average}";
        second.Id = "beta";
        second.Name = "Beta";
        second.Inputs.Add(new SuiteInput { Id = "b", Label = "B reading" });
        second.Formula = "{test.alpha.result} + {b.average}";
        first.Walkthrough.Steps.Add(Olympus_2.Models.Testing.WalkthroughStep.From("Take the reading."));
        second.Walkthrough.Steps.Add(Olympus_2.Models.Testing.WalkthroughStep.From("Take the second reading."));
        draft.MarkChanged();
        Assert.Equal(0, draft.ErrorCount);

        // 3. An override layer edit for one make.
        var scope = new ScopeViewModel(draft.Definition, draft.MarkChanged) { NewMake = "Siemens" };
        scope.AddLayerCommand.Execute(null);
        scope.SelectedTest = scope.Tests[0];
        scope.Editor!.Name = "Alpha (Siemens)";
        Assert.Single(Assert.Single(draft.Definition.Overrides).Ops);
        Assert.Equal("Alpha", draft.Definition.Find("alpha")!.Name);
        draft.SaveCommand.Execute(null);
        Assert.Equal(string.Empty, draft.SaveError);
        Assert.Equal(0, draft.ErrorCount);

        // 4. Publish.
        var v1 = PublishDraft(firstDraft.Id, "First version");
        Assert.Equal(SuiteStates.Published, v1.State);
        Assert.True(SuiteManager.IsHashValid(v1.Id));

        // 5. A second version to compare against.
        var secondDraft = SuiteManager.CreateDraft(suite.Id, v1.Id);
        var changed = SuiteDefinition.FromJson(secondDraft.Definition);
        changed.Find("beta")!.Name = "Beta renamed";
        SuiteManager.SaveDraft(secondDraft.Id, changed);
        var v2 = PublishDraft(secondDraft.Id, "Second version");
        Assert.NotEqual(v1.Id, v2.Id);

        // 6. Create a release, set it as the practice default and pin a user to it.
        var release = ReleaseManager.CreateDraftRelease("Walkthrough release", null, null);
        ReleaseManager.SaveDraftRelease(release.Id, release.Name, release.Notes, release.ReportTemplate,
            new[] { new ReleaseItem { Modality = suite.Modality, SuiteVersionId = v1.Id } });
        Assert.True(ReleaseManager.PublishRelease(release.Id).Published);
        Assert.True(ReleaseManager.SetPracticeDefault(release.Id, true).Changed);
        Assert.Equal(release.Id, ReleaseManager.DefaultRelease()!.Id);
        UserManager.AddUser(new User { Username = "walker", FirstName = "W", LastName = "K", AccessLevel = AccessLevels.Physicist }, "first-pass");
        var user = UserManager.GetUsers().Single(u => u.Username == "walker");
        ReleaseManager.SetPin(user.UserId!.Value, release.Id);
        Assert.Equal(release.Id, ReleaseManager.GetPin(user.UserId!.Value)!.ReleaseId);

        // 7. Diff against the other version.
        var list = new SuiteListViewModel();
        list.SelectedSuite = list.Suites.First(s => s.Id == suite.Id);
        list.SelectedVersion = list.Versions.First(v => v.Version.Id == v2.Id);
        list.CompareWith = list.Versions.First(v => v.Version.Id == v1.Id);
        list.Compare();
        Assert.NotNull(list.Diff);
        Assert.False(list.Diff!.IsEmpty);

        // 8. Export, then import the file as a draft.
        var path = Path.Combine(Path.GetTempPath(), $"walkthrough-{Guid.NewGuid():N}.json");
        try
        {
            list.PickSavePath = _ => Task.FromResult<string?>(path);
            list.PickOpenPath = () => Task.FromResult<string?>(path);
            list.Confirm = (_, _) => Task.FromResult(true);
            await list.ExportCommand.ExecuteAsync(null);
            Assert.True(File.Exists(path));
            await list.ImportCommand.ExecuteAsync(null);
            var imported = SuiteManager.GetDraft(suite.Id);
            Assert.NotNull(imported);
            Assert.Equal(2, SuiteDefinition.FromJson(imported!.Definition).Tests.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
