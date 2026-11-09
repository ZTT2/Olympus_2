using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The one way the shielding design editor tests build an editor for a signed-in physicist.</summary>
internal static class ShieldingEditorTestHelper
{
    public static ShieldingDesignEditorViewModel NewEditor(Sites site, Units unit,
        ShieldingEditorMode mode = ShieldingEditorMode.Create, ShieldingDesign? design = null)
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        return new ShieldingDesignEditorViewModel(mode, site, unit, design, new DialogManager());
    }
}