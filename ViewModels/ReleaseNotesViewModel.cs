using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One modality's row in the release notes panel: the suite version change, the diff summary and the change notes in between.</summary>
public sealed class ReleaseNoteRow
{
    /// <summary>Creates a row.</summary>
    public ReleaseNoteRow(string modality, string versionChange, string summary, IReadOnlyList<string> notes)
    {
        Modality = modality;
        VersionChange = versionChange;
        Summary = summary;
        Notes = notes;
    }

    /// <summary>The modality, such as CT.</summary>
    public string Modality { get; }

    /// <summary>The suite version change, such as "v1 → v3", or "New suite" when the modality had no suite version in the release last seen.</summary>
    public string VersionChange { get; }

    /// <summary>The suite diff summary of the change, such as "1 changed (limits 1)".</summary>
    public string Summary { get; }

    /// <summary>The change notes of the suite versions in between, oldest first, each as "Version 2: note".</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>True when there is at least one change note.</summary>
    public bool HasNotes => Notes.Count > 0;
}

/// <summary>
/// The release notes panel, "What changed in your tests": shown after sign-in when the user's effective release (release pin,
/// else the practice default release) is not the one they last saw. Lists, per modality the user has units for, the suite
/// version change with the diff summary and the change notes of the versions in between. Read-only; Got It (or closing the
/// dialog) stores the release as seen. <see cref="CreateFor"/> makes the decision, so it is testable without the main window.
/// </summary>
public sealed partial class ReleaseNotesViewModel : ViewModelBase
{
    /// <summary>The dialog title.</summary>
    public const string PanelTitle = "What changed in your tests";

    /// <summary>The line a modality's row gets when its test report template version changed between the two releases.</summary>
    public const string ReportLayoutLine = "Report layout changed";

    private readonly DialogManager _dialog;
    private readonly ReleaseManager _releases;
    private readonly int _userId;
    private readonly int _releaseId;
    private bool _stored;

    /// <summary>Creates the panel for a user and the release to store as seen when it is dismissed.</summary>
    public ReleaseNotesViewModel(DialogManager dialog, ReleaseManager releases, int userId, int releaseId, string releaseName, IReadOnlyList<ReleaseNoteRow> rows)
    {
        _dialog = dialog;
        _releases = releases;
        _userId = userId;
        _releaseId = releaseId;
        ReleaseName = releaseName;
        Rows = rows;
    }

    /// <summary>The dialog title.</summary>
    public string Title => PanelTitle;

    /// <summary>The name of the release the user is now tested with.</summary>
    public string ReleaseName { get; }

    /// <summary>The line under the title.</summary>
    public string Intro => $"You are now tested with the release \"{ReleaseName}\". These are the changes since the release you last saw.";

    /// <summary>One row per modality whose suite version changed.</summary>
    public IReadOnlyList<ReleaseNoteRow> Rows { get; }

    /// <summary>The release stored as seen once the panel is dismissed (the user's effective release).</summary>
    public int ReleaseId => _releaseId;

    /// <summary>True once the release has been stored as seen.</summary>
    public bool IsStored => _stored;

    /// <summary>Stores the release as seen (once). Failures are logged: dismissing must never fail.</summary>
    public void MarkSeen()
    {
        if (_stored) return;
        try
        {
            _releases.SetNoticeSeen(_userId, _releaseId);
            _stored = true;
        }
        catch (DbException e) { LogService.Warn("Could not record that the release notes were seen", e); }
        catch (InvalidOperationException e) { LogService.Warn("Could not record that the release notes were seen", e); }
        catch (IOException e) { LogService.Warn("Could not record that the release notes were seen", e); }
    }

    /// <summary>Got It: stores the release as seen and closes the dialog.</summary>
    [RelayCommand]
    private void GotIt()
    {
        MarkSeen();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>
    /// Decides what to show a user who has just signed in; returns the panel, or null when nothing should be shown.
    /// The user's effective release is compared with the release they last saw: no effective release, or the same one, shows
    /// nothing; no earlier notice (the first sign-in after release notes came in) stores the effective release and shows
    /// nothing; a user who cannot edit (a client account) or who has no unit in a modality whose suite version changed stores
    /// it and shows nothing. Otherwise the release is NOT stored until the panel is dismissed. Never throws: a failure is logged.
    /// </summary>
    /// <param name="dialog">The dialog manager the panel closes through.</param>
    /// <param name="user">The user who signed in.</param>
    /// <param name="releases">The releases to read; the real ones when null.</param>
    /// <param name="suites">The suites to read; the real ones when null.</param>
    /// <param name="units">The units to take the modalities from; all units when null.</param>
    public static ReleaseNotesViewModel? CreateFor(DialogManager dialog, User? user, ReleaseManager? releases = null, SuiteManager? suites = null,
        IEnumerable<Units>? units = null)
    {
        if (user?.UserId is not { } userId) return null;
        try
        {
            releases ??= new ReleaseManager();
            if (releases.EffectiveRelease(userId) is not { } effective) return null;
            var notice = releases.GetNotice(userId);
            if (notice is null)
            {
                releases.SetNoticeSeen(userId, effective.Id);
                return null;
            }

            if (notice.ReleaseId == effective.Id) return null;
            if (!ClientAccess.CanEdit(user))
            {
                releases.SetNoticeSeen(userId, effective.Id);
                return null;
            }

            suites ??= new SuiteManager();
            var modalities = (units ?? EquipmentManager.GetUnits())
                .Select(u => Modalities.Normalize(u.Modality))
                .Where(m => m is not null).Select(m => m!)
                .Distinct(StringComparer.Ordinal).OrderBy(m => m, StringComparer.Ordinal).ToList();
            var rows = BuildRows(releases, suites, notice.ReleaseId, effective.Id, modalities);
            if (rows.Count == 0)
            {
                releases.SetNoticeSeen(userId, effective.Id);
                return null;
            }

            return new ReleaseNotesViewModel(dialog, releases, userId, effective.Id, effective.Name, rows);
        }
        catch (DbException e) { return Failed(e); }
        catch (InvalidOperationException e) { return Failed(e); }
        catch (IOException e) { return Failed(e); }
        catch (JsonException e) { return Failed(e); }   // a published suite definition that cannot be read
    }

    /// <summary>A failed check is logged and shows nothing: signing in must never be blocked by the release notes.</summary>
    private static ReleaseNotesViewModel? Failed(Exception e)
    {
        LogService.Warn("Could not check the release notes after sign-in", e);
        return null;
    }

    private static List<ReleaseNoteRow> BuildRows(ReleaseManager releases, SuiteManager suites, int oldReleaseId, int newReleaseId, IEnumerable<string> modalities)
    {
        var oldItems = releases.GetItems(oldReleaseId);
        var newItems = releases.GetItems(newReleaseId);
        var layoutChanged = ReleaseDiff.CompareTemplates(oldItems, newItems).Select(c => c.Modality).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = new List<ReleaseNoteRow>();
        foreach (var modality in modalities)
        {
            var newItem = newItems.FirstOrDefault(i => i.Modality == modality);
            if (newItem is null) continue;
            var oldItem = oldItems.FirstOrDefault(i => i.Modality == modality);
            var reportLayout = layoutChanged.Contains(modality);
            var sameSuite = oldItem?.SuiteVersionId == newItem.SuiteVersionId;
            if (sameSuite && !reportLayout) continue;
            if (sameSuite)
            {
                // Only the report template changed: the suite rows say so, the layout line is the change.
                rows.Add(new ReleaseNoteRow(modality, "Suite unchanged", "No test changes", new[] { ReportLayoutLine }));
                continue;
            }

            if (suites.GetVersion(newItem.SuiteVersionId) is not { } newVersion) continue;
            var oldVersion = oldItem is null ? null : suites.GetVersion(oldItem.SuiteVersionId);

            if (oldVersion is null)
            {
                var note = string.IsNullOrWhiteSpace(newVersion.ChangeNote) ? Array.Empty<string>() : new[] { NoteText(newVersion) };
                rows.Add(new ReleaseNoteRow(modality, "New suite", $"New suite, version {newVersion.VersionNumber}", note));
                continue;
            }

            var summary = SuiteDiff.Compare(oldVersion.ParseDefinition(), newVersion.ParseDefinition()).Summary();
            var notes = new List<string>();
            if (oldVersion.VersionNumber is { } lo && newVersion.VersionNumber is { } hi && oldVersion.SuiteId == newVersion.SuiteId)
            {
                notes = suites.GetVersions(newVersion.SuiteId)
                    .Where(v => v.State != SuiteStates.Draft && v.VersionNumber > lo && v.VersionNumber <= hi && !string.IsNullOrWhiteSpace(v.ChangeNote))
                    .OrderBy(v => v.VersionNumber).Select(NoteText).ToList();
            }

            if (reportLayout) notes.Add(ReportLayoutLine);
            rows.Add(new ReleaseNoteRow(modality, $"v{oldVersion.VersionNumber} → v{newVersion.VersionNumber}", summary, notes));
        }

        return rows;
    }

    private static string NoteText(SuiteVersion version) => $"Version {version.VersionNumber}: {version.ChangeNote!.Trim()}";
}
