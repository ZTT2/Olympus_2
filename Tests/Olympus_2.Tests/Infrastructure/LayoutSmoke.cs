using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
/// Opens what a shown headless window holds and runs its layout: every visible tab bar (<see cref="TabControl"/>) and every
/// filter bar's view switch (<see cref="FilterBar"/> view modes) is switched through each of its choices, and the tab bars and
/// view switches that a choice reveals are switched through in turn. An exception thrown by a step, or one that reaches the
/// dispatcher's unhandled path while the window settles (a layout loop, a bad resource in a template), is recorded as a failure.
/// </summary>
internal static class LayoutSmoke
{
    /// <summary>How deep revealed tab bars are followed (a tab bar inside a tab inside a tab).</summary>
    private const int MaxDepth = 3;

    /// <summary>Runs <paramref name="step"/> and lets the window settle; returns the failure, or null.</summary>
    public static string? Step(Window window, Action step, int settleMilliseconds = 500)
    {
        Exception? unhandled = null;
        void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e)
        {
            unhandled ??= e.Exception;
            e.Handled = true;
        }

        Dispatcher.UIThread.UnhandledException += OnUnhandled;
        try
        {
            step();
            HeadlessSettle.Window(window, maxMilliseconds: settleMilliseconds);
            window.UpdateLayout();
        }
        catch (Exception e)
        {
            unhandled ??= e;
        }
        finally
        {
            Dispatcher.UIThread.UnhandledException -= OnUnhandled;
        }

        return unhandled is null ? null : $"{unhandled.GetType().Name}: {unhandled.Message}";
    }

    /// <summary>Switches through every visible tab bar and view switch in <paramref name="window"/>; adds each failure to <paramref name="failures"/>.
    /// Returns the number of tab bars and view switches it went through.</summary>
    public static int Exercise(Window window, string label, List<string> failures)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Exercise(window, label, failures, seen, 0);
        return seen.Count;
    }

    private static void Exercise(Window window, string label, List<string> failures, HashSet<object> seen, int depth)
    {
        if (depth > MaxDepth) return;
        foreach (var tabs in Visible<TabControl>(window).Where(t => t.ItemCount > 1 && seen.Add(t)).ToList())
        {
            var first = tabs.SelectedIndex;
            for (var i = 0; i < tabs.ItemCount; i++)
            {
                var index = i;
                var name = $"{label} › {Header(tabs, index)}";
                if (Step(window, () => tabs.SelectedIndex = index) is { } failure) failures.Add($"{name}: {failure}");
                else Exercise(window, name, failures, seen, depth + 1);
            }

            Step(window, () => tabs.SelectedIndex = first);
        }

        foreach (var state in Visible<FilterBar>(window).Select(b => b.State).OfType<Olympus_2.ViewModels.FilterBarState>()
                     .Where(s => s.ViewModes.Count > 1 && seen.Add(s)).ToList())
        {
            var first = state.ViewMode;
            foreach (var mode in state.ViewModes.Select(m => m.Name).ToList())
            {
                var name = $"{label} › {mode}";
                if (Step(window, () => state.ViewMode = mode) is { } failure) failures.Add($"{name}: {failure}");
                else Exercise(window, name, failures, seen, depth + 1);
            }

            Step(window, () => state.ViewMode = first);
        }

        // Segmented switches (RadioButton.Segment): one group per GroupName, or per panel when the buttons have none.
        var groups = Visible<RadioButton>(window).Where(r => r.Classes.Contains("Segment") && r.IsEnabled)
            .GroupBy(r => (object?)r.GroupName ?? r.Parent).Where(g => g.Key is not null && g.Count() > 1 && seen.Add(g.Key)).ToList();
        foreach (var group in groups)
        {
            var buttons = group.ToList();
            var first = buttons.FirstOrDefault(b => b.IsChecked == true);
            foreach (var button in buttons)
            {
                var name = $"{label} › {button.Content}";
                if (Step(window, () => button.IsChecked = true) is { } failure) failures.Add($"{name}: {failure}");
                else Exercise(window, name, failures, seen, depth + 1);
            }

            if (first is not null) Step(window, () => first.IsChecked = true);
        }
    }

    private static IEnumerable<T> Visible<T>(Window window) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);

    private static string Header(TabControl tabs, int index) =>
        (tabs.ContainerFromIndex(index) as TabItem)?.Header?.ToString() is { Length: > 0 } header ? header : $"tab {index + 1}";
}
