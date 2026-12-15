using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Read Back (Q49, Ctrl+R): the section on screen says its entered values aloud, so they can be checked by ear.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The voice (tests replace it).</summary>
    internal ReadAloud Reader { get; set; } = ReadAloud.Current;

    /// <summary>The entered values of the tests on screen (the section shown, or all tests), as lines to say. Tests marked Not performed are left out.</summary>
    internal IEnumerable<ReadbackLine> ReadbackLines() =>
        VisibleTests.Where(t => !t.NotPerformed)
            .SelectMany(t => t.Inputs.Select(i => new ReadbackLine(t.Name, i.Label, i.Unit, i.Readings.Select(r => r.Value ?? "").ToList())));

    /// <summary>What Read Back would say now.</summary>
    internal string ReadbackText() => ReadingReadback.Say(ReadbackLines());

    /// <summary>Says the values aloud; pressed again while it speaks, stops. Says so when the voice has not been downloaded (it never downloads it).</summary>
    [RelayCommand]
    private async Task ReadBack()
    {
        if (Reader.IsSpeaking)
        {
            Reader.Stop();
            return;
        }

        if (!Reader.IsAvailable)
        {
            ValidationMessage = ReadAloud.Missing;
            return;
        }

        var where = HasGroupTabs && SelectedGroup is { } group ? group.Name : "this test";
        ValidationMessage = $"Reading back the values of {where}. Press Ctrl+R again to stop.";
        await Reader.SpeakAsync(ReadbackText());
    }
}
