using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Calculation;

/// <summary>B4.12 time machine: a record rebuilt backwards from today through the audit trail, unknown where the trail does not reach.</summary>
public class TimeMachineTests
{
    private static AuditEntry Change(long id, DateTime atUtc, string field, string? from, string? to) =>
        new(id, DateTime.SpecifyKind(atUtc, DateTimeKind.Utc), "Admin", "Unit", "5", AuditTrail.Changed, field, from, to);

    private static readonly AuditEntry Created = new(1, new DateTime(2025, 1, 10, 12, 0, 0, DateTimeKind.Utc), "Admin", "Unit", "5", AuditTrail.Created, null, null, null);

    private static readonly IReadOnlyList<AuditEntry> Trail =
    [
        Created,
        Change(2, new DateTime(2025, 6, 1, 12, 0, 0), "SoftwareVersion", "VA40", "VA44"),
        Change(3, new DateTime(2026, 2, 1, 12, 0, 0), "SoftwareVersion", "VA44", "VA50"),
        Change(4, new DateTime(2026, 2, 1, 12, 0, 0), "Room", null, "CT 2")
    ];

    private static readonly DateTime Since = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_field_then_is_the_old_value_of_its_first_change_after_the_day()
    {
        var software = new AuditedField("SoftwareVersion", "Software version", "VA50");
        Assert.Equal("VA40", TimeMachine.Field(software, Trail, TimeMachine.EndUtc(new DateTime(2025, 3, 1)), Since).Value);
        var mid = TimeMachine.Field(software, Trail, TimeMachine.EndUtc(new DateTime(2025, 9, 1)), Since);
        Assert.Equal(("VA44", true, "Now: VA50"), (mid.Value, mid.ChangedSince, mid.Hint));
        var now = TimeMachine.Field(software, Trail, TimeMachine.EndUtc(new DateTime(2026, 3, 1)), Since);
        Assert.Equal(("VA50", false), (now.Value, now.ChangedSince));

        var room = TimeMachine.Field(new AuditedField("Room", "Room", "CT 2"), Trail, TimeMachine.EndUtc(new DateTime(2025, 9, 1)), Since);
        Assert.Equal("(blank)", room.ValueText);
    }

    [Fact]
    public void Without_a_change_after_the_day_the_value_is_known_only_where_the_trail_reaches()
    {
        var serial = new AuditedField("SerialNumber", "Serial number", "SN-1");
        Assert.True(TimeMachine.Field(serial, Trail, TimeMachine.EndUtc(new DateTime(2025, 3, 1)), Since).Known);
        var before = TimeMachine.Field(serial, Trail, TimeMachine.EndUtc(new DateTime(2024, 3, 1)), Since);
        Assert.Equal(("Unknown", true), (before.ValueText, before.IsUnknown));
        Assert.False(TimeMachine.Field(serial, Trail, TimeMachine.EndUtc(new DateTime(2025, 3, 1)), null).Known);
    }

    [Fact]
    public void Existence_comes_from_the_created_entry_else_a_known_date_else_unknown()
    {
        Assert.False(TimeMachine.Existed(Trail, TimeMachine.EndUtc(new DateTime(2025, 1, 1))));
        Assert.True(TimeMachine.Existed(Trail, TimeMachine.EndUtc(new DateTime(2025, 2, 1))));
        Assert.True(TimeMachine.Existed([], TimeMachine.EndUtc(new DateTime(2025, 2, 1)), new DateTime(2024, 5, 1)));
        Assert.Null(TimeMachine.Existed([], TimeMachine.EndUtc(new DateTime(2025, 2, 1)), new DateTime(2025, 5, 1)));
        Assert.Null(TimeMachine.Existed([], TimeMachine.EndUtc(new DateTime(2025, 2, 1))));
    }

    [Fact]
    public void Suite_limits_read_as_numbers_or_as_their_formula()
    {
        Assert.Equal("± 5.0 %", TimeMachineData.LimitText(new SuiteTest { Decimals = 1, ResultUnit = "%", Limits = new SuiteLimits { Min = "-5", Max = "5" } }));
        Assert.Equal("min {x} - 1", TimeMachineData.LimitText(new SuiteTest { Limits = new SuiteLimits { Min = "{x} - 1" } }));
        Assert.Equal("All items pass", TimeMachineData.LimitText(new SuiteTest { Kind = SuiteTest.Checklist }));
        Assert.Equal("No limits", TimeMachineData.LimitText(new SuiteTest()));
    }

    [Fact]
    public void Reads_a_unit_and_its_site_as_they_stood()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Cedar Ridge", "SN-7");

        var today = TimeMachineData.Unit(unit.id!.Value, DateTime.Today);
        Assert.True(today.Existed);
        var details = today.Sections[0];
        Assert.Equal("Unit details", details.Title);
        Assert.Equal("SN-7", details.Lines.Single(l => l.Label == "Serial number").Value);
        Assert.Contains(today.Sections, s => s.Title == "Suite and limits in force");
        Assert.StartsWith("As it stood at the end of", today.Banner);

        var lastYear = TimeMachineData.Unit(unit.id.Value, DateTime.Today.AddYears(-1));
        Assert.False(lastYear.Existed);
        Assert.Empty(lastYear.Sections);
        Assert.Contains("was not in Olympus yet", lastYear.Banner);

        var siteToday = TimeMachineData.Site(site.SiteID!.Value, DateTime.Today);
        Assert.Contains("SN-7", Assert.Single(siteToday.Sections.Single(s => s.Title == "Units then").Lines).Label);
    }
}
