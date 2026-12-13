using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>Recover a Record… (ADM.19), with no backup to read.</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchRecordRecoveryDialogs = new()
    {
        [typeof(RecoverRecordView)] = _ => new RecoverRecordViewModel(new DialogManager(), [], null),
    };
}