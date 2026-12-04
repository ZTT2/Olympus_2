using System.Net;
using System.Security.Cryptography;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.SimMed;

/// <summary>Voice orders (D158): what was heard becomes order-bar text, push-to-talk on the console, and the model download.</summary>
public class SimMedVoiceTests
{
    private sealed class FakeRecorder(int samples) : IVoiceRecorder
    {
        public bool Started { get; private set; }
        public void Start() => Started = true;
        public float[] Stop() => new float[samples];
        public void Dispose() { }
    }

    private sealed class FakeSpeech(string text) : ISpeechToText
    {
        public int Calls { get; private set; }
        public Task<string> TranscribeAsync(float[] samples, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(text);
        }
        public void Dispose() { }
    }

    private sealed class Bytes(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    [Theory]
    [InlineData(" Ketamine 1.5 milligrams per kilo.", "ketamine 1.5 mg/kg")]
    [InlineData("Norepinephrine 0.1 micrograms per kilogram per minute", "norepinephrine 0.1 mcg/kg/min")]
    [InlineData("Blood pressure 90 over 50 over 2 minutes.", "bp 90/50 over 2 min")]
    [InlineData("Heart rate 140 over 30 seconds", "hr 140 over 30 s")]
    [InlineData("Epinephrine, 1 milligram!", "epinephrine 1 mg")]
    [InlineData("Tranexamic acid 1 gram", "tranexamic acid 1 g")]
    [InlineData("Intubate.", "intubate")]
    [InlineData("[BLANK_AUDIO]", "")]
    [InlineData("(coughs) VT", "vt")]
    [InlineData(null, "")]
    [InlineData("Push 5 mgs Ketamine.", "push 5 mg ketamine")]
    [InlineData("Give two milligrams of midazolam", "give 2 mg of midazolam")]
    [InlineData("Twenty-five micrograms fentanyl", "25 mcg fentanyl")]
    [InlineData("Zero point five milligrams atropine.", "0.5 mg atropine")]
    [InlineData("Point four of naloxone", "0.4 of naloxone")]
    [InlineData("Five hundred mls saline", "500 ml saline")]
    [InlineData("Two thousand five hundred", "2500")]
    [InlineData("Let's push one milligram of epi", "lets push 1 mg of epi")]
    [InlineData("Blood pressure one twenty over eighty", "bp 120/80")]
    [InlineData("Heart rate one forty five over thirty seconds", "hr 145 over 30 s")]
    [InlineData("Check the point of care glucose", "check the point of care glucose")]
    [InlineData("Ketamine 1.5 mig per kig", "ketamine 1.5 mg/kg")]
    [InlineData("Push 50 migs ketamine", "push 50 mg ketamine")]
    [InlineData("Fentanyl 100 mikes", "fentanyl 100 mcg")]
    [InlineData("Fentanyl 1 mic per kig", "fentanyl 1 mcg/kg")]
    [InlineData("Norepinephrine 0.1 mikes per kig per minute", "norepinephrine 0.1 mcg/kg/min")]
    [InlineData("Propofol 50 mikes per kilo a minute", "propofol 50 mcg/kg/min")]
    [InlineData("Ketamine 1 mig per kig per hour", "ketamine 1 mg/kg/h")]
    [InlineData("Saline 500 mils", "saline 500 ml")]
    [InlineData("Saline 100 mils an hour", "saline 100 ml/h")]
    [InlineData("Epinephrine 1 em gee", "epinephrine 1 mg")]
    [InlineData("Rocuronium 1.2 em gee per kay gee", "rocuronium 1.2 mg/kg")]
    [InlineData("Dextrose 50 ccs", "dextrose 50 ml")]
    [InlineData("Heart rate 140", "hr 140")]
    [InlineData("Mike, push the ketamine", "mike push the ketamine")]
    public void Heard_words_become_order_text(string? heard, string order) => Assert.Equal(order, VoiceOrderText.Clean(heard));

    [Theory]
    [InlineData(2, 512)]
    [InlineData(8, 576)]
    [InlineData(20, 1152)]
    [InlineData(40, 1500)]
    public void A_short_clip_encodes_only_part_of_the_30_second_window(int seconds, int context) =>
        Assert.Equal(context, SimMedVoice.AudioContextFor(SimMedVoice.SampleRate * seconds));

    [Fact]
    public void Silence_around_the_speech_is_trimmed_and_silence_alone_is_nothing()
    {
        var rate = SimMedVoice.SampleRate;
        var clip = new float[rate * 3];
        for (var i = rate; i < rate * 3 / 2; i++) clip[i] = 0.3f * MathF.Sin(i * 0.2f);
        var speech = SimMedVoice.TrimSilence(clip);
        Assert.InRange(speech.Length, rate * 0.95, rate * 1.05);
        Assert.Empty(SimMedVoice.TrimSilence(new float[rate * 2]));
    }

    private static (SimMedViewModel Vm, string Model) Console(IVoiceRecorder recorder, ISpeechToText speech)
    {
        var model = Path.Combine(Path.GetTempPath(), "olympus-voice-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllText(model, "model");
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        var vm = new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25))
        {
            VoiceSupported = true,
            VoiceModelPath = model,
            RecorderFactory = () => recorder,
            RecognizerFactory = _ => speech,
        };
        return (vm, model);
    }

    [Fact]
    public async Task Talking_puts_the_order_in_the_bar_without_running_it()
    {
        var recorder = new FakeRecorder(SimMedVoice.SampleRate * 2);
        var speech = new FakeSpeech("Ketamine 1.5 milligrams per kilo.");
        var (vm, model) = Console(recorder, speech);
        try
        {
            Assert.True(vm.CanTalk);
            await vm.TalkCommand.ExecuteAsync(null);
            Assert.True(recorder.Started);
            Assert.True(vm.IsListening);
            Assert.Contains("Listening", vm.VoiceTipText);

            await vm.TalkCommand.ExecuteAsync(null);
            Assert.False(vm.IsListening);
            Assert.False(vm.IsVoiceBusy);
            Assert.Equal("ketamine 1.5 mg/kg", vm.OrderText);
            Assert.Empty(vm.Physiology.Boluses);
            Assert.StartsWith("Heard", vm.VoiceStatus);
            Assert.Equal(1, speech.Calls);
        }
        finally
        {
            vm.Dispose();
            File.Delete(model);
        }
    }

    [Fact]
    public async Task A_press_too_short_to_hear_is_ignored()
    {
        var speech = new FakeSpeech("anything");
        var (vm, model) = Console(new FakeRecorder(100), speech);
        try
        {
            await vm.TalkCommand.ExecuteAsync(null);
            await vm.TalkCommand.ExecuteAsync(null);
            Assert.Equal("", vm.OrderText);
            Assert.Equal(0, speech.Calls);
            Assert.StartsWith("Didn't hear", vm.VoiceStatus);
        }
        finally
        {
            vm.Dispose();
            File.Delete(model);
        }
    }

    [Fact]
    public void Without_the_model_or_off_Windows_the_mic_is_off()
    {
        var (vm, model) = Console(new FakeRecorder(1), new FakeSpeech(""));
        try
        {
            File.Delete(model);
            Assert.False(vm.CanTalk);
            Assert.True(vm.CanDownloadVoiceModel);
            Assert.Contains("download the voice model", vm.VoiceTipText);
            vm.VoiceSupported = false;
            Assert.False(vm.CanTalk);
            Assert.False(vm.CanDownloadVoiceModel);
        }
        finally
        {
            vm.Dispose();
        }
    }

    [Fact]
    public async Task The_download_keeps_only_a_model_with_the_right_checksum()
    {
        var ct = TestContext.Current.CancellationToken;
        var body = new byte[300_000];
        Random.Shared.NextBytes(body);
        var sha1 = Convert.ToHexString(SHA1.HashData(body));
        var target = Path.Combine(Path.GetTempPath(), "olympus-voice-" + Guid.NewGuid().ToString("N"), "model.bin");
        var url = new Uri("https://example.invalid/model.bin");
        try
        {
            var reports = new List<double>();
            var wrong = await SimMedVoice.DownloadModelAsync(null, ct, new Bytes(body), url, new string('0', 40), target);
            Assert.StartsWith("The download didn't match", wrong);
            Assert.False(File.Exists(target));
            Assert.False(File.Exists(target + ".part"));

            Assert.Null(await SimMedVoice.DownloadModelAsync(new SyncProgress(reports), ct, new Bytes(body), url, sha1, target));
            Assert.Equal(body, await File.ReadAllBytesAsync(target, ct));
            Assert.Equal(1, reports[^1]);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(target)!, true);
        }
    }

    private sealed class SyncProgress(List<double> reports) : IProgress<double>
    {
        public void Report(double value) => reports.Add(value);
    }
}
