using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.Views;

public partial class DialogAnatomyTests
{
    /// <summary>The database encryption dialogs (D148): the recovery key, and the recovery key of another computer's backup.</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchEncryptionDialogs = new()
    {
        [typeof(RecoveryKeyView)] = _ => RecoveryKeyViewModel.ForAdministrator(new DialogManager()),
        [typeof(BackupRecoveryKeyView)] = _ => new BackupRecoveryKeyViewModel(new DialogManager(), "x.db", "x.db"),
    };
}
