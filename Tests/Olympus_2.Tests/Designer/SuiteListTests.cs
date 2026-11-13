using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The suite list and version list view model: draft, delete, retire, export, import and compare.</summary>
public sealed class SuiteListTests : IDisposable
{
    private readonly TestDatabase _db;

    public SuiteListTests()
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

    private SuiteListViewModel Create(bool confirm = true)
    {
        var vm = new SuiteListViewModel() { Confirm = (_, _) => Task.FromResult(confirm) };
        vm.SelectedSuite = vm.Suites.First(s => s.Modality == "CT");
        return vm;
    }

    private SuiteVersion Published(int suiteId, SuiteDefinition? def = null)
    {
        var draft = SuiteManager.CreateDraft(suiteId, null);
        SuiteManager.SaveDraft(draft.Id, def ?? new SuiteDefinition());
        var result = SuiteManager.Publish(draft.Id, "First", Array.Empty<string>());
        // A definition passed in must really publish; without one the seeded version is the latest, as before.
        if (def is not null) Assert.True(result.Published, string.Join("; ", result.Problems.Select(p => p.Code + " " + p.Message)));
        return SuiteManager.GetLatestPublished(suiteId)!;
    }

    [Fact]
    public async Task NewDraftFrom_CopiesPublishedVersion_AndAsksBeforeReplacingDraft()
    {
        var vm = Create();
        var suiteId = vm.SelectedSuite!.Id;
        var published = Published(suiteId);
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.Id == published.Id);
        await vm.NewDraftFromCommand.ExecuteAsync(null);
        var draftId = SuiteManager.GetDraft(suiteId)!.Id;
        Assert.Equal(published.Id, SuiteManager.GetDraft(suiteId)!.BasedOnVersionId);

        vm.Confirm = (_, _) => Task.FromResult(false);
        vm.SelectedVersion = vm.Versions.First(v => v.Version.Id == published.Id);
        await vm.NewDraftFromCommand.ExecuteAsync(null);
        Assert.Equal(draftId, SuiteManager.GetDraft(suiteId)!.Id);
    }

    [Fact]
    public async Task DeleteDraft_RemovesDraft_AndIsNotOfferedForPublished()
    {
        var vm = Create();
        var suiteId = vm.SelectedSuite!.Id;
        Published(suiteId);
        SuiteManager.CreateDraft(suiteId, null);
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.State == SuiteStates.Published);
        Assert.False(vm.CanDeleteDraft);
        vm.SelectedVersion = vm.Versions.First(v => v.State == SuiteStates.Draft);
        Assert.True(vm.CanDeleteDraft);
        await vm.DeleteDraftCommand.ExecuteAsync(null);
        Assert.Null(SuiteManager.GetDraft(suiteId));
    }

    [Fact]
    public async Task Retire_RetiresPublishedVersion_OnlyWhenConfirmed()
    {
        var vm = Create(confirm: false);
        var published = Published(vm.SelectedSuite!.Id);
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.Id == published.Id);
        await vm.RetireCommand.ExecuteAsync(null);
        Assert.Equal(SuiteStates.Published, SuiteManager.GetVersion(published.Id)!.State);
        vm.Confirm = (_, _) => Task.FromResult(true);
        await vm.RetireCommand.ExecuteAsync(null);
        Assert.Equal(SuiteStates.Retired, SuiteManager.GetVersion(published.Id)!.State);
    }

    [Fact]
    public async Task ExportThenImport_RoundTripsAsDraft_AndBadFileImportsNothing()
    {
        var vm = Create();
        var suiteId = vm.SelectedSuite!.Id;
        var plain = new SuiteTest { Id = "t", Name = "T", Formula = "{a}", Inputs = { new SuiteInput { Id = "a", Label = "A" } }, Limits = new SuiteLimits { Min = "1", Max = "5" } };
        plain.Walkthrough.Steps.Add(Olympus_2.Models.Testing.WalkthroughStep.From("Do it."));
        var published = Published(suiteId, new SuiteDefinition { Tests = { plain } });
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.Id == published.Id);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".olympus-suite.json");
        try
        {
            vm.PickSavePath = _ => Task.FromResult<string?>(path);
            await vm.ExportCommand.ExecuteAsync(null);
            Assert.True(File.Exists(path));

            vm.PickOpenPath = () => Task.FromResult<string?>(path);
            await vm.ImportCommand.ExecuteAsync(null);
            Assert.True(SuiteManager.GetDraft(suiteId) != null, vm.Message);

            await File.WriteAllTextAsync(path, "{ not json", TestContext.Current.CancellationToken);
            SuiteManager.DeleteDraft(SuiteManager.GetDraft(suiteId)!.Id);
            await vm.ImportCommand.ExecuteAsync(null);
            Assert.Null(SuiteManager.GetDraft(suiteId));
            Assert.StartsWith("Nothing was imported", vm.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Export_embeds_the_step_pictures_and_import_stores_them_again()
    {
        var vm = Create();
        var suiteId = vm.SelectedSuite!.Id;
        var store = new Olympus_2.Services.ContentImageStore("TestSuites/images");
        using var bitmap = new SkiaSharp.SKBitmap(30, 20);
        bitmap.Erase(SkiaSharp.SKColors.Teal);
        using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        var stored = (await store.AddStoredAsync(data.ToArray(), TestContext.Current.CancellationToken))!;
        var test = new SuiteTest { Id = "t", Name = "T", Formula = "{a}", Inputs = { new SuiteInput { Id = "a", Label = "A" } }, Limits = new SuiteLimits { Min = "1", Max = "5" } };
        test.Walkthrough.Steps.Add(new Olympus_2.Models.Testing.WalkthroughStep { Text = "Look", Image = stored, Caption = "The panel" });
        var published = Published(suiteId, new SuiteDefinition { Tests = { test } });
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.Version.Id == published.Id);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".olympus-suite.json");
        try
        {
            vm.PickSavePath = _ => Task.FromResult<string?>(path);
            await vm.ExportCommand.ExecuteAsync(null);
            Assert.Contains("\"images\"", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));

            File.Delete(store.Resolve(stored)!);
            Assert.False(store.Exists(stored));
            vm.PickOpenPath = () => Task.FromResult<string?>(path);
            await vm.ImportCommand.ExecuteAsync(null);

            var draft = SuiteManager.GetDraft(suiteId);
            Assert.True(draft != null, vm.Message);
            Assert.True(store.Exists(stored));
            var step = SuiteDefinition.FromJson(draft!.Definition).Tests[0].Walkthrough.Steps[0];
            Assert.Equal(stored, step.Image);
            Assert.Equal("The panel", step.Caption);
        }
        finally
        {
            File.Delete(path);
            if (store.Resolve(stored) is { } file) File.Delete(file);
        }
    }

    [Fact]
    public void Compare_OpensDiffWithSummary_AndCloses()
    {
        var vm = Create();
        var suiteId = vm.SelectedSuite!.Id;
        var published = Published(suiteId);
        var draft = SuiteManager.CreateDraft(suiteId, published.Id);
        var def = SuiteDefinition.FromJson(draft.Definition);
        def.Equipment.Add("Dosimeter");
        SuiteManager.SaveDraft(draft.Id, def);
        vm.Reload();
        vm.SelectedVersion = vm.Versions.First(v => v.State == SuiteStates.Draft);
        vm.CompareWith = vm.Versions.First(v => v.State == SuiteStates.Published);
        Assert.True(vm.CanCompare);
        vm.Compare();
        Assert.NotNull(vm.Diff);
        Assert.False(vm.Diff!.IsEmpty);
        vm.CloseDiff();
        Assert.Null(vm.Diff);
    }
}
