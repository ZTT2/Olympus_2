using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Email Service Desk… on the Test Results tab (Q90): a draft to the vendor about the selected test's failed items.</summary>
public partial class UnitTestingViewModel
{
    private ServiceDeskEmailing? _serviceDesk;

    internal ServiceDeskEmailing ServiceDesk => _serviceDesk ??= new ServiceDeskEmailing(_dialog, (m, ok) => _notify("Testing", m, ok), Refresh);

    /// <summary>A failed test, or a draft (its saved readings may have failed already).</summary>
    public bool CanEmailServiceDesk => CanManage && SelectedSession is { Id: not null, IsImported: false } s && (!s.IsComplete || s.OverallResult == TestStatus.Fail);

    [RelayCommand]
    private Task EmailServiceDesk(Control? anchor) =>
        CanEmailServiceDesk && SelectedSession is { Id: { } id } ? ServiceDesk.StartAsync(anchor, () => ServiceDeskEmail.ForSession(id)) : Task.CompletedTask;
}
