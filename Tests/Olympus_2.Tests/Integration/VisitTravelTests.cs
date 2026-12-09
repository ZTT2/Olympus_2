using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Visit travel: the site visit plan's Travel section, its table and the Mileage Export.</summary>
public class VisitTravelTests
{
    private static readonly DateTime Day = new(2026, 11, 3);

    [Fact]
    public void Saving_a_visit_s_travel_works_out_the_miles_changes_the_same_row_and_clearing_removes_it()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;

        var saved = VisitTravel.Save(id, Day, new VisitTravelInput(12000, 12142.5, null, 150, "  Ferry both ways "));
        Assert.NotNull(saved);
        Assert.Equal(142.5, saved.Miles);
        Assert.Equal(150, saved.TravelMinutes);
        Assert.Equal("2 h 30 min", saved.TravelTimeText);
        Assert.Equal("Ferry both ways", saved.Notes);
        Assert.Equal(Day, saved.VisitDate);

        // Typed miles win over the odometer difference (a detour); the same visit keeps one row.
        VisitTravel.Save(id, Day, new VisitTravelInput(12000, 12142.5, 160, 150, null));
        Assert.Equal(160, VisitTravel.ForVisit(id, Day)!.Miles);
        Assert.Single(VisitTravel.Between(Day, Day));
        Assert.Null(VisitTravel.ForVisit(id, Day.AddDays(1)));

        Assert.Null(VisitTravel.Save(id, Day, new VisitTravelInput(null, null, null, null, " ")));
        Assert.Null(VisitTravel.ForVisit(id, Day));
    }

    [Fact]
    public void Travel_that_makes_no_sense_is_refused()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var id = site.SiteID!.Value;
        Assert.Throws<ArgumentException>(() => VisitTravel.Save(id, Day, new VisitTravelInput(500, 400, null, null, null)));
        Assert.Throws<ArgumentException>(() => VisitTravel.Save(id, Day, new VisitTravelInput(null, null, -3, null, null)));
        Assert.Throws<ArgumentException>(() => VisitTravel.Save(id, Day, new VisitTravelInput(null, null, null, -5, null)));
        Assert.Throws<InvalidOperationException>(() => VisitTravel.Save(999_999, Day, new VisitTravelInput(null, null, 10, null, null)));
    }

    [Theory]
    [InlineData("90", 90)]
    [InlineData("1:30", 90)]
    [InlineData("1.5 h", 90)]
    [InlineData("2h", 120)]
    [InlineData("45 min", 45)]
    [InlineData("", null)]
    public void Travel_time_reads_minutes_hours_and_minutes_or_hours(string text, int? minutes)
    {
        Assert.True(VisitTravel.TryParseDuration(text, out var read));
        Assert.Equal(minutes, read);
    }

    [Theory]
    [InlineData("soon")]
    [InlineData("1:75")]
    public void Travel_time_that_can_t_be_read_is_refused(string text) => Assert.False(VisitTravel.TryParseDuration(text, out _));

    [Fact]
    public void Deleting_a_site_deletes_its_travel()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        VisitTravel.Save(site.SiteID!.Value, Day, new VisitTravelInput(null, null, 42, null, null));
        EquipmentManager.DeleteUnit(unit.id);
        EquipmentManager.DeleteSite(site.SiteID);
        Assert.Empty(VisitTravel.Between(Day.AddYears(-1), Day.AddYears(1)));
    }

    [Fact]
    public void The_mileage_csv_lists_each_visit_then_the_totals_per_month()
    {
        using var db = TestDatabase.Create();
        var (north, _) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South Clinic", "SN-S");
        VisitTravel.Save(south.SiteID!.Value, Day, new VisitTravelInput(null, null, 30, 45, null));
        VisitTravel.Save(north.SiteID!.Value, Day, new VisitTravelInput(100, 150, null, 60, "Toll road, $4"));
        VisitTravel.Save(north.SiteID!.Value, Day.AddMonths(1), new VisitTravelInput(null, null, 12.5, null, null));
        VisitTravel.Save(north.SiteID!.Value, Day.AddMonths(3), new VisitTravelInput(null, null, 99, null, null));   // after the range

        var rows = MileageCsv.Read(new DateTime(2026, 11, 1), new DateTime(2026, 12, 1));
        Assert.Equal(new[] { "North Clinic", "South Clinic", "North Clinic" }, rows.Select(r => r.SiteName));
        var lines = MileageCsv.Build(rows).Split(Environment.NewLine);
        Assert.Equal(string.Join(",", MileageCsv.Headers), lines[0]);
        Assert.StartsWith("2026-11-03,North Clinic,100,150,50,60,\"Toll road, $4\",", lines[1]);
        Assert.Equal("", lines[4]);
        Assert.Equal(string.Join(",", MileageCsv.SummaryHeaders), lines[6]);
        Assert.Equal("2026-11,2,80,105", lines[7]);
        Assert.Equal("2026-12,1,12.5,0", lines[8]);
        Assert.Equal("Mileage 2026-11 to 2026-12.csv", MileageCsv.FileName(new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)));
        Assert.Equal("Mileage 2026-11.csv", MileageCsv.FileName(new DateTime(2026, 11, 1), new DateTime(2026, 11, 1)));
    }

    [AvaloniaFact]
    public void The_visit_plan_fills_miles_from_the_odometer_and_saves_the_travel()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = new User { UserId = 9001, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            var plan = new SiteVisitViewModel(new DialogManager(), site, _ => { }, Day);
            Assert.Equal(string.Empty, plan.TravelSavedText);

            plan.StartOdometer = "12000";
            plan.EndOdometer = "12085";
            Assert.Equal("85", plan.MilesDriven);
            plan.EndOdometer = "12090";
            Assert.Equal("90", plan.MilesDriven);   // still the odometer's miles: follows the new reading
            plan.MilesDriven = "95";
            plan.EndOdometer = "12091";
            Assert.Equal("95", plan.MilesDriven);   // typed by the physicist: kept
            plan.TravelTime = "1:15";
            plan.TravelNotes = "Gravel road";
            plan.SaveTravelCommand.Execute(null);

            Assert.Equal("Travel saved.", plan.Message);
            var stored = VisitTravel.ForVisit(site.SiteID!.Value, Day)!;
            Assert.Equal(95, stored.Miles);
            Assert.Equal(75, stored.TravelMinutes);

            var again = new SiteVisitViewModel(new DialogManager(), site, _ => { }, Day);
            Assert.Equal("12000", again.StartOdometer);
            Assert.Equal("95", again.MilesDriven);
            Assert.Equal("1:15", again.TravelTime);
            Assert.StartsWith("Travel saved", again.TravelSavedText);

            again.TravelTime = "a while";
            again.SaveTravelCommand.Execute(null);
            Assert.StartsWith("Enter the travel time", again.Message);
            Assert.Equal(75, VisitTravel.ForVisit(site.SiteID!.Value, Day)!.TravelMinutes);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_mileage_export_dialog_is_the_billing_dialog_without_signed_only()
    {
        var mileage = new BillingExportViewModel(new DialogManager(), new DateTime(2026, 12, 9), mileage: true);
        Assert.Equal("Mileage Export", mileage.Title);
        Assert.False(mileage.ShowsSignedOnly);
        var billing = new BillingExportViewModel(new DialogManager(), new DateTime(2026, 12, 9));
        Assert.Equal("Billing Export", billing.Title);
        Assert.True(billing.ShowsSignedOnly);
    }
}
