using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

/// <summary>The shielding dialogs (batch "ShieldingDialogs").</summary>
public partial class DialogAnatomyTests
{
    /// <summary>The lead-equivalent review list: a viewer (Close only).</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchShieldingDialogs = new()
    {
        [typeof(ShieldingLeadEquivalentReviewView)] = _ => new ShieldingLeadEquivalentReviewViewModel(new DialogManager()),
        [typeof(ShieldingWallAssembliesView)] = _ => new ShieldingWallAssembliesViewModel(new DialogManager(), [], null, _ => { }, _ => { }),
    };
}
