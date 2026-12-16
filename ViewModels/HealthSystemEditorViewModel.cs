using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A group as a choice in a dialog; <see cref="Id"/> is null for the line that names no group.</summary>
public sealed record SiteGroupPlace(int? Id, string Label, int Level = 1)
{
    public override string ToString() => Label;

    internal static IEnumerable<SiteGroupPlace> Of(HealthSystemTree tree, IEnumerable<HealthSystemNode> nodes) => nodes.Select(n => new SiteGroupPlace(n.System.Id, tree.LabelOf(n), n.Level));
}

/// <summary>
/// Add or edit a site group: its name, picture, kind, the group it is in, a note and the sites directly in it. A site is in one group at most, so
/// a tick takes it out of the group it is in now; the list shows that group.
/// </summary>
public sealed partial class HealthSystemEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly HealthSystem? _system;
    private readonly HealthSystemAsOpened? _opened;

    /// <param name="parentId">For a new group: the group it goes in.</param>
    public HealthSystemEditorViewModel(DialogManager dialog, HealthSystem? system, int? parentId = null)
    {
        _dialog = dialog;
        _system = system;
        _name = system?.Name ?? string.Empty;
        _notes = system?.Notes ?? string.Empty;
        var tree = HealthSystemTree.Read();
        var parents = tree.Nodes.ToDictionary(n => n.System.Id, n => n.Parent?.System.Id);
        // Only the groups that can hold it: not itself, none of the groups in it, and none that would be too deep.
        Places = [new SiteGroupPlace(null, "No group: at the top"), .. SiteGroupPlace.Of(tree, tree.Nodes.Where(n => HealthSystemTree.Refusal(parents, system?.Id, n.System.Id) is null))];
        var place = system is null ? parentId : tree.Find(system.Id)?.Parent?.System.Id;
        _place = Places.FirstOrDefault(p => p.Id == place) ?? Places[0];
        _kind = system is null ? (_place.Id is null ? HealthSystems.Kinds[0] : HealthSystems.Kinds[1]) : system.Kind ?? string.Empty;
        Sites = new SiteTickList(tree, system is null ? [] : tree.OwnSites(system.Id), onlyLoose: system is null);
        if (system is null) return;
        _opened = new HealthSystemAsOpened(system, _place.Id, Sites.Ticked);
        Show(SiteGroupImages.Of(system.Id));
    }

    public string DialogTitle => _system is null ? "Add Site Group" : "Edit Site Group";

    public string Subtitle => "A group holds sites and other groups. Only staff see groups; a client account still sees only its own sites.";

    public string PrimaryText => _system is null ? "Add Site Group" : "Save";

    public SiteTickList Sites { get; }

    public IReadOnlyList<SiteGroupPlace> Places { get; }

    public IReadOnlyList<string> Kinds => HealthSystems.Kinds;

    public bool CanChoosePlace => Places.Count > 1;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string? _kind;
    [ObservableProperty] private SiteGroupPlace? _place;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>The picture as Save would keep it; null for none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPicture))] private Bitmap? _picture;

    public bool HasPicture => Picture is not null;

    /// <summary>What the user did to the picture; null when it stays as it is.</summary>
    private SiteGroupImageChange? _newPicture;

    private void Show(byte[]? png)
    {
        var old = Picture;
        Picture = png is not null && SiteGroupImageRules.Problem(png) is null ? ImageService.TryDecode(png) : null;
        old?.Dispose();
    }

    /// <summary>Takes a picture for the group: made small here, kept by Save. A file that can't be read leaves the picture as it is and says why.</summary>
    internal async Task UsePictureAsync(byte[] bytes, string name) => ValidationMessage = await AttemptAsync(async () =>
    {
        var png = await SiteGroupPicturePicker.MakeAsync(bytes, name);
        _newPicture = new SiteGroupImageChange(png);
        Show(png);
    }, "Could not read the picture.");

    [RelayCommand]
    private async Task SetPictureAsync()
    {
        (byte[] Bytes, string Name)? picked = null;
        ValidationMessage = await AttemptAsync(async () => picked = await SiteGroupPicturePicker.PickAsync(), "Could not read the picture.");
        if (picked is { } file) await UsePictureAsync(file.Bytes, file.Name);
    }

    /// <summary>Ctrl+V with a picture on the clipboard.</summary>
    [RelayCommand]
    private Task PasteImageAsync(PastedImage image) => UsePictureAsync(image.Png, image.FileName);

    /// <summary>A file dropped on the dialog.</summary>
    internal Task DropPictureAsync(string path) => TryReadAsync(path);

    private async Task TryReadAsync(string path)
    {
        byte[]? bytes = null;
        ValidationMessage = await AttemptAsync(async () => bytes = await File.ReadAllBytesAsync(path), "Could not read the picture.");
        if (bytes is not null) await UsePictureAsync(bytes, Path.GetFileName(path));
    }

    [RelayCommand]
    private void RemovePicture()
    {
        _newPicture = new SiteGroupImageChange(null);
        Show(null);
    }

    /// <summary>The saved group; null until then.</summary>
    public int? SavedId { get; private set; }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Attempt(() => SavedId = HealthSystems.Save(_system?.Id, Name, Notes, Sites.Ticked, Place?.Id, Kind?.Trim(), _opened, _newPicture), "Could not save the site group.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    public static void Open(DialogManager dialog, HealthSystem? system, Action<int> saved, int? parentId = null)
    {
        UnitTabDialogs.Ensure<Views.HealthSystemEditorView, HealthSystemEditorViewModel>(dialog);
        var editor = new HealthSystemEditorViewModel(dialog, system, parentId);
        dialog.CreateDialog(editor).Dismissible().WithSuccessCallback(_ =>
        {
            if (editor.SavedId is { } id) saved(id);
        }).Show();
    }
}
