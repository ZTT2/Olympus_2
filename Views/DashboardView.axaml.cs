using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DashboardView : UserControl
{
    private const string HasTasksClass = "hasTasks";

    public DashboardView()
    {
        InitializeComponent();

        // Avalonia's Calendar has no per-day hook, so after each layout pass we walk the day
        // buttons (each carries its DateTime as DataContext) and toggle a style class on the days with tasks.
        var calendar = this.FindControl<Calendar>("TaskCalendar");
        if (calendar is not null)
        {
            calendar.LayoutUpdated += (_, _) => MarkDaysWithTasks(calendar);
        }
    }

    private void MarkDaysWithTasks(Calendar calendar)
    {
        if (DataContext is not DashboardViewModel viewModel) return;

        var dayButtons = calendar.GetVisualDescendants()
            .OfType<CalendarDayButton>()
            .Where(button => button.DataContext is DateTime)
            .ToList();
        if (dayButtons.Count == 0) return;

        var visibleDays = dayButtons.Select(button => ((DateTime)button.DataContext!).Date).ToList();
        viewModel.EnsureMarkedDays(visibleDays.Min(), visibleDays.Max());

        foreach (var button in dayButtons)
        {
            var hasTasks = viewModel.HasTasksOn((DateTime)button.DataContext!);

            // Only touch the class when it changes; setting it on every pass would re-trigger layout.
            if (button.Classes.Contains(HasTasksClass) != hasTasks)
            {
                button.Classes.Set(HasTasksClass, hasTasks);
            }
        }
    }
}