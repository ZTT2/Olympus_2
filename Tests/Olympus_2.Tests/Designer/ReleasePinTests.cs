using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Designer;

/// <summary>The release pin picker on the Admin user editor (spec §5, §6): choices, saving through <see cref="ReleaseManager"/>, admin only.</summary>
public sealed class ReleasePinTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly ReleaseManager _releases = new();
    private readonly SuiteManager _suites = new();

    public ReleasePinTests()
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

    private Release PublishedRelease(string name)
    {
        var draft = _releases.CreateDraftRelease(name, null, null);
        var version = _suites.GetLatestPublished(_suites.GetSuiteByModality("CT")!.Id)!.Id;
        _releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = "CT", SuiteVersionId = version } });
        Assert.True(_releases.PublishRelease(draft.Id).Published);
        return _releases.GetRelease(draft.Id)!;
    }

    private static User AddUser(string name)
    {
        UserManager.AddUser(new User { Username = name, FirstName = "F", LastName = "L", AccessLevel = AccessLevels.Physicist }, "first-pass");
        return UserManager.GetUsers().Single(u => u.Username == name);
    }

    [Fact]
    public void Picker_lists_none_then_published_releases()
    {
        PublishedRelease("Pin A");
        var editor = new UserEditorViewModel(new DialogManager(), AddUser("pinuser1"));
        Assert.Equal(UserEditorViewModel.NoReleasePinText, editor.ReleasePinOptions[0]);
        Assert.Contains("Pin A", editor.ReleasePinOptions);
        Assert.Equal(UserEditorViewModel.NoReleasePinText, editor.ReleasePinName);
    }

    [Fact]
    public void Saving_a_choice_writes_the_pin_and_none_clears_it()
    {
        var release = PublishedRelease("Pin B");
        var user = AddUser("pinuser2");
        var editor = new UserEditorViewModel(new DialogManager(), user) { ReleasePinName = "Pin B" };
        editor.ApplyReleasePin(user.UserId!.Value);
        Assert.Equal(release.Id, _releases.GetPin(user.UserId!.Value)!.ReleaseId);

        var again = new UserEditorViewModel(new DialogManager(), user);
        Assert.Equal("Pin B", again.ReleasePinName);
        again.ReleasePinName = UserEditorViewModel.NoReleasePinText;
        again.ApplyReleasePin(user.UserId!.Value);
        Assert.Null(_releases.GetPin(user.UserId!.Value));
    }

    [Fact]
    public void A_non_administrator_cannot_see_or_save_a_pin()
    {
        PublishedRelease("Pin C");
        var user = AddUser("pinuser3");
        GlobalConfig.currentUser = user;
        var editor = new UserEditorViewModel(new DialogManager(), user);
        Assert.False(editor.CanPinRelease);
        Assert.Single(editor.ReleasePinOptions);
        editor.ReleasePinName = "Pin C";
        editor.ApplyReleasePin(user.UserId!.Value);
        Assert.Null(_releases.GetPin(user.UserId!.Value));
    }
}
