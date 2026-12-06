using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.SimRad;

/// <summary>Who speaks in the scanner room (D275): the scanner's automatic breathing commands, or the patient.</summary>
public enum ScannerSpeaker
{
    Scanner,
    Patient,
}

/// <summary>
/// Speech for the scanner room (D275): says a line aloud and finishes when it has been said. Never throws for a missing model or a
/// sound device that fails (the console shows a caption either way); only cancellation ends it early.
/// </summary>
public interface IScannerVoice
{
    /// <summary>Says <paramref name="text"/> in the voice for <paramref name="speaker"/> (the patient's voice follows their sex).</summary>
    Task SpeakAsync(string text, ScannerSpeaker speaker, bool female, CancellationToken cancellationToken);
}
