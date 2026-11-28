using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>WP-50 sweep of slice A18: the P3 view-model findings that a test reproduced (A18-10, -15, -16, -25).</summary>
public class Wp50A18Tests
{
    [Fact]
    public void A18_10_A_sign_in_that_cannot_be_recorded_is_unavailable_not_a_wrong_password()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Db.Execute("CREATE TRIGGER block_users BEFORE UPDATE ON Users BEGIN SELECT RAISE(ABORT, 'blocked'); END");

        var result = UserAuthentication.SignIn("Admin", "Admin", out var account);

        Assert.Equal(SignInResult.Unavailable, result);
        Assert.Null(account);
        Assert.Null(GlobalConfig.currentUser);
        Assert.Equal(SignInResult.Failed, UserAuthentication.SignIn("Admin", "wrong-password", out _));
    }

    [AvaloniaFact]
    public void A18_15_The_check_editor_leaves_the_check_it_was_opened_on_unchanged_when_the_save_is_refused()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Output", Frequency = QcCheck.Daily, LowLimit = 1, HighLimit = 3, Units = "mGy" });
        var shown = QualityControl.ChecksFor(unit.id!.Value).Single(c => c.Id == id);
        var editor = new QcCheckEditorViewModel(new DialogManager(), shown) { Name = "", LowText = "", HighText = "", Units = "x" };

        editor.SaveCommand.Execute(null);

        Assert.NotNull(editor.ValidationMessage);
        Assert.Equal("Output", shown.Name);
        Assert.Equal((1d, 3d), (shown.LowLimit!.Value, shown.HighLimit!.Value));
        Assert.Equal("mGy", shown.Units);
    }

    [AvaloniaFact]
    public void A18_16_Add_standard_checks_stores_all_of_them_or_none()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var ct = new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "CT-A18-16" };
        Assert.True(EquipmentManager.AddUnit(ct));
        GlobalConfig.currentUser = new User { UserId = 92, Username = "phys.a18", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        try
        {
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == ct.id);
            Db.Execute("CREATE TRIGGER block_noise BEFORE INSERT ON QcChecks WHEN NEW.Name LIKE '%noise%' BEGIN SELECT RAISE(ABORT, 'blocked'); END");

            page.AddStandardChecksCommand.Execute(null);

            Assert.Empty(QualityControl.ChecksFor(ct.id!.Value));
            Assert.True(page.CanAddStandard);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task A18_25_A_context_whose_unit_is_gone_leaves_the_unit_choice_open()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2, size: 16);
        var scan = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, TestContext.Current.CancellationToken);

        var vm = new SaveSeriesViewModel(new DialogManager(), new[] { Assert.Single(scan.Series) }, new SaveSeriesContext(987654, null, null));

        Assert.Null(vm.SelectedUnit);
        Assert.True(vm.CanChooseUnit);
    }
}
