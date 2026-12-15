using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// Q57: when repeated readings spread more than the test allows, the card says so at once and, where the test can take another
// reading, offers to go to the spare reading box.
public partial class TestEntryViewModel
{
    private ScatterKind ScatterKindNow => RepeatScatter.KindOf(SuiteTest);

    /// <summary>The test judges the scatter of its repeats and they spread more than its maximum.</summary>
    public bool ScatterTooWide => RepeatScatter.IsTooWide(SuiteTest, Status, Evaluation.Value, CurrentLimits.Max);

    /// <summary>"The repeats spread more than this test allows (CV 3.4 %, limit 2 %)."</summary>
    public string ScatterText => ScatterTooWide
        ? RepeatScatter.Message(ScatterKindNow, ResultText,
            $"{TestFormat.Number(CurrentLimits.Max, Definition.Decimals)} {Definition.ResultUnit}".Trim())
        : string.Empty;

    // The spare box exists only where the test takes "as many readings as entered" (rule n): its multi-reading input then always
    // shows one empty box after the last reading. A fixed count cannot take another reading, so the card only says it.
    private TestInputViewModel? SpareInput => Inputs.FirstOrDefault(i => i.IsOpenEnded);

    /// <summary>The card offers to go to the spare reading box.</summary>
    public bool CanTakeAnotherReading => ScatterTooWide && CanEdit && SpareInput?.FirstEmptyReading() is not null;

    /// <summary>Takes the cursor to the spare reading box.</summary>
    [RelayCommand]
    private void TakeAnotherReading()
    {
        if (SpareInput?.FirstEmptyReading() is { } spare) Owner.FocusReading(spare);
    }
}
