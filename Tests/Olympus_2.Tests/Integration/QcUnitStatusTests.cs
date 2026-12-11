using System;
using System.Linq;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>QC.08 closed days (not missed, grey in the grid, end a streak) and QC.14 QC hold (set, shown on Daily QC, cleared).</summary>
public class QcUnitStatusTests
{
    // Thursday 2026-12-10; working days Monday to Friday.
    private static readonly DateTime Thursday = new(2026, 12, 10);

    [Fact]
    public void A_closed_day_is_not_missed_and_shows_closed_in_the_day_grid()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var checkId = QualityControl.AddCheck(new QcCheck
        {
            UnitId = u, Name = "Water CT number", Frequency = QcCheck.Daily, LowLimit = -4, HighLimit = 4, CreatedDate = new DateTime(2026, 11, 1)
        });
        Assert.Equal(QcDueState.Missed, Assert.Single(QualityControl.DueFor(u, Thursday)).State);   // Wednesday had no record

        QcUnitStatus.AddClosed(u, new DateTime(2026, 12, 9), new DateTime(2026, 12, 7), QcClosedRange.ServiceCall, null, "Physicist");
        var item = Assert.Single(QualityControl.DueFor(u, Thursday));
        Assert.NotEqual(QcDueState.Missed, item.State);
        Assert.Empty(QcMissedStreaks.Read(Thursday));

        var range = Assert.Single(QcUnitStatus.ClosedFor([u], new DateTime(2026, 12, 1))[u]);
        Assert.Equal(new DateTime(2026, 12, 7), range.From);   // the two days were swapped into order
        var cells = QcDayGrid.Cells(item.Check, item.State, [], Thursday, QcDayGrid.FourWeeks, [range]);
        var wednesday = cells.Single(c => c.Day == new DateTime(2026, 12, 9));
        Assert.Equal(QcMark.NotWorkingDay, wednesday.Mark);
        Assert.True(wednesday.IsOffDay);
        Assert.Contains("Closed: Service call", wednesday.ToolTip);

        QcUnitStatus.DeleteClosed(range.Id);
        Assert.Equal(QcDueState.Missed, Assert.Single(QualityControl.DueFor(u, Thursday)).State);
        Assert.Equal(checkId, item.Check.Id);
    }

    [Fact]
    public void A_hold_needs_a_note_shows_on_daily_qc_and_clears_with_a_note()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        Assert.Throws<ArgumentException>(() => QcUnitStatus.SetHold(u, " ", "Physicist", Thursday));

        QcUnitStatus.SetHold(u, "CT number out of range, do not scan", "A. Physicist", Thursday);
        var hold = QcUnitStatus.HoldsFor([u])[u];
        Assert.Equal("QC hold since 2026-12-10: CT number out of range, do not scan (A. Physicist)", hold.Text);
        var today = QcToday.Load(null, site.SiteID, Thursday);
        Assert.Equal(hold.Id, today.Units.Single(x => x.Unit.id == u).Hold?.Id);

        Assert.Throws<ArgumentException>(() => QcUnitStatus.ClearHold(u, "", "Physicist", Thursday));
        QcUnitStatus.ClearHold(u, "Tube replaced, CT number back in range", "A. Physicist", Thursday);
        Assert.Empty(QcUnitStatus.HoldsFor([u]));
    }
}
