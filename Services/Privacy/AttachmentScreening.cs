using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;

namespace Olympus_2.Services.Privacy;

/// <summary>
/// What the patient-detail scan made of one file on its way to a record (B3.29): attach it now (<see cref="PassStraight"/>), or hold it with
/// its <see cref="Result"/> and redacted <see cref="Copy"/>; <see cref="Note"/> says what was not checked.
/// </summary>
public sealed record AttachmentScreening(bool PassStraight, PatientDetailScanResult? Result = null, RedactedCopy? Copy = null, string? Note = null);

/// <summary>
/// Screens one file for the attach path (B3.29, shared block 97), never throwing: a file over the size limit or one that can't be read goes
/// straight on (the attach path says why it refuses it); a file too big to read in memory is held as not checked, for the person to decide.
/// A picture whose content was not read goes to Claude only when <paramref name="pictures"/> is on.
/// </summary>
public static class AttachmentScreen
{
    public static async Task<AttachmentScreening> FileAsync(string path, bool pictures,
        Func<string, byte[], CancellationToken, Task<PatientDetailScanResult>>? pictureCheck = null)
    {
        var name = Path.GetFileName(path);
        try
        {
            if (new FileInfo(path).Length > SyncPayload.MaxBlobColumnBytes) return new AttachmentScreening(true);
            var data = await Task.Run(() => File.ReadAllBytes(path)).ConfigureAwait(false);
            var result = await Task.Run(() => PatientDetailScan.Scan(name, data)).ConfigureAwait(false);
            string? note = null;
            if (pictures && PatientDetailScan.IsPicture(name) && !result.ContentHasIdentifier)
            {
                var (seen, problem) = await PatientDetailAssistant.TryCheckPictureAsync(name, data, pictureCheck).ConfigureAwait(false);
                if (problem is not null) note = $"{name}: Not checked by Claude: {problem}";
                if (seen is { Outcome: PatientDetailOutcome.Found })
                    result = new PatientDetailScanResult(name, PatientDetailOutcome.Found, [.. seen.Findings, .. result.Findings], false, seen.Note);
                else if (seen is { Outcome: PatientDetailOutcome.Clean })
                    result = result.Outcome == PatientDetailOutcome.NotRead ? seen : result with { Note = null };   // the picture itself was checked
            }

            if (result.Outcome != PatientDetailOutcome.Found)
            {
                var unread = result.Note is { } n && !(result.Outcome == PatientDetailOutcome.NotRead && PatientDetailScan.IsPicture(name)) ? $"{name}: {n}" : null;
                return new AttachmentScreening(true, result, null, note ?? unread);
            }

            var copy = result.CanRedact ? await Task.Run(() => PatientDetailRedaction.TryRedact(name, data, result.ContentHasIdentifier)).ConfigureAwait(false) : null;
            return new AttachmentScreening(false, result, copy, note);
        }
        catch (OutOfMemoryException)
        {
            return new AttachmentScreening(false,
                new PatientDetailScanResult(name, PatientDetailOutcome.Found, [], false, "Not checked for patient details: the file is too big to read on this computer."));
        }
        catch (Exception e)
        {
            LogService.Warn($"Attachment check: {name} could not be checked.", e);
            return new AttachmentScreening(true, null, null, $"{name}: Not checked for patient details: Olympus could not read the file.");
        }
    }
}
