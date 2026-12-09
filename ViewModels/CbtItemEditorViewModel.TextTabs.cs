using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// A text's Source and Preview as tabs (CBT-06, S6): Preview alone, Source alone, or Side by Side (the source beside the preview,
/// as Edit Source showed it before). <see cref="IsSourceOpen"/> stays the source's state: opening the source from Preview (a new
/// text, Typst errors) goes to Side by Side, so the preview stays in view.
/// </summary>
public partial class CbtItemEditorViewModel
{
    public const int PreviewTab = 0, SourceTab = 1, SideBySideTab = 2;

    /// <summary>The text's tab: <see cref="PreviewTab"/>, <see cref="SourceTab"/> or <see cref="SideBySideTab"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreviewOpen))]
    private int _textTab;

    /// <summary>The preview shows (every tab but Source).</summary>
    public bool IsPreviewOpen => TextTab != SourceTab;

    partial void OnTextTabChanged(int value) => IsSourceOpen = value != PreviewTab;

    partial void OnIsSourceOpenChanged(bool value)
    {
        if (!value) TextTab = PreviewTab;
        else if (TextTab == PreviewTab) TextTab = SideBySideTab;
    }
}
