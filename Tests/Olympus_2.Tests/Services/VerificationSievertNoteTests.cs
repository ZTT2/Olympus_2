using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>
/// A04-22 (WP-72): a verification read in µSv or µSv/h says that µSv readings are compared as µGy, in the editor and on
/// the report (signed ones too); the comparison itself is unchanged.
/// </summary>
public class VerificationSievertNoteTests
{
    private const string Note = "µSv readings are compared as µGy (no H*(10)/Ka conversion applied).";

    [Theory]
    [InlineData(ReadingUnits.MicroSievertPerHour, true)]
    [InlineData(ReadingUnits.MicroSievert, true)]
    [InlineData(ReadingUnits.MicroGrayPerHour, false)]
    [InlineData(ReadingUnits.MicroGray, false)]
    [InlineData(ReadingUnits.MilliRoentgenPerHour, false)]
    [InlineData(ReadingUnits.MicroRoentgen, false)]
    [InlineData(ReadingUnits.CountsPerMinute, false)]
    [InlineData(null, false)]
    public void The_note_is_given_only_for_a_microsievert_unit(string? unit, bool noted)
    {
        Assert.Equal(noted ? Note : null, ReadingUnits.ComparisonNote(unit));
        Assert.Equal(noted ? Note : null, ShieldingVerificationReportService.ReadingUnitNote(new ShieldingVerification { ReadingUnit = unit! }));
    }

    [Theory]
    [InlineData(ReadingUnits.MicroSievertPerHour)]
    [InlineData(ReadingUnits.MicroSievert)]
    public void Characterisation_microsievert_is_still_converted_as_microgray(string unit)
    {
        Assert.Equal(12.5, ReadingUnits.ToMicroGray(12.5, unit));
        Assert.Equal(12.5, ReadingUnits.FromMicroGray(12.5, unit));
    }

    [Fact]
    public void A_signed_verification_prints_the_note_too()
    {
        var signed = new ShieldingVerification { ReadingUnit = ReadingUnits.MicroSievertPerHour, SignedDate = new DateTime(2026, 11, 1), SignedBy = "T" };
        Assert.True(signed.IsSigned);
        Assert.Equal(Note, ShieldingVerificationReportService.ReadingUnitNote(signed));
        Assert.NotEmpty(ShieldingVerificationReportService.GeneratePdf(new ShieldingVerificationReportData(new Sites { Name = "Site" },
            new Units { Make = "GE", Model = "M", SerialNumber = "SN" }, new ShieldingDesign { Name = "Room" }, signed, null, [])));
    }

    [AvaloniaFact]
    public void The_editor_shows_the_note_while_the_unit_is_microsievert()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        var v = new ShieldingVerification
        {
            DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            ReadingUnit = ReadingUnits.MicroGrayPerHour, Barriers = ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!)
        };
        ShieldingVerificationManager.Save(v);
        try
        {
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, ShieldingManager.GetDesign(designId)!,
                ShieldingVerificationManager.Get(v.Id!.Value));
            Assert.Null(editor.ReadingUnitNote);

            var changed = new List<string?>();
            editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            editor.ReadingUnit = ReadingUnits.MicroSievertPerHour;

            Assert.Equal(Note, editor.ReadingUnitNote);
            Assert.Contains(nameof(ShieldingVerificationEditorViewModel.ReadingUnitNote), changed);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
