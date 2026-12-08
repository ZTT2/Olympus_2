using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Olympus_2.Services.Maps;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The Dashboard's planning dialogs: Plan Week, Physicist Workload and Site Map (viewers).</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchPlanningDialogs = new()
    {
        [typeof(WeekPlanView)] = _ =>
        {
            var me = new User { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator };
            return new WeekPlanViewModel(new DialogManager(), new WeekPlanInput(Array.Empty<DueItem>(), new HashSet<int>(),
                new HashSet<string>(), new[] { me }, me, DateTime.Today));
        },
        [typeof(WorkloadView)] = _ => new WorkloadViewModel(new DialogManager(),
            new User { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator }, new[] { "Pat Smith" }),
        [typeof(SiteMapView)] = _ => new SiteMapViewModel(new DialogManager(),
            new User { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator },
            () => new SiteMapInput(Array.Empty<Sites>(), Array.Empty<DueItem>(), new Dictionary<int, WorkState>()),
            NoMapTiles.Instance, new Geocoder()),
    };
}
