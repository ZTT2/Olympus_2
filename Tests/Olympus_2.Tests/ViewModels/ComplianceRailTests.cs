using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Compliance;
using Xunit;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Compliance vertical rail lazy-loading and Needs Attention scan on <see cref="ComplianceViewModel"/>.</summary>
public class ComplianceRailTests
{
    [AvaloniaFact]
    public void Refresh_loads_only_selected_tab_and_show_attention_loads_all_tabs()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = Admin;
        try
        {
            var vm = new ComplianceViewModel();
            Assert.True(vm.Tabs[0].IsLoaded);
            Assert.True(vm.Tabs.Skip(1).All(t => !t.IsLoaded));
            Assert.False(vm.ShowingAttention);
            Assert.False(vm.AttentionScanned);

            vm.ShowAttentionCommand.Execute(null);
            Assert.True(vm.ShowingAttention);
            Assert.True(vm.AttentionScanned);
            Assert.True(vm.Tabs.All(t => t.IsLoaded));

            vm.SelectSectionCommand.Execute(vm.Tabs[1]);
            Assert.False(vm.ShowingAttention);
            Assert.True(vm.Tabs[1].IsSelected);
            Assert.False(vm.Tabs[0].IsSelected);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
