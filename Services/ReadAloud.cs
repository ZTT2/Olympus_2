using System;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Services;

/// <summary>
/// Reads text aloud with the app's one text-to-speech voice: the Sim Rad scanner room's Kokoro voice (<see cref="KokoroScannerVoice"/>),
/// made on this computer. It never downloads the voice: when the voice is not there, <see cref="Missing"/> says how to get it and nothing is
/// spoken. A new reading stops the one before it. Used by Read Back in the testing dialog (Q49).
/// </summary>
public sealed class ReadAloud : IDisposable
{
    /// <summary>What to tell the user when the voice has not been downloaded.</summary>
    public const string Missing = "Reading aloud needs the room voice. Download it in Sim Rad, on the scanner room's voice setting, then try again.";

    private readonly Func<bool> _hasVoice;
    private readonly Func<IScannerVoice> _makeVoice;
    private IScannerVoice? _voice;
    private CancellationTokenSource? _speaking;

    public ReadAloud(Func<bool>? hasVoice = null, Func<IScannerVoice>? makeVoice = null)
    {
        _hasVoice = hasVoice ?? (() => ScannerVoiceModel.HasModel);
        _makeVoice = makeVoice ?? (() => new KokoroScannerVoice(ScannerVoiceModel.ModelFolder));
    }

    /// <summary>The voice of the running app.</summary>
    public static ReadAloud Current { get; } = new();

    /// <summary>True while a reading is being spoken.</summary>
    public bool IsSpeaking => _speaking is not null;

    /// <summary>True when the voice has been downloaded.</summary>
    public bool IsAvailable => _hasVoice();

    /// <summary>Raised when a reading starts (true) or ends (false); on the thread that ended it.</summary>
    public event Action<bool>? SpeakingChanged;

    /// <summary>Speaks <paramref name="text"/>; returns false (nothing spoken) when the voice is missing. Ends when spoken, or after <see cref="Stop"/>.</summary>
    public async Task<bool> SpeakAsync(string text)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(text)) return false;
        Stop();
        var source = new CancellationTokenSource();
        _speaking = source;
        SpeakingChanged?.Invoke(true);
        try
        {
            _voice ??= _makeVoice();
            await _voice.SpeakAsync(text, ScannerSpeaker.Scanner, female: false, source.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopped on purpose.
        }
        finally
        {
            if (ReferenceEquals(_speaking, source)) _speaking = null;
            source.Dispose();
            SpeakingChanged?.Invoke(false);
        }

        return true;
    }

    /// <summary>Stops what is being spoken.</summary>
    public void Stop()
    {
        try { _speaking?.Cancel(); }
        catch (ObjectDisposedException) { /* it had just ended */ }
    }

    public void Dispose()
    {
        Stop();
        (_voice as IDisposable)?.Dispose();
    }
}
