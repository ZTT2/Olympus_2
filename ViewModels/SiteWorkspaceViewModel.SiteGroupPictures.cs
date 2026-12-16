using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>Set Picture… and Remove Picture on a site group's line, rail button or card (D378). Every place that shows the group takes the new picture by itself.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    private const string GroupPictureTitle = "Site group";

    [RelayCommand]
    private async Task SetGroupPictureAsync(string? key)
    {
        if (_tree?.Groups.FindKey(key)?.System is not { } group) return;
        byte[]? png = null;
        var read = await TryAsync(GroupPictureTitle, async () =>
        {
            if (await SiteGroupPicturePicker.PickAsync() is { } file) png = await SiteGroupPicturePicker.MakeAsync(file.Bytes, file.Name);
        }, failure: "Could not read the picture.");
        if (read && png is not null) ChangeGroupPicture(group, png, $"Set the picture of {group.Name}");
    }

    [RelayCommand]
    private void RemoveGroupPicture(string? key)
    {
        if (_tree?.Groups.FindKey(key)?.System is { } group) ChangeGroupPicture(group, null, $"Removed the picture of {group.Name}");
    }

    private void ChangeGroupPicture(HealthSystem group, byte[]? png, string done)
    {
        byte[]? before = null;
        DoWithUndo(GroupPictureTitle, done, () =>
        {
            before = SiteGroupImages.Of(group.Id);
            SiteGroupImages.Set(group.Id, png);
        }, () => SiteGroupImages.Set(group.Id, before), () => { }, "Could not change the picture.");
    }
}
