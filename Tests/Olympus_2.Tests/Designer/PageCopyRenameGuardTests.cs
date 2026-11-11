using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Designer;
public class PageCopyRenameGuardTests
{
    [AvaloniaFact] public void Save_To_Library_refuses_a_test_that_owns_a_page()
    {
        using var db = TestDatabase.Create(); var t = new SuiteTest { Id = "a" }; var vm = new LibraryViewModel();
        Assert.Null(vm.SaveToLibrary(t,"CT",new() { Pages = { new() { Test = "A" } } })); Assert.Equal(PageGuard.RefusalMessage,vm.Notice);
    }
    [AvaloniaFact] public void Save_To_Library_refuses_a_test_that_reads_a_page()
    {
        using var db = TestDatabase.Create(); var vm = new LibraryViewModel(); Assert.Null(vm.SaveToLibrary(new() { Formula = "{data.p.x}" },"CT")); Assert.Equal(PageGuard.RefusalMessage,vm.Notice);
    }
    [AvaloniaFact] public void Rename_rewrites_the_page_test_in_the_base_and_a_layer_addPage()
    {
        using var db = TestDatabase.Create(); var t = new SuiteTest { Id = "a", Name = "A" };
        var d = new SuiteDefinition { Tests = { t }, Pages = { new() { Id = "p", Test = "A" }, new() { Id = "q", Test = "b" } }, Overrides = { new() { Make = "Acme", Ops = { new() { Op = OverrideOp.AddPage, Page = new() { Id = "extra", Test = "a" } } } } } };
        using var vm = new TestEditorViewModel(t,() => {},context:new() { Definition = d, CountResults = _ => (0,0), IsPublished = _ => true });
        vm.NewId = "renamed"; vm.ApplyRenameCommand.Execute(null); Assert.Equal("renamed",t.Id); Assert.Equal("renamed",d.Pages[0].Test); Assert.Equal("b",d.Pages[1].Test); Assert.Equal("renamed",d.Overrides[0].Ops[0].Page!.Test);
    }
    [AvaloniaFact] public void Add_To_Suite_refuses_a_library_test_that_reads_a_page()
    {
        using var db = TestDatabase.Create(includeSuites:true); db.SkipAdminPasswordChange(); GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var id = TestLibrary.Save("Page reader","CT",new SuiteTest { Id = "a", Formula = "{data.p.x}" });
            var vm = new LibraryViewModel(); var d = new SuiteDraftViewModel(new SuiteManager(),0,new());
            Assert.Null(vm.AddToSuite(TestLibrary.Get(id)!,d)); Assert.Empty(d.Definition.Tests); Assert.Equal(PageGuard.RefusalMessage,vm.Notice);
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
