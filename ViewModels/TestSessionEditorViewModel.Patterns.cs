using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Monitor display patterns (B3.04) from a monitors test: show a pattern full screen and write the answer into its input pages.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The Monitor Display Patterns… menu item: the session has a pattern or uniformity table and can be edited.</summary>
    public bool HasDisplayPatterns => CanEdit && !IsSigned && DisplayPatterns.CanFill(InputPages.Select(p => p.Definition));

    [RelayCommand]
    private void OpenDisplayPatterns()
    {
        InnerDialog.Register<Views.DisplayPatternsView, DisplayPatternsViewModel>();
        InnerDialog.CreateDialog(new DisplayPatternsViewModel(InnerDialog, ApplyPatternAnswer)).Dismissible().Show();
    }

    /// <summary>Writes a Pass into the empty cells (nothing typed yet, or the N/A default) of the rows the pattern's question covers; returns how many it wrote. Typed answers are never replaced.</summary>
    internal int ApplyPatternAnswer(DisplayPattern pattern, PatternAnswer answer, int monitor)
    {
        var written = 0;
        foreach (var page in InputPages)
        {
            var keys = DisplayPatterns.Fill([page.Definition], pattern, answer, monitor).Where(p => page.KnownKey(p.Key) && IsEmpty(page, p.Key))
                .ToDictionary(p => p.Key, p => p.Value);
            if (keys.Count == 0) continue;
            page.Replace(keys);
            written += keys.Count;
        }

        return written;
    }

    internal static bool IsEmpty(InputPageViewModel page, string key)
    {
        if (!Models.Testing.Suites.PageKeys.TryParse(key, out var k) || k.Row is not { } row) return false;
        var stored = page.Tables.FirstOrDefault(t => t.Definition.Id == k.Table)?.Stored(row, k.Column!);
        return string.IsNullOrEmpty(stored) || stored == "N/A";
    }
}
