using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Help;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The user guide viewer (glossary: User guide): one guide file of docs/user-guide shown as formatted text (the CBT text view),
/// scrolled to the section of the link when it has one. Opened by F1 (<see cref="HomeViewModel.ShowUserGuide"/>). Read-only.
/// </summary>
public sealed partial class UserGuideViewModel : ViewModelBase
{
    /// <summary>What the viewer shows for a guide that is not in this build.</summary>
    public const string MissingText = "This guide is not included in this copy of Olympus.";

    private readonly DialogManager _dialog;

    /// <summary>Reads the guide of <paramref name="link"/> (embedded in the app) and finds its section.</summary>
    public UserGuideViewModel(DialogManager dialog, UserGuideLink link)
    {
        _dialog = dialog;
        Link = link;
        var markdown = UserGuide.Load(link.File);
        Blocks = markdown is null ? CbtMarkdown.Parse(MissingText) : CbtMarkdown.Parse(UserGuide.ForViewer(markdown));
        var first = Blocks.FirstOrDefault();
        Title = first is { Kind: CbtTextBlockKind.Heading1 } ? $"User guide: {Text(first)}" : "User guide";
        AnchorIndex = UserGuide.IndexOfAnchor(Blocks, link.Anchor);
        Lead = AnchorIndex >= 0 ? $"Section: {Text(Blocks[AnchorIndex])}" : "F1 opens the guide of the page you are on";
    }

    private static string Text(CbtTextBlock block) => string.Concat(block.Spans.Select(s => s.Text));

    /// <summary>The guide file and section shown.</summary>
    public UserGuideLink Link { get; }

    /// <summary>"User guide: Equipment Manager" (the guide's first heading).</summary>
    public string Title { get; }

    /// <summary>The section scrolled to, or a reminder of F1.</summary>
    public string Lead { get; }

    /// <summary>The guide as formatted blocks.</summary>
    public IReadOnlyList<CbtTextBlock> Blocks { get; }

    /// <summary>The block of the link's section (the view scrolls to it), or -1 for the top.</summary>
    public int AnchorIndex { get; }

    /// <summary>True once the viewer has been closed.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>The dialog was dismissed (a click beside it).</summary>
    internal void Dismissed() => IsClosed = true;

    [RelayCommand]
    private void Close()
    {
        IsClosed = true;
        _dialog.Close(this);
    }

    /// <summary>A web link in the guide opens in the browser.</summary>
    [RelayCommand]
    private async Task OpenLink(string? url)
    {
        if (!await LauncherService.OpenUrlAsync(null, url)) NotifyUser("User guide", "The web address could not be opened.", success: false);
    }
}

/// <summary>
/// The keyboard shortcuts list (glossary: Keyboard shortcuts), opened by Ctrl+/: every shortcut of <see cref="KeyboardShortcuts"/>
/// grouped by area. Read-only.
/// </summary>
public sealed partial class KeyboardShortcutsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public KeyboardShortcutsViewModel(DialogManager dialog) => _dialog = dialog;

    public string Title => "Keyboard shortcuts";

    public string Lead => "On a Mac, use Cmd for Ctrl. F1 opens the user guide of the page you are on.";

    /// <summary>The shortcuts by area.</summary>
    public IReadOnlyList<KeyboardShortcutGroup> Groups { get; } = KeyboardShortcuts.Groups();

    /// <summary>True once the list has been closed.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>The dialog was dismissed (a click beside it).</summary>
    internal void Dismissed() => IsClosed = true;

    [RelayCommand]
    private void Close()
    {
        IsClosed = true;
        _dialog.Close(this);
    }
}
