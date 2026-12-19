using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services.Privacy;

/// <summary>
/// The Claude check of a picture before it is attached (B3.29): asked only when an administrator turned it on for this computer
/// (<see cref="ClaudeClient.ChecksAttachedPictures"/>). The picture goes as a new JPEG without its camera data; Claude is asked for the
/// kinds of patient detail it sees, never the values, and only known kinds are kept. Without the setting, a key or an answer,
/// the picture is attached as before (no AI).
/// </summary>
public static class PatientDetailAssistant
{
    private const string Instructions =
        "You check pictures before a medical physics practice stores them. Say whether the picture shows details that identify a patient. " +
        "Never repeat a name, number or date you see. Answer with JSON only.";

    private const string Question =
        "Does this picture show a patient's name, patient ID or MRN, date of birth, accession number, NHS number or social security number " +
        "(on a screen, a label, a form or a film)? Answer {\"kinds\": [...]} using only these words: \"patient name\", \"patient ID\", \"MRN\", " +
        "\"date of birth\", \"accession number\", \"NHS number\", \"social security number\". An empty list when there are none.";

    private static readonly string[] Kinds =
        ["patient name", "patient ID", "MRN", "date of birth", "accession number", "NHS number", "social security number"];

    /// <summary>The kinds named in an answer (known ones only, once each); null when the answer can't be read.</summary>
    public static IReadOnlyList<PatientDetailFinding>? ParseText(string text)
    {
        if (ClaudeClient.FirstJson(text, '{') is not JsonObject root || root["kinds"] is not JsonArray kinds) return null;
        return kinds.Select(k => k?.ToString())
            .Select(k => Kinds.FirstOrDefault(known => string.Equals(known, k?.Trim(), StringComparison.OrdinalIgnoreCase)))
            .OfType<string>().Distinct().Select(k => new PatientDetailFinding(k, 0)).ToList();
    }

    /// <summary>
    /// Claude's check of a picture for the attach path, never throwing: the result, or why there is none ("the picture is over 60 MB.",
    /// the API's own message). <paramref name="check"/> stands in for the API in tests.
    /// </summary>
    public static async Task<(PatientDetailScanResult? Result, string? Problem)> TryCheckPictureAsync(string name, byte[] data,
        Func<string, byte[], CancellationToken, Task<PatientDetailScanResult>>? check = null)
    {
        if (data.LongLength > Imaging.CleanPhoto.MostBytes) return (null, "the picture is over 60 MB.");
        try
        {
            var result = check is not null ? await check(name, data, CancellationToken.None) : await CheckPictureAsync(name, data);
            return result.Outcome == PatientDetailOutcome.NotRead ? (result, "its answer could not be read.") : (result, null);
        }
        catch (ArgumentException e)
        {
            return (null, e.Message);
        }
        catch (TaskCanceledException)
        {
            return (null, "Claude did not answer in time.");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn($"Attachment check: Claude could not check a picture ({e.GetType().Name}).");
            return (null, e.Message);
        }
    }

    /// <summary>
    /// Asks Claude about one picture: Found with the kinds, Clean, or NotRead when the answer could not be used. Throws
    /// <see cref="ClaudeApiException"/> on a network or API error and <see cref="ArgumentException"/> for a file that is not a picture.
    /// </summary>
    public static async Task<PatientDetailScanResult> CheckPictureAsync(string fileName, byte[] picture, CancellationToken cancel = default)
    {
        var answer = await ClaudeClient.AskAboutPictureAsync(Instructions, Question, picture, fileName, 300, TimeSpan.FromSeconds(60), "low", cancel)
            .ConfigureAwait(false);
        return ParseText(answer) switch
        {
            null => new(fileName, PatientDetailOutcome.NotRead, [], false, "Not checked for patient details: Claude's answer could not be read."),
            { Count: 0 } => new(fileName, PatientDetailOutcome.Clean, [], false),
            var found => new(fileName, PatientDetailOutcome.Found, found, false, "Claude saw these in the picture. Look at it before you choose.")
        };
    }
}
