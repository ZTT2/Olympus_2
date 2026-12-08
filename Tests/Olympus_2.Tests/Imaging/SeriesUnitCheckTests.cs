using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>Item 12: the wrong-unit check before an image series is saved to a unit.</summary>
public class SeriesUnitCheckTests
{
    private static Units Unit(string? serial = "SN-12345", string? make = "Siemens", string? model = "SOMATOM Force", string? room = "CT 2") =>
        new() { id = 1, SerialNumber = serial, Make = make, Model = model, Room = room };

    [Fact]
    public void Same_serial_is_silent_whatever_the_case_spaces_or_dashes()
    {
        Assert.Null(SeriesUnitCheck.Warning("sn 12345", "CTAWP1", "SIEMENS", "Force", Unit()));
        Assert.Null(SeriesUnitCheck.Warning("12345", null, null, null, Unit()));   // the unit's "SN-" prefix
    }

    [Fact]
    public void Different_serial_asks_with_both_serials_and_the_station()
    {
        var warning = SeriesUnitCheck.Warning("99887", "CTAWP77", "SIEMENS", "Force", Unit());
        Assert.Equal("This series is from serial 99887 / station CTAWP77, but Siemens SOMATOM Force is serial SN-12345. Save anyway?", warning);
        Assert.Equal("This series is from serial 99887, but Siemens SOMATOM Force is serial SN-12345. Save anyway?",
            SeriesUnitCheck.Warning("99887", null, null, null, Unit()));
    }

    [Fact]
    public void A_station_named_after_the_units_serial_or_room_counts_as_a_match()
    {
        Assert.Null(SeriesUnitCheck.Warning("99887", "CT_SN12345", null, null, Unit()));
        Assert.Null(SeriesUnitCheck.Warning("99887", "ct 2", null, null, Unit()));
    }

    [Fact]
    public void Silent_when_either_side_has_no_serial_and_the_makers_agree_or_are_unknown()
    {
        Assert.Null(SeriesUnitCheck.Warning(null, "CTAWP77", "SIEMENS Healthineers", "Force", Unit()));
        Assert.Null(SeriesUnitCheck.Warning("99887", "CTAWP77", "SIEMENS", null, Unit(serial: null)));
        Assert.Null(SeriesUnitCheck.Warning(null, null, null, null, Unit()));
        Assert.Null(SeriesUnitCheck.Warning(null, null, "GE MEDICAL SYSTEMS", null, Unit(make: null)));
    }

    [Fact]
    public void A_clearly_different_maker_asks_when_no_serial_can_be_compared()
    {
        Assert.Equal("This series is from a GE MEDICAL SYSTEMS Revolution, but the unit is a Siemens SOMATOM Force. Save anyway?",
            SeriesUnitCheck.Warning(null, null, "GE MEDICAL SYSTEMS", "Revolution", Unit()));
        // Rebranded makers are one maker.
        Assert.Null(SeriesUnitCheck.Warning(null, null, "TOSHIBA", "Aquilion", Unit(make: "Canon Medical Systems")));
        Assert.Null(SeriesUnitCheck.Warning(null, null, "GE MEDICAL SYSTEMS", null, Unit(make: "GE Healthcare")));
    }

    // ------------------------------------------------------------------ the save dialog

    private static async Task<ImportedSeries> CtSeries(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "ct"), 2, size: 16, seriesDescription: "ACR ct");
        var scan = await DicomSeriesLoader.ScanAsync(new[] { Path.Combine(t.Path, "ct") }, null, TestContext.Current.CancellationToken);
        return Assert.Single(scan.Series);
    }

    private static SaveSeriesViewModel Dialog(ImportedSeries series, Units unit, List<string> asked, bool answer) =>
        new(new DialogManager(), new[] { series }, new SaveSeriesContext(unit.id!.Value, null, SeriesKinds.Test))
        {
            IsPhantomConfirmed = true,
            ConfirmWrongUnit = q => { asked.Add(q); return Task.FromResult(answer); },
        };

    [AvaloniaFact]
    public async Task Saving_to_a_unit_with_another_serial_asks_and_Cancel_saves_nothing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit(serial: "SN-OTHER");
        using var t = new TempFolder();
        var asked = new List<string>();
        var vm = Dialog(await CtSeries(t), unit, asked, answer: false);

        await vm.SaveCommand.ExecuteAsync(null);

        var question = Assert.Single(asked);
        Assert.Equal("This series is from serial SYN-DEVICE, but Siemens Ysio is serial SN-OTHER. Save anyway?", question);
        Assert.Empty(ImageSeriesManager.ForUnit(unit.id!.Value));
        Assert.Empty(vm.Result);
    }

    [AvaloniaFact]
    public async Task Save_anyway_saves()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit(serial: "SN-OTHER");
        using var t = new TempFolder();
        var asked = new List<string>();
        var vm = Dialog(await CtSeries(t), unit, asked, answer: true);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Single(asked);
        Assert.Null(vm.ValidationMessage);
        Assert.Single(ImageSeriesManager.ForUnit(unit.id!.Value));
    }

    [AvaloniaFact]
    public async Task The_matching_unit_saves_without_asking()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit(serial: "SYN-DEVICE");
        using var t = new TempFolder();
        var asked = new List<string>();
        var vm = Dialog(await CtSeries(t), unit, asked, answer: false);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(asked);
        Assert.Single(ImageSeriesManager.ForUnit(unit.id!.Value));
    }
}
