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
        [typeof(InstrumentBookingView)] = _ => new InstrumentBookingViewModel(new DialogManager(), new TestInstrument { Id = 1, Name = "Piranha" }, 1, "Ann Lee"),
        [typeof(ConstancyReadingView)] = _ => new ConstancyReadingViewModel(new DialogManager(),
            new TestInstrument { Id = 1, Name = "Cs-137 rod", Category = TestInstrument.CheckSourceCategory }, []),
        [typeof(SendToLabView)] = _ => new SendToLabViewModel(new DialogManager(), new TestInstrument { Id = 1, Name = "Piranha" }),
        [typeof(InstrumentLogEntryView)] = _ => new InstrumentLogEntryViewModel(new DialogManager(),
            new TestInstrument { Id = 1, Name = "RadEye", Category = TestInstrument.SurveyMeterCategory }, []),
        [typeof(ShipmentListView)] = _ => new ShipmentListViewModel(new DialogManager(),
            [new TestInstrument { Id = 1, Name = "Piranha", SerialNumber = "P1", CalibrationDue = DateTime.Today }], DateTime.Today),
        [typeof(SourceInventoryView)] = _ => new SourceInventoryViewModel(new DialogManager(), [], canEdit: true, DateTime.Today),
        [typeof(PackingListView)] = _ => new PackingListViewModel(new DialogManager(), new PackingListData([], [], [], []), 1,
            DateTime.Today, new Olympus_2.Services.PackingLoadStore(() => Path.Combine(Path.GetTempPath(), "olympus-packing-anatomy.json"))),
    };
}
