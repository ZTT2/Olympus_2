using System;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>A new site sets itself up (SWS-10): the setup card at the top of the Overview of a site with no units yet.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>
    /// The setup card of a site with no units (retired ones count: such a site is not new): one line per first step, each with
    /// its own button and "Done" once it is done. Null for a unit, or a site that has units.
    /// </summary>
    internal OverviewCard? SetupCard(WorkspaceRecordData r)
    {
        if (r.Unit is not null || r.AllSiteUnits.Count > 0 || r.Units.Count > 0) return null;
        var site = r.Site;
        var steps = new (string Title, string Hint, bool Done, Action Do)[]
        {
            ("Add units", "Add the site's units one by one, or import them from a CSV file on the Equipment Manager.", false,
                () => OpenUnitEditor(site, null)),
            ("Add a primary contact", "The person to call about this site.", r.Contacts.Any(c => c.IsPrimary), () => OpenContact(site, null)),
            ("Add the registration certificate", "Keep it on the Documents tab, with its expiry date.",
                r.Documents.Any(d => string.Equals(d.DocumentType, SiteDocumentTypes.All[0], StringComparison.OrdinalIgnoreCase)),
                () => OpenDocumentEditor(site, null)),
            ("Set the primary physicist", "Edit the site to choose who looks after it.", !string.IsNullOrWhiteSpace(site.Owner),
                () => OpenSiteEditor(site)),
            ("Plan the first visit", "Once the units are in, Start Visit tests the due ones one after another.", false, StartVisit)
        };
        var done = steps.Count(s => s.Done);
        return ListCard("Set up this site", $"{done} of {steps.Length} done",
            steps.Select(s => new OverviewItem(s.Title, s.Hint,
                s.Done ? WorkspaceBadge.Of(StatusBadgeCell.Pass, "Done") : WorkspaceBadge.Of(StatusBadgeCell.Neutral, "To do"),
                new RelayCommand(s.Do))).ToList(),
            string.Empty, null);
    }
}
