using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Read First (CBT.12): a CBT item linked to a test, read in the testing dialog without leaving it. A text shows in full (Markdown,
/// or Typst as pages); any other kind shows its description, and Open on the CBT Page goes to it (the testing work is autosaved).
/// </summary>
public sealed partial class CbtReadFirstViewModel : ObservableObject
{
    private readonly DialogManager _dialog;
    private readonly CbtNode _node;

    public CbtReadFirstViewModel(DialogManager dialog, CbtNode node)
    {
        _dialog = dialog;
        _node = node;
        if (node.Kind == CbtKinds.Text && !node.IsTypst) Blocks = CbtMarkdown.Parse(node.Body);
        else if (node.IsTypst)
        {
            var files = CbtLibrary.GetAll().Where(a => a.IsAttachment && a.ParentId == node.Id && a.ResolvedFile is not null)
                .Select(a => (Path.GetFileName(a.FilePath!), a.ResolvedFile!)).ToList();
            Pages = TypstRenderer.Render(node.Body, files).Pages.Select(CbtItemViewModel.Decode).Where(b => b is not null).Select(b => b!).ToList();
        }
        else Description = string.IsNullOrWhiteSpace(node.Body) ? "Open it on the CBT page to watch, listen or read it." : node.Body.Trim();
    }

    public string Title => "Read First";
    public string Lead => _node.Title;
    public IReadOnlyList<CbtTextBlock> Blocks { get; } = [];
    public IReadOnlyList<Bitmap> Pages { get; } = [];
    public string? Description { get; }
    public bool HasDescription => Description is not null;

    /// <summary>Closes the reader and opens the item's page in the CBT library.</summary>
    [RelayCommand]
    private void OpenInLibrary()
    {
        _dialog.Close(this);
        var page = _node.ParentId is { } parent && CbtLibrary.Get(parent) is { IsSection: false } holder ? holder.ParentId : _node.ParentId;
        CbtNavigator.Open(_node.Library, page);
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
