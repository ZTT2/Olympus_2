using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Email Service Desk… on a follow-up (Q90): a draft to the vendor, logged as a service call that fixes the follow-up.
public partial class FollowUpsViewModel
{
    private ServiceDeskEmailing? _serviceDesk;

    internal ServiceDeskEmailing ServiceDesk => _serviceDesk ??= new ServiceDeskEmailing(Dialog, (m, ok) => NotifyUser("Follow-ups", m, ok), () => Reload(keepEdits: true));

    /// <summary>The selected follow-up is open and its unit exists.</summary>
    public bool CanEmailServiceDesk => CanChange && Selected is { Unit.id: not null };

    [RelayCommand]
    private Task EmailServiceDesk(Control? anchor) =>
        CanEmailServiceDesk && Selected is { Issue.Id: var id } ? ServiceDesk.StartAsync(anchor, () => ServiceDeskEmail.ForFollowUp(id)) : Task.CompletedTask;
}
