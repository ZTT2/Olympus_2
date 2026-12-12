using System;
using System.IO;
using System.Threading.Tasks;

namespace Olympus_2.Services;

/// <summary>
/// Dictation into a text box (shared block 30; MSG.17 first outside the testing dialog): click to start listening on the
/// microphone, click again to stop, and the words are recognised offline by the same Whisper model and recorder as the testing
/// dialog's voice entry (<see cref="SimMedVoice"/>, D158). It never downloads the model: without it, <see cref="Start"/> says where
/// to get it. Not thread-safe; call from the UI thread.
/// </summary>
public sealed class Dictation : IDisposable
{
    /// <summary>Words Whisper should expect in a message to a site.</summary>
    public const string MessagePrompt =
        "Message to a site: CT, MR, mammography, fluoroscopy, kVp, mAs, HVL, ACR phantom, retest, service engineer, follow-up, report, visit.";

    private readonly Func<IVoiceRecorder?> _recorderFactory;
    private readonly Func<string, ISpeechToText> _recognizerFactory;
    private readonly Func<string> _modelPath;
    private IVoiceRecorder? _recorder;
    private ISpeechToText? _speech;

    /// <param name="prompt">Words Whisper should expect.</param>
    /// <param name="recorderFactory">Makes the microphone (tests pass a fake).</param>
    /// <param name="recognizerFactory">Makes the recogniser over a model file (tests pass a fake).</param>
    /// <param name="modelPath">Where the model is (tests point it at a file of their own).</param>
    public Dictation(string prompt, Func<IVoiceRecorder?>? recorderFactory = null, Func<string, ISpeechToText>? recognizerFactory = null,
        Func<string>? modelPath = null)
    {
        _recorderFactory = recorderFactory ?? SimMedVoice.CreateRecorder;
        _recognizerFactory = recognizerFactory ?? (path => SimMedVoice.CreateRecognizer(path, prompt));
        _modelPath = modelPath ?? (() => SimMedVoice.ModelPath);
    }

    /// <summary>The microphone is on.</summary>
    public bool IsListening { get; private set; }

    public static bool IsSupported => SimMedVoice.IsSupported;

    /// <summary>Starts listening. Returns null when it started, else the sentence to show (no model, no microphone).</summary>
    public string? Start()
    {
        if (IsListening) return null;
        if (!File.Exists(_modelPath()))
            return "The voice model is not on this computer yet. Download it once with the microphone in the testing dialog or Sim Med (about 142 MB).";
        _recorder ??= _recorderFactory();
        if (_recorder is null) return "No microphone.";
        try
        {
            _recorder.Start();
        }
        // NAudio throws MmException when no recording device is there or another program holds it.
        catch (NAudio.MmException e)
        {
            LogService.Warn("Dictation could not open the microphone.", e);
            _recorder.Dispose();
            _recorder = null;
            return "Could not open the microphone. Check that one is connected and allowed for desktop apps in Windows Privacy settings.";
        }
        IsListening = true;
        return null;
    }

    /// <summary>
    /// Stops listening and returns what was said (Text), or the sentence to show when nothing was heard or the recogniser failed
    /// (Problem).
    /// </summary>
    public async Task<(string? Text, string? Problem)> StopAsync()
    {
        if (!IsListening || _recorder is null) return (null, null);
        var samples = _recorder.Stop();
        IsListening = false;
        if (samples.Length < SimMedVoice.SampleRate / 4) return (null, "Didn't hear anything. Click the microphone, speak, then click it again.");
        try
        {
            var path = _modelPath();
            _speech ??= await Task.Run(() => _recognizerFactory(path)).ConfigureAwait(true);
            var speech = _speech;
            var heard = (await Task.Run(() => speech.TranscribeAsync(samples)).ConfigureAwait(true)).Trim();
            return heard.Length == 0 ? (null, "Didn't catch that. Try again.") : (heard, null);
        }
        // The recogniser is native code (whisper.cpp): a missing runtime or a damaged model must end as a message, never a crash.
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or IOException or InvalidOperationException)
        {
            LogService.Error("Dictation could not recognise the speech", e);
            _speech?.Dispose();
            _speech = null;
            return (null, "Dictation could not start the speech recogniser on this computer. See the log; type the message instead.");
        }
    }

    /// <summary>Adds dictated words to the end of a text, with a space between.</summary>
    public static string Append(string? text, string heard) =>
        string.IsNullOrWhiteSpace(text) ? heard : text.TrimEnd() + " " + heard;

    public void Dispose()
    {
        if (IsListening)
        {
            try
            {
                _recorder?.Stop();
            }
            catch (InvalidOperationException)
            {
                // Already stopped.
            }
        }
        _recorder?.Dispose();
        _speech?.Dispose();
        _recorder = null;
        _speech = null;
        IsListening = false;
    }
}
