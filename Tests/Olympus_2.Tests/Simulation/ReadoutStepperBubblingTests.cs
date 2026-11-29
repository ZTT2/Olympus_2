using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Simulation;

/// <summary>A03-14 (WP-75): a read-only ReadoutStepper lets the movement keys bubble to its parent; an editable one keeps them.</summary>
public class ReadoutStepperBubblingTests
{
    private static readonly (Key Key, PhysicalKey Physical)[] Movement =
    [
        (Key.Up, PhysicalKey.ArrowUp), (Key.Down, PhysicalKey.ArrowDown), (Key.Left, PhysicalKey.ArrowLeft), (Key.Right, PhysicalKey.ArrowRight),
        (Key.PageUp, PhysicalKey.PageUp), (Key.PageDown, PhysicalKey.PageDown), (Key.Home, PhysicalKey.Home), (Key.End, PhysicalKey.End),
    ];

    private static List<Key> KeysSeenByParent(bool readOnly)
    {
        var stepper = new ReadoutStepper { Label = "kV", Minimum = 70, Maximum = 150, SmallChange = 10, Value = 120, IsReadOnly = readOnly };
        var parent = new StackPanel { Children = { stepper } };
        var seen = new List<Key>();
        parent.AddHandler(InputElement.KeyDownEvent, (_, e) => seen.Add(e.Key));   // not called for a handled event
        var window = TestWindows.Show(parent, 400, 300);
        try
        {
            stepper.Focus();
            Dispatcher.UIThread.RunJobs();
            foreach (var (key, physical) in Movement)
            {
                window.KeyPress(key, RawInputModifiers.None, physical, null);
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally { window.Close(); }
        return seen;
    }

    [AvaloniaFact]
    public void A_read_only_stepper_lets_arrow_page_home_and_end_keys_reach_its_parent()
    {
        Assert.Equal(Movement.Select(m => m.Key), KeysSeenByParent(readOnly: true));
    }

    [AvaloniaFact]
    public void An_editable_stepper_still_keeps_those_keys()
    {
        Assert.Empty(KeysSeenByParent(readOnly: false));
    }
}
