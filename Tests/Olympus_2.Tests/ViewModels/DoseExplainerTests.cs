using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>B3.09: the patient dose page of a unit: drafted, compared with background, published at a fixed code, taken down, and its poster.</summary>
public class DoseExplainerTests
{
    [Theory]
    [InlineData(0.001, "less than one day of natural background radiation")]
    [InlineData(0.1, "about 12 days of natural background radiation")]
    [InlineData(1.4, "about 6 months of natural background radiation")]
    [InlineData(10, "about 3.3 years of natural background radiation")]
    public void A_dose_is_compared_with_natural_background(double msv, string text) => Assert.Equal(text, DoseExplainers.Comparison(msv));

    [Fact]
    public void A_ct_unit_uses_its_own_median_where_it_has_enough_studies_and_typical_values_elsewhere()
    {
        var ct = new Units { id = 7, Modality = "CT" };
        var studies = Enumerable.Range(0, 5).Select(i => new DoseMonitoringStudy { UnitId = 7, Protocol = "Head routine", DlpMgyCm = 900 + i * 50 }).ToList();
        var draft = DoseExplainers.Draft(ct, studies);
        Assert.Equal(("CT head", 2.1, "Median of 5 studies on this unit"), draft[0]);   // median 1000 mGy·cm × 0.0021
        Assert.Equal(("CT chest", 7.0, DoseExplainers.BuiltInSource), draft[1]);
        Assert.Equal(5, DoseExplainers.Draft(new Units { id = 1, Modality = "X-Ray (Room)" }, []).Count);
        Assert.Empty(DoseExplainers.Draft(new Units { id = 2, Modality = "MRI" }, []));
    }

    [Fact]
    public void A_page_keeps_its_code_when_published_again_and_only_staff_publish_it()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var id = unit.id!.Value;
            var content = new DoseExplainerContent("Practice", "Ysio", null, [new DoseExplainerRow("Chest X-ray", "0.1 mSv", DoseExplainers.Comparison(0.1), "Typical adult value")]);
            var code = DoseExplainers.Publish(id, content, GlobalConfig.currentUser!, DateTime.Now);
            Assert.True(DoseExplainerPages.IsCode(code));
            DoseExplainers.Revoke(id, GlobalConfig.currentUser!, DateTime.Now);
            Assert.False(DoseExplainers.For(id)!.IsPublished);
            Assert.Equal(code, DoseExplainers.Publish(id, content with { Unit = "Ysio, room 3" }, GlobalConfig.currentUser!, DateTime.Now));
            Assert.Equal("Ysio, room 3", DoseExplainers.For(id)!.Content!.Unit);
            Assert.Throws<ArgumentException>(() => DoseExplainers.Publish(id, content with { Rows = [] }, GlobalConfig.currentUser!, DateTime.Now));
            Assert.Throws<UnauthorizedAccessException>(() => DoseExplainers.Publish(id, content, new User { AccessLevel = AccessLevels.Client, UserId = 99 }, DateTime.Now));

            var pdf = DoseExplainerPoster.Pdf(DoseExplainers.For(id)!.Content!, "https://sync.example/dose/" + code, new ReportLetterhead("Practice", [], null));
            Assert.True(pdf.Length > 1000);

            EquipmentManager.DeleteUnit(id);
            Assert.Null(DoseExplainers.For(id));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_dialog_drafts_checks_and_publishes_the_page()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin();
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            DoseExplainerContent? published = null;
            var vm = new DoseExplainerViewModel(new DialogManager(), [new DoseExplainerUnit(unit, "Ysio")], [], unit.id)
            {
                ServiceRoot = () => new Uri("https://sync.example/"),
                LinksOn = () => true,
                PracticeName = () => "Bright Physics",
                Publish = (id, content) =>
                {
                    published = content;
                    return DoseExplainers.Publish(id, content, GlobalConfig.currentUser!, DateTime.Now);
                },
            };
            Assert.Equal(5, vm.Lines.Count);
            Assert.Equal("Not published yet.", vm.StatusText);

            vm.Lines[0].Dose = "lots";
            vm.PublishPageCommand.Execute(null);
            Assert.StartsWith("Enter the dose of", vm.ValidationMessage);
            Assert.Null(published);

            vm.Lines[0].Dose = "0.05";
            Assert.Equal("about 6 days of natural background radiation", vm.Lines[0].Comparison);
            vm.RemoveLineCommand.Execute(vm.Lines[^1]);
            vm.PublishPageCommand.Execute(null);
            Assert.Null(vm.ValidationMessage);
            Assert.Equal(("Bright Physics", 4, "0.05 mSv"), (published!.Practice, published.Rows.Count, published.Rows[0].Dose));
            Assert.True(vm.IsPublished);
            Assert.StartsWith("https://sync.example/dose/", vm.Address);

            var off = new DoseExplainerViewModel(new DialogManager(), [new DoseExplainerUnit(unit, "Ysio")], [], unit.id) { ServiceRoot = () => null };
            off.PublishPageCommand.Execute(null);
            Assert.Equal(ExpiringLinkCalls.NoServiceText, off.ValidationMessage);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
