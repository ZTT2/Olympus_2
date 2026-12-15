using System;
using System.Linq;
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
        _loadingShortcuts = true;
        PersonalShortcutsText = string.Join("\n", (w.Shortcuts ?? new()).OrderBy(p => p.Key).Select(p => $";{p.Key} {p.Value}"));
        _loadingShortcuts = false;
        _loadingWords = true;
        PersonalWordsText = string.Join("\n", (w.PersonalWords ?? new()).OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
        _loadingWords = false;
        _loadingWriting = false;
    }

    partial void OnSpellCheckOnChanged(bool value) => SaveWriting();
    partial void OnTermHintsOnChanged(bool value) => SaveWriting();
    partial void OnTextShortcutsOnChanged(bool value) => SaveWriting();

    private bool _loadingWords;

    /// <summary>Your own dictionary, one word per line (Q25). Words are added from the right-click menu of a marked word.</summary>
    [ObservableProperty] private string _personalWordsText = string.Empty;

    /// <summary>Why the spell check does nothing on this computer (no engine outside Windows), or null.</summary>
    public string? SpellCheckNote => OperatingSystem.IsWindows() ? null
        : "Spell check needs the English dictionary of Windows. It is not available on this system, so nothing is underlined.";

    partial void OnPersonalWordsTextChanged(string value)
    {
        if (_loadingWords) return;
        var w = UiScaleService.Settings.Writing ??= new WritingOptions();
        w.PersonalWords = value.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        UiScaleService.Save();
    }

    private bool _loadingShortcuts;

    /// <summary>Your own text shortcuts, one per line: ";word the text it becomes" (Q61).</summary>
    [ObservableProperty] private string _personalShortcutsText = string.Empty;

    /// <summary>Why a line of the shortcut list can't be used, or null.</summary>
    [ObservableProperty] private string? _personalShortcutsProblem;

    partial void OnPersonalShortcutsTextChanged(string value)
    {
        if (_loadingShortcuts) return;
        var parsed = ParseShortcuts(value, out var problem);
        PersonalShortcutsProblem = problem;
        if (problem is not null) return;
        var w = UiScaleService.Settings.Writing ??= new WritingOptions();
        w.Shortcuts = parsed;
        UiScaleService.Save();
    }

    /// <summary>The lines ";word text" (the ";" and a "=" between are optional) as a dictionary; <paramref name="problem"/> names the first bad line.</summary>
    internal static System.Collections.Generic.Dictionary<string, string> ParseShortcuts(string? text, out string? problem)
    {
        problem = null;
        var result = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim().TrimStart(';').Trim();
            if (line.Length == 0) continue;
            var cut = line.IndexOfAny([' ', '\t', '=']);
            var word = cut < 0 ? line : line[..cut];
            var body = cut < 0 ? "" : line[(cut + 1)..].Trim().TrimStart('=').Trim();
            if (!TextShortcuts.IsWord(word) || body.Length == 0)
            {
                problem = $"Write each shortcut as ;word and its text, for example ;nsf No significant findings. \"{raw.Trim()}\" can't be used.";
                return result;
            }
            result[word] = body;
        }
        return result;
    }

    private void SaveWriting()
    {
        if (_loadingWriting) return;
        var w = UiScaleService.Settings.Writing ?? new WritingOptions();
        UiScaleService.Settings.Writing = new WritingOptions
        {
            SpellCheck = SpellCheckOn, TermHints = TermHintsOn, TextShortcuts = TextShortcutsOn, Shortcuts = w.Shortcuts, PersonalWords = w.PersonalWords
        };
        UiScaleService.Save();
    }
}
