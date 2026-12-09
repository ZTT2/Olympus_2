using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     Accessible names (<see cref="AccessibleNames" />): icon buttons are named by their tooltip, inputs by their ShadUI
///     label, else the FieldLabel next to them, else their placeholder, and a name set in XAML or code is never
///     overwritten.
/// </summary>
public class AccessibleNameTests
{
    // inputs with no visible label; phases 3–4 give each one a label — this number may only go down.
    // 33 since redesign C1 stage 1: TestEditorScroll hosts the identity, input and calculation panels again (the same inputs, counted twice).
    private const int UnlabelledInputsBaseline = 33;

    private static Button IconButton(string? tip = null)
    {
        AccessibleNames.Register();
        var button = new Button { Content = new Border() };
        button.Classes.Add("IconButton");
        if (tip is not null) ToolTip.SetTip(button, tip);
        return button;
    }

    [AvaloniaFact]
    public void An_icon_button_is_named_by_its_tooltip_and_follows_it()
    {
        var button = IconButton("Delete unit");
        Assert.Equal("Delete unit", AutomationProperties.GetName(button));

        ToolTip.SetTip(button, "Delete site");
        Assert.Equal("Delete site", AutomationProperties.GetName(button));

        ToolTip.SetTip(button, null);
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(button)));
    }

    [AvaloniaFact]
    public void A_tooltip_that_is_not_text_gives_no_name()
    {
        var button = IconButton();
        ToolTip.SetTip(button, new TextBlock { Text = "Rich tip" });
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(button)));
    }

    [AvaloniaFact]
    public void A_button_with_text_content_keeps_its_text_as_its_name()
    {
        AccessibleNames.Register();
        var button = new Button();
        ToolTip.SetTip(button, "Saves the unit");
        Assert.Equal("Saves the unit", AutomationProperties.GetName(button));

        button.Content = "Save";
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(button)));
    }

    [AvaloniaFact]
    public void An_explicit_name_set_before_the_tooltip_is_kept()
    {
        var button = IconButton();
        AutomationProperties.SetName(button, "Remove");
        ToolTip.SetTip(button, "Delete unit");
        Assert.Equal("Remove", AutomationProperties.GetName(button));
    }

    [AvaloniaFact]
    public void An_explicit_name_set_after_the_tooltip_is_kept_when_the_tooltip_changes()
    {
        var button = IconButton("Delete unit");
        AutomationProperties.SetName(button, "Remove");
        ToolTip.SetTip(button, "Delete site");
        Assert.Equal("Remove", AutomationProperties.GetName(button));

        ToolTip.SetTip(button, null);
        Assert.Equal("Remove", AutomationProperties.GetName(button));
    }

    [AvaloniaFact]
    public void An_input_is_named_by_its_label()
    {
        AccessibleNames.Register();
        var box = new TextBox();
        ControlAssist.SetLabel(box, "Serial number");
        Assert.Equal("Serial number", AutomationProperties.GetName(box));

        var combo = new ComboBox();
        ControlAssist.SetLabel(combo, "Modality");
        Assert.Equal("Modality", AutomationProperties.GetName(combo));
    }

    [AvaloniaFact]
    public void An_input_without_a_label_is_named_by_its_placeholder()
    {
        AccessibleNames.Register();
        var box = new TextBox { PlaceholderText = "Filter units" };
        Assert.Equal("Filter units", AutomationProperties.GetName(box));

        var number = new NumericUpDown { PlaceholderText = "Distance" };
        Assert.Equal("Distance", AutomationProperties.GetName(number));

        box.PlaceholderText = null;
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(box)));
    }

    [AvaloniaFact]
    public void The_label_beats_the_placeholder_in_either_order()
    {
        AccessibleNames.Register();
        var first = new TextBox { PlaceholderText = "e.g. 120" };
        ControlAssist.SetLabel(first, "Tube voltage");
        Assert.Equal("Tube voltage", AutomationProperties.GetName(first));

        var second = new TextBox();
        ControlAssist.SetLabel(second, "Tube voltage");
        second.PlaceholderText = "e.g. 120";
        Assert.Equal("Tube voltage", AutomationProperties.GetName(second));
    }

    [AvaloniaFact]
    public void An_explicit_input_name_beats_the_label()
    {
        AccessibleNames.Register();
        var box = new TextBox();
        AutomationProperties.SetName(box, "Reading 1");
        ControlAssist.SetLabel(box, "Readings");
        box.PlaceholderText = "kV";
        Assert.Equal("Reading 1", AutomationProperties.GetName(box));
    }

    private static TextBlock FieldLabel(string text, int row = 0, int column = 0)
    {
        var label = new TextBlock { Text = text };
        label.Classes.Add("FieldLabel");
        Grid.SetRow(label, row);
        Grid.SetColumn(label, column);
        return label;
    }

    private static T At<T>(T control, int row, int column) where T : Control
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        return control;
    }

    [AvaloniaFact]
    public void An_input_in_a_stack_is_named_by_the_field_label_before_it_without_the_required_star()
    {
        AccessibleNames.Register();
        var serial = new TextBox();
        var second = new TextBox();
        var panel = new StackPanel { Children = { FieldLabel("Serial number *"), serial, second } };
        AccessibleNames.Refresh(panel);

        Assert.Equal("Serial number", AutomationProperties.GetName(serial));
        // The label belongs to the first box: another input sits between it and the second.
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(second)));
    }

    [AvaloniaFact]
    public void A_trailing_colon_or_star_is_not_part_of_the_name()
    {
        AccessibleNames.Register();
        var notes = new TextBox();
        var room = new ComboBox();
        AccessibleNames.Refresh(new StackPanel { Children = { FieldLabel("Notes:"), notes, FieldLabel("Room*"), room } });

        Assert.Equal("Notes", AutomationProperties.GetName(notes));
        Assert.Equal("Room", AutomationProperties.GetName(room));
    }

    [AvaloniaFact]
    public void An_input_in_a_grid_is_named_by_the_label_to_its_left_in_the_same_row()
    {
        AccessibleNames.Register();
        var start = At(new CalendarDatePicker(), 1, 1);
        var time = At(new ComboBox(), 1, 2);
        var grid = new Grid { Children = { FieldLabel("Heading", 0, 1), FieldLabel("Starts", 1, 0), start, time } };
        AccessibleNames.Refresh(grid);

        // Same row wins over the label above; the date picker between them stops the label reaching the combo box.
        Assert.Equal("Starts", AutomationProperties.GetName(start));
        Assert.True(string.IsNullOrEmpty(AutomationProperties.GetName(time)));
    }

    [AvaloniaFact]
    public void An_input_in_a_grid_with_no_label_to_its_left_is_named_by_the_label_above_it()
    {
        AccessibleNames.Register();
        var distance = At(new NumericUpDown(), 1, 0);
        var grid = new Grid { Children = { FieldLabel("Distance (m)", 0, 0), distance } };
        AccessibleNames.Refresh(grid);

        Assert.Equal("Distance (m)", AutomationProperties.GetName(distance));
    }

    [AvaloniaFact]
    public void An_input_wrapped_on_its_own_is_named_by_the_label_before_its_wrapper()
    {
        AccessibleNames.Register();
        var bordered = new TextBox();
        var picked = new AutoCompleteBox();
        var picker = new DockPanel { Children = { picked, new Button { Content = "Browse" } } };
        AccessibleNames.Refresh(new StackPanel
        {
            Children = { FieldLabel("Comment"), new Border { Child = bordered }, FieldLabel("Meter"), picker }
        });

        Assert.Equal("Comment", AutomationProperties.GetName(bordered));
        Assert.Equal("Meter", AutomationProperties.GetName(picked));
    }

    [AvaloniaFact]
    public void The_field_label_beats_the_placeholder_and_the_ShadUI_label_beats_the_field_label()
    {
        AccessibleNames.Register();
        var distance = new TextBox { PlaceholderText = "e.g. 12" };
        var voltage = new TextBox { PlaceholderText = "e.g. 120" };
        ControlAssist.SetLabel(voltage, "Tube voltage");
        AccessibleNames.Refresh(new StackPanel { Children = { FieldLabel("Distance"), distance, FieldLabel("kV"), voltage } });

        Assert.Equal("Distance", AutomationProperties.GetName(distance));
        Assert.Equal("Tube voltage", AutomationProperties.GetName(voltage));
    }

    [AvaloniaFact]
    public void An_explicit_name_beats_the_field_label()
    {
        AccessibleNames.Register();
        var before = new TextBox();
        AutomationProperties.SetName(before, "Reading 1");
        var after = new TextBox();
        var label = FieldLabel("Readings");
        AccessibleNames.Refresh(new StackPanel { Children = { label, before, FieldLabel("Second"), after } });
        Assert.Equal("Second", AutomationProperties.GetName(after));

        AutomationProperties.SetName(after, "Reading 2");
        label.Text = "Changed";
        AccessibleNames.Refresh((Control)after.Parent!);

        Assert.Equal("Reading 1", AutomationProperties.GetName(before));
        Assert.Equal("Reading 2", AutomationProperties.GetName(after));
    }

    /// <summary>
    /// Shows <paramref name="window"/> and lets layout and the Loaded events run: under load one pass of the dispatcher after Show was
    /// not always enough for Loaded (which names the inputs) to have been raised.
    /// </summary>
    private static void ShowAndSettle(Window window)
    {
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void The_name_follows_the_field_label_text_and_is_set_when_the_view_loads()
    {
        AccessibleNames.Register();
        var label = FieldLabel("Tube voltage");
        var box = new TextBox();
        var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Children = { label, box } } };
        ShowAndSettle(window);
        try
        {
            // No Refresh: the Loaded class handler named it.
            Assert.Equal("Tube voltage", AutomationProperties.GetName(box));

            label.Text = "Tube current";
            Assert.Equal("Tube current", AutomationProperties.GetName(box));
        }
        finally
        {
            window.Close();
        }
    }

    // The test's own, narrower statement of the field-label rule: a FieldLabel with text directly before the input (in a
    // Grid: the next cell to the left, or else the cell above), looking through one Border around the input.
    private static string? AdjacentFieldLabel(Control input)
    {
        var target = input;
        if (target.Parent is Decorator { Child: not null } wrapper) target = wrapper;
        if (target.Parent is not Panel panel) return null;

        Control? before;
        if (panel is Grid)
        {
            int row = Grid.GetRow(target), column = Grid.GetColumn(target);
            before = panel.Children.FirstOrDefault(c => c != target && Grid.GetRow(c) == row && Grid.GetColumn(c) == column - 1)
                     ?? panel.Children.FirstOrDefault(c => c != target && Grid.GetColumn(c) == column && Grid.GetRow(c) == row - 1);
        }
        else
        {
            var index = panel.Children.IndexOf(target);
            before = index > 0 ? panel.Children[index - 1] : null;
        }

        return before is TextBlock { Text: { } text } label && label.Classes.Contains("FieldLabel")
               && text.Trim().TrimEnd('*', ':', ' ') is { Length: > 0 } clean
            ? clean
            : null;
    }

    [AvaloniaFact]
    public void Reading_inputs_on_the_test_card_are_named_by_the_input_label()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var suite = Olympus_2.Tests.ViewModels.TestSessionEditorPagesTests.Suite();
        suite.TestList[0].Inputs.Add(new() { Id = "x", Label = "Tube voltage" });
        var session = Olympus_2.Tests.ViewModels.TestSessionEditorPagesTests.Session();
        var editor = Olympus_2.Tests.ViewModels.TestSessionEditorPagesTests.Open(site, unit, suite, session);
        var card = new TestEntryCard { DataContext = editor.Tests[0] };
        var window = new Window { Width = 1200, Height = 1000, Content = card };
        ShowAndSettle(window);
        try
        {
            var readings = card.GetLogicalDescendants().OfType<TextBox>()
                .Where(t => t.Classes.Contains("Reading") && t.DataContext is TestInputViewModel { Label.Length: > 0 }).ToList();
            Assert.NotEmpty(readings);
            Assert.All(readings, t => Assert.Equal(((TestInputViewModel)t.DataContext!).Label, AutomationProperties.GetName(t)));
            Assert.Contains(readings, t => AutomationProperties.GetName(t) == "Tube voltage");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    ///     Builds every view (and every UserControl in Controls) without a view model and checks the named controls in
    ///     its XAML. Controls inside a DataTemplate (list rows, cards) are not built without data, and a flyout or
    ///     context menu is not built until it opens, so neither is covered here; a view whose constructor throws without
    ///     a view model is listed in the diagnostics and skipped.
    /// </summary>
    [AvaloniaFact]
    public void Every_icon_button_and_labelled_input_in_the_views_has_a_name()
    {
        var types = typeof(App).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
                        && t.GetConstructor(Type.EmptyTypes) is not null
                        && ((t.Namespace?.StartsWith("Olympus_2.Views", StringComparison.Ordinal) == true && typeof(Control).IsAssignableFrom(t))
                            || (t.Namespace == "Olympus_2.Controls" && typeof(UserControl).IsAssignableFrom(t))))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToList();

        var failures = new List<string>();
        var notBuilt = new List<string>();
        var built = 0;
        var iconButtonsWithoutTip = 0;
        var unnamedInputs = 0;
        var unnamedWhere = new List<string>();

        foreach (var type in types)
        {
            Control view;
            try
            {
                view = (Control)Activator.CreateInstance(type)!;
            }
            catch (Exception e)
            {
                var inner = e is TargetInvocationException { InnerException: { } i } ? i : e;
                notBuilt.Add($"{type.Name}: {inner.GetType().Name}: {inner.Message}");
                continue;
            }

            built++;
            try
            {
                // The view is never shown, so the Loaded handler does not run: derive the names now.
                AccessibleNames.Refresh(view);
                foreach (var control in view.GetLogicalDescendants().OfType<Control>())
                {
                    var name = AutomationProperties.GetName(control);
                    var label = control is TemplatedControl templated ? templated.GetValue(ControlAssist.LabelProperty) : null;

                    if (control is Button button && button.Classes.Contains("IconButton"))
                    {
                        var tip = ToolTip.GetTip(button);
                        if (tip is null) iconButtonsWithoutTip++;
                        if (tip is string text && !string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(name))
                            failures.Add($"{type.Name}: icon button with tooltip \"{text}\"");
                    }

                    if (!string.IsNullOrWhiteSpace(label) && string.IsNullOrWhiteSpace(name))
                        failures.Add($"{type.Name}: {control.GetType().Name} labelled \"{label}\"");

                    if (control is TextBox or ComboBox or NumericUpDown or AutoCompleteBox or CalendarDatePicker
                        && string.IsNullOrWhiteSpace(name))
                    {
                        if (AdjacentFieldLabel(control) is { } fieldLabel)
                            failures.Add($"{type.Name}: {control.GetType().Name} after the field label \"{fieldLabel}\"");
                        else
                        {
                            unnamedInputs++;
                            unnamedWhere.Add($"{type.Name}: {control.GetType().Name} {control.Name}");
                        }
                    }
                }
            }
            finally
            {
                if (view is Window window)
                    try { window.Close(); }
                    catch (Exception) { /* a window that was never shown */ }
            }
        }

        TestContext.Current.SendDiagnosticMessage(
            $"Accessible names: {built} of {types.Count} views built; {iconButtonsWithoutTip} icon buttons without a tooltip; " +
            $"{unnamedInputs} inputs with no label, placeholder or name (outside data templates).");
        foreach (var line in notBuilt) TestContext.Current.SendDiagnosticMessage("Not built: " + line);

        Assert.True(built > types.Count / 2, $"Only {built} of {types.Count} views could be built:\n" + string.Join("\n", notBuilt));
        Assert.True(failures.Count == 0, "Controls without an accessible name:\n" + string.Join("\n", failures));
        Assert.True(unnamedInputs <= UnlabelledInputsBaseline,
            $"{unnamedInputs} inputs have no label, placeholder or name (baseline {UnlabelledInputsBaseline}); give the new ones a label:\n" + string.Join("\n", unnamedWhere));
    }
}
