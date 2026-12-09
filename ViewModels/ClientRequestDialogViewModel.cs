using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Request a visit / Request a retest as a dialog, for the pages without the Client Report Viewer's side sheet (the Client
/// Dashboard and Daily QC's Tell my physicist / Ask for checks): the same <see cref="ClientRequestViewModel"/> body in a card.
/// </summary>
public sealed class ClientRequestDialogViewModel : ViewModelBase
{
    public ClientRequestDialogViewModel(DialogManager dialog, int siteId, string siteName, Units? unit)
    {
        Request = new ClientRequestViewModel(siteId, siteName, unit, [], null, sent =>
        {
            if (sent) dialog.Close(this, new CloseDialogOptions { Success = true });
            else dialog.Close(this);
        });
    }

    /// <summary>The request being written (its dates, note, Send and Cancel).</summary>
    public ClientRequestViewModel Request { get; }
}
