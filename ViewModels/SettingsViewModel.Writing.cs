using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Writing aids (this computer): the switches for spell check (Q25), physics term hints (Q60) and text shortcuts (Q61).
/// Applied and saved as soon as they change.
/// </summary>
public partial class SettingsViewModel
{
    public const string WritingSection = "writing";

    public bool IsWritingShown => CurrentSection?.Key == WritingSection;

    private bool _loadingWriting;

    [ObservableProperty] private bool _spellCheckOn = true;
    [ObservableProperty] private bool _termHintsOn = true;
    [ObservableProperty] private bool _textShortcutsOn = true;

    private void LoadWriting()
    {
        _loadingWriting = true;
        var w = UiScaleService.Settings.Writing ?? new WritingOptions();
        (SpellCheckOn, TermHintsOn, TextShortcutsOn) = (w.SpellCheck, w.TermHints, w.TextShortcuts);
        _loadingWriting = false;
    }

    partial void OnSpellCheckOnChanged(bool value) => SaveWriting();
    partial void OnTermHintsOnChanged(bool value) => SaveWriting();
    partial void OnTextShortcutsOnChanged(bool value) => SaveWriting();

    private void SaveWriting()
    {
        if (_loadingWriting) return;
        UiScaleService.Settings.Writing = new WritingOptions { SpellCheck = SpellCheckOn, TermHints = TermHintsOn, TextShortcuts = TextShortcutsOn };
        UiScaleService.Save();
    }
}
