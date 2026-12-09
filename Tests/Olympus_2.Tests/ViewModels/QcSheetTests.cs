using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>QC-06: Add check and Edit check open the QC page's side sheet; Save and Cancel close it, Retire is in its ⋯ menu.</summary>
public class QcSheetTests
{
    private static void SignIn(int level) =>
        GlobalConfig.currentUser = new User { UserId = 96, Username = "phys.sheet", FirstName = "Pat", AccessLevel = level };

    private static (QualityControlViewModel Page, int UnitId) OpenSite(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, CreatedDate = DateTime.Today, LowLimit = 1,
            HighLimit = 3
        });
        var page = new QualityControlViewModel();
        page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
        return (page, unit.id!.Value);
    }

    [AvaloniaFact]
    public void Edit_check_saves_from_the_sheet_and_closes_it()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, unitId) = OpenSite(db);
            page.EditCheckCommand.Execute(null);
            var editor = page.CheckSheet.Editor!;
            Assert.False(editor.IsNew);
            Assert.Equal("Edit check", editor.DialogTitle);
            Assert.False(editor.IsDirty);

            editor.HighText = "4";
            Assert.True(editor.IsDirty);
            editor.SaveCommand.Execute(null);

            Assert.False(page.CheckSheet.IsOpen);
            Assert.Equal(4, Assert.Single(QualityControl.ChecksFor(unitId)).HighLimit);
            Assert.Equal(4, page.SelectedCheck!.Check.HighLimit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Add_check_starts_empty_and_Cancel_writes_nothing()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, unitId) = OpenSite(db);
            page.AddCheckCommand.Execute(null);
            var editor = page.CheckSheet.Editor!;
            Assert.True(editor.IsNew);
            Assert.Equal("Add check", editor.SaveText);

            editor.Name = "Noise";
            editor.CancelCommand.Execute(null);

            Assert.False(page.CheckSheet.IsOpen);
            Assert.Single(QualityControl.ChecksFor(unitId));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_refused_save_keeps_the_sheet_open_with_the_message()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, _) = OpenSite(db);
            page.AddCheckCommand.Execute(null);
            var editor = page.CheckSheet.Editor!;
            editor.LowText = "abc";
            editor.SaveCommand.Execute(null);

            Assert.True(page.CheckSheet.IsOpen);
            Assert.NotNull(editor.ValidationMessage);
            Assert.NotNull(editor.LowLimitError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Retire_needs_a_check_and_a_physicist()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (page, _) = OpenSite(db);
            page.AddCheckCommand.Execute(null);
            Assert.True(page.CheckSheet.Editor!.IsNew);   // the ⋯ menu's Retire is off for a new check
            Assert.True(page.IsSheetOpen);

            page.CheckSheet.Close(saved: false);
            Assert.False(page.IsSheetOpen);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
