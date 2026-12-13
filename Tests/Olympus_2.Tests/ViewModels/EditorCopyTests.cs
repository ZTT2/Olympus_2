using System.Reflection;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Copy, then apply (A19-03, A20-01): the site, unit, instrument and task editors work on a copy of the object a list
/// shows and write it back only after the save succeeded, so a refused save or Cancel leaves the list's object as it was.
/// </summary>
public class EditorCopyTests
{
    // ------------------------------------------------------------------ the models copy every property

    private static IEnumerable<PropertyInfo> DataProperties(Type type, params string[] except) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0 && !except.Contains(p.Name));

    /// <summary>Gives every property a value that is not its default, so a property left out of a copy shows.</summary>
    private static void Fill(object target, params string[] except)
    {
        foreach (var p in DataProperties(target.GetType(), except))
        {
            var type = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            object value =
                type == typeof(string) ? "v-" + p.Name :
                type == typeof(int) ? 11 :
                type == typeof(double) ? 1.5 :
                type == typeof(bool) ? true :
                type == typeof(DateTime) ? new DateTime(2026, 5, 6, 7, 8, 9) :
                type == typeof(TimeSpan) ? TimeSpan.FromHours(3) :
                type.IsEnum ? Enum.GetValues(type).Cast<object>().Last() :
                type == typeof(List<int>) ? new List<int> { 11, 12 } :
                type == typeof(VisitAnswer) ? new VisitAnswer(11, 12, "Confirmed", null, null, null, 13, "v", new DateTime(2026, 5, 6)) :
                throw new InvalidOperationException($"Teach Fill about {type} ({p.Name}).");
            p.SetValue(target, value);
        }
    }

    private static void AssertSameData(object expected, object actual, params string[] except)
    {
        foreach (var p in DataProperties(expected.GetType(), except))
        {
            if (p.GetValue(expected) is List<int> list)
            {
                // A list is copied, not shared: the copy's edits must not reach the original.
                Assert.True(p.GetValue(actual) is List<int> copied && !ReferenceEquals(list, copied) && list.SequenceEqual(copied),
                    $"{expected.GetType().Name}.{p.Name} was not copied");
                continue;
            }
            Assert.True(Equals(p.GetValue(expected), p.GetValue(actual)), $"{expected.GetType().Name}.{p.Name} was not copied");
        }
    }

    [Fact]
    public void Sites_clone_and_copy_from_copy_every_property()
    {
        var site = new Sites();
        Fill(site);
        var clone = site.Clone();
        Assert.NotSame(site, clone);
        AssertSameData(site, clone);
        var other = new Sites();
        other.CopyFrom(site);
        AssertSameData(site, other);
    }

    [Fact]
    public void Units_clone_and_copy_from_copy_every_property()
    {
        var unit = new Units();
        Fill(unit);
        var clone = unit.Clone();
        Assert.NotSame(unit, clone);
        AssertSameData(unit, clone);
        var other = new Units();
        other.CopyFrom(unit);
        AssertSameData(unit, other);
    }

    [Fact]
    public void TestInstrument_clone_and_copy_from_copy_every_property()
    {
        var instrument = new TestInstrument();
        Fill(instrument);
        var clone = instrument.Clone();
        Assert.NotSame(instrument, clone);
        AssertSameData(instrument, clone);
        var other = new TestInstrument();
        other.CopyFrom(instrument);
        AssertSameData(instrument, other);
    }

    [Fact]
    public void CalendarTask_copy_constructor_and_copy_from_copy_every_property_but_the_selection()
    {
        var task = new CalendarTask();
        Fill(task, nameof(CalendarTask.IsSelected));
        task.IsSelected = true;                                    // UI state: not data
        var copy = new CalendarTask(task);
        Assert.NotSame(task, copy);
        AssertSameData(task, copy, nameof(CalendarTask.IsSelected));
        Assert.False(copy.IsSelected);
        var other = new CalendarTask();
        other.CopyFrom(task);
        AssertSameData(task, other, nameof(CalendarTask.IsSelected));
    }

    // ------------------------------------------------------------------ site editor

    [AvaloniaFact]
    public void A_refused_site_save_leaves_the_listed_site_unchanged()
    {
        using var db = TestDatabase.Create();
        var (first, _) = db.AddSiteAndUnit("Copy Site One", "SN-1");
        var (second, _) = db.AddSiteAndUnit("Copy Site Two", "SN-2");
        var live = EquipmentManager.GetSite(second.SiteID!.Value)!;

        var editor = new SiteEditorViewModel(new DialogManager(), live) { Name = first.Name, City = "Elsewhere" };
        editor.SaveCommand.Execute(null);

        Assert.Contains("already exists", editor.NameError);
        Assert.Equal("Copy Site Two", live.Name);                  // before the fix: the refused name stayed in the list
        Assert.Equal("Anchorage", live.City);
    }

    [AvaloniaFact]
    public void Cancelling_the_site_editor_leaves_the_listed_site_unchanged()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Copy Site Cancel", "SN-C");
        var live = EquipmentManager.GetSite(site.SiteID!.Value)!;

        var editor = new SiteEditorViewModel(new DialogManager(), live) { Name = "Changed", City = "Elsewhere" };
        editor.CancelCommand.Execute(null);

        Assert.Equal("Copy Site Cancel", live.Name);
        Assert.Equal("Anchorage", live.City);
    }

    [AvaloniaFact]
    public void A_saved_site_edit_updates_the_listed_site()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Copy Site Save", "SN-S");
        var live = EquipmentManager.GetSite(site.SiteID!.Value)!;

        var editor = new SiteEditorViewModel(new DialogManager(), live) { Name = "  Renamed Site ", City = "Juneau" };
        editor.SaveCommand.Execute(null);

        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        Assert.Equal("Renamed Site", live.Name);
        Assert.Equal("Juneau", live.City);
        Assert.Equal(site.SiteID, live.SiteID);
    }

    // ------------------------------------------------------------------ unit editor

    [AvaloniaFact]
    public void A_refused_unit_save_leaves_the_listed_unit_unchanged()
    {
        using var db = TestDatabase.Create();
        var (site, first) = db.AddSiteAndUnit("Copy Unit Site", "SN-ONE");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "XR", SerialNumber = "SN-TWO" });
        var live = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-TWO");

        var editor = new UnitEditorViewModel(new DialogManager(), site, live) { SerialNumber = first.SerialNumber, Room = "9" };
        editor.SaveCommand.Execute(null);

        Assert.NotNull(editor.SerialNumberError);
        Assert.Equal("SN-TWO", live.SerialNumber);                 // before the fix: the refused serial stayed in the list
        Assert.Null(live.Room);
    }

    [AvaloniaFact]
    public void Cancelling_the_unit_editor_leaves_the_listed_unit_unchanged()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Copy Unit Cancel", "SN-C");
        var live = EquipmentManager.GetUnit(unit.id!.Value)!;

        var editor = new UnitEditorViewModel(new DialogManager(), site, live) { SerialNumber = "SN-CHANGED", Room = "9" };
        editor.CancelCommand.Execute(null);

        Assert.Equal("SN-C", live.SerialNumber);
        Assert.Equal("3", live.Room);
    }

    [AvaloniaFact]
    public void A_saved_unit_edit_updates_the_listed_unit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Copy Unit Save", "SN-S");
        var live = EquipmentManager.GetUnit(unit.id!.Value)!;

        var editor = new UnitEditorViewModel(new DialogManager(), site, live) { SerialNumber = " SN-NEW ", Room = "9" };
        editor.SaveCommand.Execute(null);

        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        Assert.Equal("SN-NEW", live.SerialNumber);
        Assert.Equal("9", live.Room);
        Assert.Same(live, editor.Result);
    }

    // ------------------------------------------------------------------ instrument editor

    private static TestInstrument SavedInstrument()
    {
        var instrument = new TestInstrument { Name = "Copy meter", Category = "Ion chamber", SerialNumber = "IC-1" };
        InstrumentManager.Save(instrument);
        return InstrumentManager.GetInstrument(instrument.Id!.Value)!;
    }

    [AvaloniaFact]
    public void A_refused_instrument_save_leaves_the_listed_instrument_unchanged()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var live = SavedInstrument();

        var editor = new InstrumentEditorViewModel(new DialogManager(), live)
        {
            Name = "Changed", CalibrationDate = new DateTime(2026, 5, 1)
        };
        editor.CalibrationDue = new DateTime(2026, 4, 1);          // before the calibration date: the manager refuses
        editor.SaveCommand.Execute(null);

        Assert.True(editor.HasValidationMessage);
        Assert.Equal("Copy meter", live.Name);                     // before the fix: the refused edit stayed in the list
        Assert.Null(live.CalibrationDate);
    }

    [AvaloniaFact]
    public void Cancelling_the_instrument_editor_leaves_the_listed_instrument_unchanged()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var live = SavedInstrument();

        var editor = new InstrumentEditorViewModel(new DialogManager(), live) { Name = "Changed" };
        editor.CancelCommand.Execute(null);

        Assert.Equal("Copy meter", live.Name);
    }

    [AvaloniaFact]
    public void A_saved_instrument_edit_updates_the_listed_instrument()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        var live = SavedInstrument();

        var editor = new InstrumentEditorViewModel(new DialogManager(), live) { Name = "Renamed meter" };
        editor.SaveCommand.Execute(null);

        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        Assert.Equal("Renamed meter", live.Name);
        Assert.Same(live, editor.Result);
        Assert.NotNull(live.ModifiedDate);
    }

    // ------------------------------------------------------------------ task editor

    private static CalendarTask SavedTask(User admin)
    {
        CalendarTaskRepository.EnsureTables();
        var day = DateTime.Today;
        var task = new CalendarTask
        {
            Name = "Copy task", StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = admin.UserId!.Value
        };
        CalendarTaskRepository.SaveTask(task, [], [], admin);
        return task;
    }

    [AvaloniaFact]
    public void A_refused_task_save_leaves_the_listed_task_unchanged()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var admin = AddAccount("copy-admin1", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var live = SavedTask(admin);
        DeleteChecks.Run(db, "CREATE TRIGGER block_task_update BEFORE UPDATE ON CalendarTasks BEGIN SELECT RAISE(ABORT, 'blocked'); END");

        var editor = new TaskEditorViewModel(live, DateTime.Today, new DialogManager()) { Name = "Changed", Notes = "Some notes" };
        editor.SaveCommand.Execute(null);

        Assert.NotNull(editor.ErrorMessage);
        Assert.Equal("Copy task", live.Name);                      // before the fix: the failed edit stayed on the card
        Assert.Null(live.Notes);
    }

    [AvaloniaFact]
    public void Cancelling_the_task_editor_leaves_the_listed_task_unchanged()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var admin = AddAccount("copy-admin2", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var live = SavedTask(admin);

        var editor = new TaskEditorViewModel(live, DateTime.Today, new DialogManager()) { Name = "Changed", Notes = "Some notes" };
        editor.CancelCommand.Execute(null);

        Assert.Equal("Copy task", live.Name);
        Assert.Null(live.Notes);
    }

    [AvaloniaFact]
    public void A_saved_task_edit_updates_the_listed_task()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var admin = AddAccount("copy-admin3", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var live = SavedTask(admin);

        var editor = new TaskEditorViewModel(live, DateTime.Today, new DialogManager()) { Name = " Renamed task ", Notes = "Some notes" };
        editor.SaveCommand.Execute(null);

        Assert.Null(editor.ErrorMessage);
        Assert.Equal("Renamed task", live.Name);
        Assert.Equal("Some notes", live.Notes);
    }
}
