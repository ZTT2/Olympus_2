using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Every page the sidebar can open must construct without throwing. TreeDataGrid parses its column lambdas when the
/// page is built, so a column the binding parser can't handle (for example a method call on an int or DateTime,
/// such as <c>r => r.Days.ToString()</c>) only fails at the moment the user clicks the page.
/// </summary>
public class PageOpeningTests
{
    public static TheoryData<string> Pages => new()
    {
        nameof(DashboardViewModel), nameof(EquipmentManagerViewModel), nameof(ResourceViewModel), nameof(ShieldingViewModel),
        nameof(AdminViewModel), nameof(SettingsViewModel), nameof(ClientReportViewerViewModel), nameof(TestEquipmentViewModel),
        nameof(QualityControlViewModel), nameof(DosimetryViewModel), nameof(FollowUpsViewModel), nameof(HealthSystemsViewModel), nameof(Olympus_2.ViewModels.Money.AgreementsViewModel), nameof(UnitTestingViewModel), nameof(DicomViewerViewModel),
        nameof(TestSuitesViewModel), nameof(ReportTemplatesViewModel), nameof(Olympus_2.ViewModels.Boards.BoardsViewModel),
        nameof(Olympus_2.ViewModels.Simulation.SimulationViewModel), nameof(SimMedViewModel), nameof(CbtViewModel), nameof(SimPhysicsViewModel), nameof(SiteWorkspaceViewModel),
        nameof(ClientDashboardViewModel), nameof(DailyQcViewModel), nameof(Olympus_2.ViewModels.Messages.MessagesViewModel),
        nameof(Olympus_2.ViewModels.Compliance.ComplianceViewModel), nameof(Olympus_2.ViewModels.Compliance.LogbookViewModel),
    };

    private static object Open(string page) => page switch
    {
        nameof(DashboardViewModel) => new DashboardViewModel(),
        nameof(EquipmentManagerViewModel) => new EquipmentManagerViewModel(),
        nameof(ResourceViewModel) => new ResourceViewModel(),
        nameof(ShieldingViewModel) => new ShieldingViewModel(),
        nameof(AdminViewModel) => new AdminViewModel(),
        nameof(SettingsViewModel) => new SettingsViewModel(),
        nameof(ClientReportViewerViewModel) => new ClientReportViewerViewModel(),
        nameof(TestEquipmentViewModel) => new TestEquipmentViewModel(),
        nameof(QualityControlViewModel) => new QualityControlViewModel(),
        nameof(DosimetryViewModel) => new DosimetryViewModel(),
        nameof(FollowUpsViewModel) => new FollowUpsViewModel(),
        nameof(HealthSystemsViewModel) => new HealthSystemsViewModel(),
        nameof(Olympus_2.ViewModels.Money.AgreementsViewModel) => new Olympus_2.ViewModels.Money.AgreementsViewModel(),
        nameof(DicomViewerViewModel) => new DicomViewerViewModel(),
        nameof(TestSuitesViewModel) => new TestSuitesViewModel(),
        nameof(ReportTemplatesViewModel) => new ReportTemplatesViewModel(),
        nameof(Olympus_2.ViewModels.Boards.BoardsViewModel) => new Olympus_2.ViewModels.Boards.BoardsViewModel(),
        nameof(Olympus_2.ViewModels.Simulation.SimulationViewModel) => new Olympus_2.ViewModels.Simulation.SimulationViewModel(),
        nameof(SimMedViewModel) => new SimMedViewModel(),
        nameof(CbtViewModel) => new CbtViewModel(),
        nameof(SimPhysicsViewModel) => new SimPhysicsViewModel(),
        nameof(SiteWorkspaceViewModel) => new SiteWorkspaceViewModel(),
        nameof(ClientDashboardViewModel) => new ClientDashboardViewModel(),
        nameof(DailyQcViewModel) => new DailyQcViewModel(),
        nameof(Olympus_2.ViewModels.Messages.MessagesViewModel) => new Olympus_2.ViewModels.Messages.MessagesViewModel(),
        nameof(Olympus_2.ViewModels.Compliance.ComplianceViewModel) => new Olympus_2.ViewModels.Compliance.ComplianceViewModel(),
        nameof(Olympus_2.ViewModels.Compliance.LogbookViewModel) => new Olympus_2.ViewModels.Compliance.LogbookViewModel(),
        nameof(UnitTestingViewModel) => new UnitTestingViewModel(new DialogManager(), false, (_, _, _) => { }),
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
    };

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public void Every_page_opens_without_an_error(string page)
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            Assert.NotNull(Open(page));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Test_Suites_opens_a_schema_4_draft_with_a_page_on_the_Input_Pages_screen()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var suite = SuiteManager.GetSuiteByModality("CT")!;
            var draft = SuiteManager.CreateDraft(suite.Id, null);
            var definition = SuiteDefinition.FromJson(draft.Definition);
            definition.Pages.Add(new SuitePage
            {
                Id = "kvpRun",
                Name = "Tube potential by technique",
                Test = definition.Tests.FirstOrDefault()?.Id ?? "kvpAccuracy",
            });
            SuiteManager.SaveDraft(draft.Id, definition);

            var page = new TestSuitesViewModel();
            page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
            page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == draft.Id);
            Assert.NotNull(page.Draft);
            Assert.Single(page.Draft!.Definition.Pages);

            await page.ShowScreenCommand.ExecuteAsync(SuiteScreen.InputPages);

            Assert.Equal(SuiteScreen.InputPages, page.Screen);
            Assert.True(page.IsInputPagesScreen);
            Assert.NotNull(page.InputPages);
            page.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
