using Avalonia.Headless.XUnit;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>WP-16 (N5): the QC check editor's working-day toggles: their defaults, the refusal of no working day, and a weekly check turned daily.</summary>
public class QcCheckEditorWorkingDaysTests
{
    private static int[] OnDays(QcCheckEditorViewModel editor) =>
        editor.WorkingDayChips.Select((chip, i) => chip.IsOn ? i : -1).Where(i => i >= 0).ToArray();

    [AvaloniaFact]
    public void A_new_check_is_daily_with_Monday_to_Friday_ticked()
    {
        var editor = new QcCheckEditorViewModel(new DialogManager(), new QcCheck { UnitId = 1 });

        Assert.True(editor.IsDaily);
        Assert.Equal(new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" }, editor.WorkingDayChips.Select(c => c.Text));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, OnDays(editor));
        Assert.Equal(QcWorkingDays.MondayToFriday, editor.SelectedWorkingDays);
    }

    [AvaloniaFact]
    public void Unticking_every_day_refuses_to_save_and_says_why()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var editor = new QcCheckEditorViewModel(new DialogManager(), new QcCheck { UnitId = unit.id!.Value }) { Name = "Output" };
        foreach (var chip in editor.WorkingDayChips) chip.IsOn = false;

        editor.SaveCommand.Execute(null);

        Assert.Equal(QualityControl.NoWorkingDays, editor.WorkingDaysError);
        Assert.Equal(QualityControl.NoWorkingDays, editor.ValidationMessage);
        Assert.Empty(QualityControl.ChecksFor(unit.id!.Value));
        editor.WorkingDayChips[5].IsOn = true;
        Assert.Null(editor.WorkingDaysError);   // cleared when a day changes
    }

    [AvaloniaFact]
    public void A_stored_weekly_check_switched_to_daily_saves_Monday_to_Friday()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Frequency = QcCheck.Weekly, Name = "Phantom" });
        var stored = Assert.Single(QualityControl.ChecksFor(unit.id!.Value));
        Assert.Equal(QcWorkingDays.EveryDay, stored.WorkingDays);

        var editor = new QcCheckEditorViewModel(new DialogManager(), stored);
        Assert.False(editor.IsDaily);
        editor.Frequency = QcCheck.Daily;
        Assert.True(editor.IsDaily);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, OnDays(editor));
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ValidationMessage);
        var saved = Assert.Single(QualityControl.ChecksFor(unit.id!.Value));
        Assert.Equal(QcCheck.Daily, saved.Frequency);
        Assert.Equal(QcWorkingDays.MondayToFriday, saved.WorkingDays);
    }

    [AvaloniaFact]
    public void A_daily_weekly_daily_round_trip_in_one_edit_keeps_the_days_the_user_ticked()
    {
        var editor = new QcCheckEditorViewModel(new DialogManager(), new QcCheck { UnitId = 1 });
        editor.WorkingDayChips[5].IsOn = true;   // Saturday

        editor.Frequency = QcCheck.Weekly;
        editor.Frequency = QcCheck.Daily;

        Assert.Equal(QcWorkingDays.MondayToFriday | QcWorkingDays.Bit(DayOfWeek.Saturday), editor.SelectedWorkingDays);
    }
}
