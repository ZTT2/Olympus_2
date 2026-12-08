using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The Test Equipment page's kits, booking and constancy-reading dialogs.</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchEquipmentDialogs = new()
    {
        [typeof(InstrumentKitsView)] = _ => new InstrumentKitsViewModel(new DialogManager()),
        [typeof(InstrumentBookingView)] = _ => new InstrumentBookingViewModel(new DialogManager(), new TestInstrument { Id = 1, Name = "Piranha" }, 1, "Ann Lee"),
        [typeof(ConstancyReadingView)] = _ => new ConstancyReadingViewModel(new DialogManager(),
            new TestInstrument { Id = 1, Name = "Cs-137 rod", Category = TestInstrument.CheckSourceCategory }, []),
    };
}
