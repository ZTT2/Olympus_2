using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>Equipment kits (Use Kit, visit plan warnings), instrument checkouts and bookings.</summary>
public class InstrumentKitsAndBookingsTests
{
    private static readonly DateTime Visit = new(2026, 12, 15);

    private static TestInstrument Save(string name, DateTime? due, bool retired = false)
    {
        var instrument = new TestInstrument { Name = name, Category = "Ion chamber", CalibrationDue = due, IsRetired = retired };
        InstrumentManager.Save(instrument);
        return instrument;
    }

    private static InstrumentBooking Booking(int instrumentId, DateTime from, DateTime to, int? userId = 2, string holder = "Ann Lee") => new()
    {
        Id = 1, InstrumentId = instrumentId, Kind = InstrumentBooking.BookingKind, StartDate = from, EndDate = to, UserId = userId, HolderName = holder
    };

    [Fact]
    public void A_kit_round_trips_and_loses_a_deleted_instrument()
    {
        using var db = TestDatabase.Create();
        var piranha = Save("Piranha 657", Visit.AddYears(1));
        var chamber = Save("CT chamber", Visit.AddYears(1));
        var kit = new InstrumentKit { Name = "CT kit", Modality = Modalities.CT, InstrumentIds = { piranha.Id!.Value, chamber.Id!.Value } };
        InstrumentKits.Save(kit);

        var loaded = Assert.Single(InstrumentKits.GetAll());
        Assert.Equal("CT kit", loaded.Name);
        Assert.Equal(Modalities.CT, loaded.Modality);
        Assert.Equal(new[] { piranha.Id!.Value, chamber.Id!.Value }.Order(), loaded.InstrumentIds.Order());
        Assert.True(loaded.IsFor(Modalities.CT));
        Assert.False(loaded.IsFor(Modalities.MRI));

        InstrumentManager.Delete(chamber.Id!.Value);
        Assert.Equal(new[] { piranha.Id!.Value }, Assert.Single(InstrumentKits.GetAll()).InstrumentIds);

        Assert.Equal("Tick at least one instrument for the kit.", InstrumentKits.Problem(new InstrumentKit { Name = "Empty" }));
        InstrumentKits.Delete(loaded.Id!.Value);
        Assert.Empty(InstrumentKits.GetAll());
    }

    [AvaloniaFact]
    public void Use_kit_ticks_every_instrument_in_calibration_and_names_the_expired_ones()
    {
        using var db = TestDatabase.Create();
        var piranha = Save("Piranha 657", Visit.AddYears(1));
        var chamber = Save("CT chamber", Visit.AddYears(1));
        var expired = Save("Old pencil", Visit.AddDays(-3));
        var other = Save("Light meter", Visit.AddYears(1));
        InstrumentKits.Save(new InstrumentKit
        {
            Name = "CT kit", Modality = Modalities.CT, InstrumentIds = { piranha.Id!.Value, chamber.Id!.Value, expired.Id!.Value }
        });
        InstrumentKits.Save(new InstrumentKit { Name = "MRI kit", Modality = Modalities.MRI, InstrumentIds = { other.Id!.Value } });
        InstrumentKits.Save(new InstrumentKit { Name = "Any kit", InstrumentIds = { other.Id!.Value } });
        InstrumentBookings.Book(chamber.Id!.Value, Visit, Visit, userId: 99, "Ann Lee", null);

        var equipment = new SessionEquipmentViewModel(() => true) { CurrentUserId = () => 1 };
        equipment.Load(null, readOnly: false, Visit, Modalities.CT);

        Assert.Equal(new[] { "Any kit", "CT kit" }, equipment.Kits.Select(k => k.Name));
        Assert.True(equipment.ShowKits);
        equipment.SelectedKit = equipment.Kits.Single(k => k.Name == "CT kit");
        equipment.UseKitCommand.Execute(null);

        var ticked = equipment.Instruments.Where(i => i.IsSelected).Select(i => i.Name).Order().ToList();
        Assert.Equal(new[] { "CT chamber", "Piranha 657" }, ticked);
        Assert.Contains("ticked 2 instruments", equipment.KitNote);
        Assert.Contains("Skipped (calibration expired by the test date): Old pencil", equipment.KitNote);
        Assert.Contains("CT chamber is booked by Ann Lee from 2026-12-15 to 2026-12-15", equipment.KitNote);
        Assert.Equal("2 instruments used", equipment.InstrumentsSummary);

        // Again: nothing more to tick.
        equipment.UseKitCommand.Execute(null);
        Assert.Contains("ticked 0 instruments", equipment.KitNote);
    }

    [Fact]
    public void Overlapping_bookings_are_refused_with_the_holder_named()
    {
        var existing = new[] { Booking(7, new DateTime(2026, 12, 10), new DateTime(2026, 12, 12)) };

        Assert.Equal("Already booked by Ann Lee from 2026-12-10 to 2026-12-12. Choose other dates.",
            InstrumentBookings.BookingProblem(existing, 7, new DateTime(2026, 12, 12), new DateTime(2026, 12, 14)));
        Assert.NotNull(InstrumentBookings.BookingProblem(existing, 7, new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)));
        Assert.NotNull(InstrumentBookings.BookingProblem(existing, 7, new DateTime(2026, 12, 11), new DateTime(2026, 12, 11)));
        Assert.Null(InstrumentBookings.BookingProblem(existing, 7, new DateTime(2026, 12, 13), new DateTime(2026, 12, 14)));
        Assert.Null(InstrumentBookings.BookingProblem(existing, 7, new DateTime(2026, 12, 8), new DateTime(2026, 12, 9)));
        Assert.Null(InstrumentBookings.BookingProblem(existing, 8, new DateTime(2026, 12, 10), new DateTime(2026, 12, 12)));
        Assert.Equal("The booking ends before it starts.",
            InstrumentBookings.BookingProblem([], 7, new DateTime(2026, 12, 10), new DateTime(2026, 12, 9)));
    }

    [Fact]
    public void Book_check_out_and_return_are_stored_and_checked()
    {
        using var db = TestDatabase.Create();
        var piranha = Save("Piranha 657", Visit.AddYears(1));
        var id = piranha.Id!.Value;
        var today = DateTime.Today;

        InstrumentBookings.Book(id, today.AddDays(5), today.AddDays(7), 2, "Ann Lee", "CT surveys");
        var refused = Assert.Throws<InvalidOperationException>(() => InstrumentBookings.Book(id, today.AddDays(7), today.AddDays(9), 3, "Bob Ray", null));
        Assert.Contains("Already booked by Ann Lee", refused.Message);
        InstrumentBookings.Book(id, today.AddDays(8), today.AddDays(9), 3, "Bob Ray", null);

        InstrumentBookings.CheckOut(id, today, 3, "Bob Ray");
        var twice = Assert.Throws<InvalidOperationException>(() => InstrumentBookings.CheckOut(id, today, 2, "Ann Lee"));
        Assert.Contains("Already checked out to Bob Ray since", twice.Message);

        var active = InstrumentBookings.GetActive(today);
        Assert.Equal(3, active.Count);
        var checkout = InstrumentBookings.CheckoutOf(active, id)!;
        Assert.Equal($"Checked out to Bob Ray since {today.ToIsoDay()}", checkout.CheckoutText);
        // Held on a day: someone else's checkout comes first; one's own is no warning.
        Assert.Same(checkout, InstrumentBookings.HeldOn(active, id, today.AddDays(6), currentUserId: 2));
        Assert.Equal("Ann Lee", InstrumentBookings.HeldOn(active, id, today.AddDays(6), currentUserId: 3)!.HolderName);
        Assert.Null(InstrumentBookings.HeldOn(active, id, today.AddDays(1), currentUserId: 3));

        InstrumentBookings.Return(id, today);
        Assert.Null(InstrumentBookings.CheckoutOf(InstrumentBookings.GetActive(today), id));
        Assert.Throws<InvalidOperationException>(() => InstrumentBookings.Return(id, today));

        InstrumentManager.Delete(id);
        Assert.Empty(InstrumentBookings.GetActive(today));
    }

    [Fact]
    public void The_visit_plan_warns_about_kit_instruments_out_of_calibration_or_booked_by_someone_else()
    {
        var piranha = new TestInstrument { Id = 1, Name = "Piranha 657", CalibrationDue = new DateTime(2026, 12, 10) };
        var chamber = new TestInstrument { Id = 2, Name = "CT chamber", CalibrationDue = Visit.AddYears(1) };
        var pencil = new TestInstrument { Id = 3, Name = "Pencil", CalibrationDue = Visit.AddYears(1), IsRetired = true };
        var mammo = new TestInstrument { Id = 4, Name = "Mammo meter", CalibrationDue = new DateTime(2026, 1, 1) };
        var kits = new[]
        {
            new InstrumentKit { Name = "CT kit", Modality = Modalities.CT, InstrumentIds = { 1, 2, 3 } },
            new InstrumentKit { Name = "Mammo kit", Modality = Modalities.MammoRoom, InstrumentIds = { 4 } }
        };
        var bookings = new[]
        {
            Booking(2, Visit.AddDays(-1), Visit.AddDays(1), userId: 2, holder: "Ann Lee"),
            Booking(1, Visit, Visit, userId: 5, holder: "Me")
        };

        var warnings = InstrumentKits.VisitWarnings(kits, new[] { piranha, chamber, pencil, mammo }, bookings, new[] { Modalities.CT, "CT" },
            Visit, currentUserId: 5);

        Assert.Equal(new[]
        {
            "Kit 'CT kit': Piranha 657 calibration due 2026-12-10, before the visit",
            "Kit 'CT kit': CT chamber is booked by Ann Lee from 2026-12-14 to 2026-12-16",
            "Kit 'CT kit': Pencil is retired"
        }, warnings);
        Assert.Empty(InstrumentKits.VisitWarnings(kits, new[] { piranha, chamber, pencil, mammo }, bookings, new[] { Modalities.MRI }, Visit, 5));
    }

    [AvaloniaFact]
    public void The_kits_dialog_adds_and_deletes_a_kit()
    {
        using var db = TestDatabase.Create();
        var piranha = Save("Piranha 657", Visit.AddYears(1));
        Save("Retired pencil", Visit.AddYears(1), retired: true);

        var dialog = new InstrumentKitsViewModel(new DialogManager());
        Assert.True(dialog.HasNoKits);
        Assert.Equal(new[] { "Piranha 657" }, dialog.Choices.Select(c => c.Name));

        dialog.EditName = "CT kit";
        dialog.EditModality = Modalities.CT;
        dialog.SaveCommand.Execute(null);
        Assert.Equal("Tick at least one instrument for the kit.", dialog.ValidationMessage);

        dialog.Choices.Single().IsSelected = true;
        dialog.SaveCommand.Execute(null);
        Assert.Null(dialog.ValidationMessage);
        var row = Assert.Single(dialog.Rows);
        Assert.Equal("CT · 1 instrument", row.Detail);
        Assert.Equal(new[] { piranha.Id!.Value }, Assert.Single(InstrumentKits.GetAll()).InstrumentIds);
        Assert.False(dialog.IsNew);

        dialog.DeleteCommand.Execute(null);
        Assert.Empty(InstrumentKits.GetAll());
        Assert.True(dialog.IsNew);
    }

    [AvaloniaFact]
    public void The_test_equipment_page_shows_who_has_an_instrument_and_its_next_booking()
    {
        using var db = TestDatabase.Create();
        var piranha = Save("Piranha 657", Visit.AddYears(1));
        var today = DateTime.Today;
        InstrumentBookings.CheckOut(piranha.Id!.Value, today, 4, "Ann Lee");
        InstrumentBookings.Book(piranha.Id!.Value, today.AddDays(3), today.AddDays(4), 4, "Ann Lee", "Northside");

        var page = new TestEquipmentViewModel();
        var item = page.Items.Single();
        Assert.Equal("Ann Lee", page.WithText(item));
        Assert.Equal($"{today.AddDays(3).ToIsoDay()} – {today.AddDays(4).ToIsoDay()}", page.BookedText(item));

        page.Selected = item;
        Assert.Equal($"Checked out to Ann Lee since {today.ToIsoDay()}", page.SelectedWithText);
        Assert.Equal("Return", page.CheckoutButtonText);
        Assert.Contains("Northside", Assert.Single(page.SelectedBookings).BookingText);
    }
}
