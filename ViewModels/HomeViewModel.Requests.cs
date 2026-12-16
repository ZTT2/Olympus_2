using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Runs what the taskbar list or the key for every program asked for (Q85), as the signed-in account and with its rights.</summary>
public partial class HomeViewModel
{
    internal void Take(AppRequest request)
    {
        _commandBar?.Close();   // it would cover what the request opens
        switch (request.Kind)
        {
            case AppRequestKind.OpenUnit when request.Value is { } uid:
                ShellPlace? unit = null;
                Attempt(() => unit = DesktopShortcuts.FindUnit(uid, GlobalConfig.currentUser), "Could not read the unit.");
                if (unit is null) UserNotices.Info("Unit not opened", "This unit is not here any more, or your account can't open it.");
                else OpenRecordTab(unit, null);
                break;
            case AppRequestKind.NewFollowUp when CanOpenPhysicistApplications && ClientAccess.CanEdit(GlobalConfig.currentUser):
                Open<FollowUpsViewModel>(ApplicationPageNames.FollowUps, "Follow-ups", page =>
                    WhenShown(() => page.RaiseForSeveralUnitsCommand.Execute(null)));
                break;
            case AppRequestKind.NewFollowUp:
                UserNotices.Info("New follow-up", "Your account can't add follow-ups.");
                break;
            case AppRequestKind.QuickCapture:
                QuickCapture.OpenForKey();
                break;
        }
    }
}
