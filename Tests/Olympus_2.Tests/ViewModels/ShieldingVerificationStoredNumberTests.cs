using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// A19-09: the verification editor shows numbers with four decimals but stores them as they are. Opening and saving an unchanged
/// verification rewrites no number (bit for bit); a number the user types is stored as typed; a signed one is never rewritten.
/// </summary>
public class ShieldingVerificationStoredNumberTests
{
    /// <summary>Results the editor works out again on every save (from the inputs, which the first round trip must keep).</summary>
    private static readonly string[] Outputs =
    [
        nameof(ShieldingVerificationPoint.Transmission), nameof(ShieldingVerificationPoint.InferredLeadEquivalent),
        nameof(ShieldingVerificationPoint.SpecifiedLeadEquivalent), nameof(ShieldingVerificationBarrier.RequiredLeadEquivalent),
        nameof(ShieldingVerificationBarrier.VoidThreshold),
    ];

    /// <summary>A verification of one barrier with a point and a void, holding numbers four decimals can't show.</summary>
    private static (Sites Site, Units Unit, ShieldingDesign Design, int Id) Seed(TestDatabase db, string status = VerificationStatuses.Draft)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        var design = ShieldingManager.GetDesign(designId)!;
        var barriers = ShieldingVerificationManager.BarriersFromDesign(design);
        var barrier = barriers[0];
        barrier.InspectionHeight = 2.123456;
        barrier.VoidBaseline = 0.000123456;
        barrier.VoidThresholdFactor = 1.23456789;
        var v = new ShieldingVerification
        {
            DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            Status = status == VerificationStatuses.Draft ? VerificationStatuses.Draft : VerificationStatuses.Complete,
            Background = 0.000123456, ReferenceTolerancePercent = 12.345678, PassFraction = 0.0712345, XrayKvp = 80, XrayMas = 3.14159265,
            Barriers = barriers,
            Points =
            {
                new ShieldingVerificationPoint
                {
                    BarrierKey = barrier.BarrierKey, Label = "P1", SourceDistance = 1.23456789, DetectorDistance = 0.30000004, OpenDistance = 1.5000001,
                    OpenReading = 12.3456789, ShieldedReading = 0.00004, PointBackground = 0.0000123, CountTimeSeconds = 60.00001,
                }
            },
            Voids = { new ShieldingVoid { BarrierKey = barrier.BarrierKey, Label = "V1", HeightAboveFloor = 1.234567, Reading = 0.00004321 } },
        };
        ShieldingVerificationManager.Save(v);
        if (status == VerificationStatuses.Signed) ShieldingVerificationManager.Sign(v.Id!.Value, "T. Physicist", "DABR", DateTime.Today);
        return (site, unit, ShieldingManager.GetDesign(designId)!, v.Id!.Value);
    }

    private static ShieldingVerificationEditorViewModel Open(Sites site, Units unit, ShieldingDesign design, int id) =>
        new(new DialogManager(), site, unit, design, ShieldingVerificationManager.Get(id));

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("de-DE")]   // decimal comma: the shown text differs, the stored numbers must not
    public void Opening_and_saving_an_unchanged_verification_keeps_every_stored_number_bit_identical(string? culture)
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        using var scope = culture is null ? null : TestCulture.Use(culture);
        var (site, unit, design, id) = Seed(db);
        try
        {
            var seeded = ShieldingVerificationManager.Get(id)!;
            Assert.True(Open(site, unit, design, id).Save(VerificationStatuses.Draft));
            var once = ShieldingVerificationManager.Get(id)!;
            Assert.Equal(StoredNumberSnapshot.Of(seeded, Outputs), StoredNumberSnapshot.Of(once, Outputs));

            Assert.True(Open(site, unit, design, id).Save(VerificationStatuses.Draft));
            var twice = ShieldingVerificationManager.Get(id)!;
            Assert.Equal(StoredNumberSnapshot.Of(once), StoredNumberSnapshot.Of(twice));   // the results too
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_number_the_user_types_is_stored_as_typed_and_the_untouched_ones_stay()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit, design, id) = Seed(db);
        try
        {
            var editor = Open(site, unit, design, id);
            var point = editor.Barriers.Single().Points.Single();
            Assert.Equal("0", point.ShieldedReadingText);   // the display is unchanged: 0.00004 shows as 0
            point.ShieldedReadingText = "0.00005";
            editor.BackgroundText = "0.0002";
            var shown = point.OpenReadingText;
            point.OpenReadingText = shown + "9";          // an edit undone: the box reads as shown again and keeps the stored number
            point.OpenReadingText = shown;
            var tolerance = editor.TolerancePercentText;
            editor.TolerancePercentText = "";
            editor.TolerancePercentText = tolerance;
            Assert.True(editor.Save(VerificationStatuses.Draft), editor.ValidationMessage);

            var saved = ShieldingVerificationManager.Get(id)!;
            Assert.Equal(0.00005, saved.Points.Single().ShieldedReading);
            Assert.Equal(0.0002, saved.Background);
            Assert.Equal(12.3456789, saved.Points.Single().OpenReading);   // untouched
            Assert.Equal(0.0712345, saved.PassFraction);
            Assert.Equal(12.345678, saved.ReferenceTolerancePercent);
            Assert.Equal(0.00004321, saved.Voids.Single().Reading);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_signed_verification_is_never_rewritten_by_open_and_save()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit, design, id) = Seed(db, VerificationStatuses.Signed);
        try
        {
            var before = ShieldingVerificationManager.Get(id)!;
            var editor = Open(site, unit, design, id);
            Assert.False(editor.IsEditable);
            Assert.False(editor.Save(VerificationStatuses.Draft));

            var after = ShieldingVerificationManager.Get(id)!;
            Assert.Equal(StoredNumberSnapshot.Of(before), StoredNumberSnapshot.Of(after));
            Assert.Equal(before.ModifiedDate, after.ModifiedDate);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
