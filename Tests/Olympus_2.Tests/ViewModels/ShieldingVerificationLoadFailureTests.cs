using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The shielding verification editor's one load after it opens: the instrument inventory (re-read after a check source is saved).</summary>
public class ShieldingVerificationLoadFailureTests
{
    [AvaloniaFact]
    public void Verification_editor_keeps_its_instruments_and_shows_an_error_when_the_inventory_reload_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            db.SkipAdminPasswordChange();
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var (site, unit) = db.AddSiteAndUnit();
            var designId = ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
                FloorplanData = new FloorplanModel().ToJson(),
                Barriers = { new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" } }
            });
            var source = new TestInstrument
            {
                Name = "Cs-137 check source", Category = TestInstrument.CheckSourceCategory, SerialNumber = "CS-1", Nuclide = "Cs-137",
                Activity = 10, ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = new DateTime(2020, 1, 1),
                CalibrationDue = DateTime.Today.AddYears(1)
            };
            InstrumentManager.Save(source);

            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, ShieldingManager.GetDesign(designId)!, null);
            Assert.Single(editor.CheckSources);
            Assert.False(editor.Loading.HasError);

            db.RenameTable("TestInstruments", "TestInstruments_x");
            editor.CheckSourceSaved(null);

            Assert.Single(editor.CheckSources);
            Assert.True(editor.Loading.HasError);

            db.RenameTable("TestInstruments_x", "TestInstruments");
            editor.Loading.RetryCommand.Execute(null);

            Assert.Single(editor.CheckSources);
            Assert.False(editor.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
