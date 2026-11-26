using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Designer;
public class PageCopyRenameGuardTests
{
    [AvaloniaFact] public void Save_To_Library_copies_a_test_that_owns_a_page()
    {
        using var db = TestDatabase.Create(includeSuites: true); var t = new SuiteTest { Id = "a" }; var vm = new LibraryViewModel();
        var entry = vm.SaveToLibrary(t,"CT",new() { Pages = { new() { Test = "A" } } }); Assert.NotNull(entry); Assert.Single(entry!.Pages);
    }
    [AvaloniaFact] public void Save_To_Library_copies_a_test_that_reads_a_page()
    {
        using var db = TestDatabase.Create(includeSuites: true); var vm = new LibraryViewModel(); var entry = vm.SaveToLibrary(new() { Id = "r", Name = "Reader", Formula = "{data.p.x}" },"CT"); Assert.NotNull(entry); Assert.Equal("{data.p.x}",entry!.Test.Formula); Assert.Empty(entry.Pages);
    }
    [AvaloniaFact] public void Rename_rewrites_the_page_test_in_the_base_and_a_layer_addPage()
    {
        using var db = TestDatabase.Create(); var t = new SuiteTest { Id = "a", Name = "A" };
        var d = new SuiteDefinition { Tests = { t }, Pages = { new() { Id = "p", Test = "A" }, new() { Id = "q", Test = "b" } }, Overrides = { new() { Make = "Acme", Ops = { new() { Op = OverrideOp.AddPage, Page = new() { Id = "extra", Test = "a" } } } } } };
        using var vm = new TestEditorViewModel(t,() => {},context:new() { Definition = d, CountResults = _ => (0,0), IsPublished = _ => true });
        vm.NewId = "renamed"; vm.ApplyRenameCommand.Execute(null); Assert.Equal("renamed",t.Id); Assert.Equal("renamed",d.Pages[0].Test); Assert.Equal("b",d.Pages[1].Test); Assert.Equal("renamed",d.Overrides[0].Ops[0].Page!.Test);
    }
    [AvaloniaFact] public void Add_To_Suite_copies_a_library_test_that_reads_a_page()
    {
        using var db = TestDatabase.Create(includeSuites:true); db.SkipAdminPasswordChange(); GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var id = TestLibrary.Save("Page reader","CT",new SuiteTest { Id = "a", Formula = "{data.p.x}" });
            var vm = new LibraryViewModel(); var d = new SuiteDraftViewModel(0,new());
            var added = vm.AddToSuite(TestLibrary.Get(id)!,d); Assert.NotNull(added); Assert.Equal("{data.p.x}",added!.Formula); Assert.Single(d.Definition.Tests); Assert.Same(added,d.Definition.Tests[0]); Assert.Empty(d.Definition.Pages);
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
