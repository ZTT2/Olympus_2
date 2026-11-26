using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>The release pin picker on the Admin user editor (spec §5, §6): choices, saving through the editor's Save (<see cref="UserManager.SaveAccount"/>), admin only.</summary>
public sealed class ReleasePinTests : AdminDatabaseTests
{
    private Release PublishedRelease(string name)
    {
        var draft = ReleaseManager.CreateDraftRelease(name, null, null);
        var version = SuiteManager.GetLatestPublished(SuiteManager.GetSuiteByModality("CT")!.Id)!.Id;
        ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = "CT", SuiteVersionId = version } });
        Assert.True(ReleaseManager.PublishRelease(draft.Id).Published);
        return ReleaseManager.GetRelease(draft.Id)!;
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

    [AvaloniaFact]
    public void Saving_a_choice_writes_the_pin_and_none_clears_it()
    {
        var release = PublishedRelease("Pin B");
        var user = AddUser("pinuser2");
        var editor = new UserEditorViewModel(new DialogManager(), user) { ReleasePinName = "Pin B" };
        editor.SaveCommand.Execute(null);
        Assert.Null(editor.ValidationMessage);
        Assert.Equal(release.Id, ReleaseManager.GetPin(user.UserId!.Value)!.ReleaseId);

        var again = new UserEditorViewModel(new DialogManager(), user);
        Assert.Equal("Pin B", again.ReleasePinName);
        again.ReleasePinName = UserEditorViewModel.NoReleasePinText;
        again.SaveCommand.Execute(null);
        Assert.Null(again.ValidationMessage);
        Assert.Null(ReleaseManager.GetPin(user.UserId!.Value));
    }

    [AvaloniaFact]
    public void A_non_administrator_cannot_see_or_save_a_pin()
    {
        PublishedRelease("Pin C");
        var user = AddUser("pinuser3");
        GlobalConfig.currentUser = user;
        var editor = new UserEditorViewModel(new DialogManager(), user);
        Assert.False(editor.CanPinRelease);
        Assert.Single(editor.ReleasePinOptions);
        editor.ReleasePinName = "Pin C";
        editor.SaveCommand.Execute(null);
        Assert.NotNull(editor.ValidationMessage);                       // the account editor saves for administrators only
        Assert.Null(ReleaseManager.GetPin(user.UserId!.Value));
    }
}
