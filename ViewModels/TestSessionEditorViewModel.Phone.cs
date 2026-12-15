using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.SimMed;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

// The phone companion (glossary): the header's Phone button starts a page on the local network that lists this session's
// tests and readings; a value typed on the phone goes through the reading box's own path (checked and evaluated as if
// typed here) and a photo is saved as a one-image series linked to this test session (Images tab). It stops when the
// dialog closes.
public partial class TestSessionEditorViewModel
{
    public const string PhonePhotoDescription = "Photo from the phone companion";

    private PhoneCompanionServer? _phone;

    [ObservableProperty] private bool _isPhoneOn;
    [ObservableProperty] private string _phoneCode = string.Empty;
    [ObservableProperty] private string _phoneAddress = string.Empty;
    [ObservableProperty] private Bitmap? _phoneQr;
    [ObservableProperty] private string _phoneStatus = string.Empty;

    /// <summary>The port the companion listens on (0: any free port).</summary>
    internal int PhonePort { get; set; }

    /// <summary>False in tests: no socket is opened and requests go straight to <see cref="PhoneCompanionServer.RouteAsync"/>.</summary>
    internal bool PhoneListens { get; set; } = true;

    /// <summary>The running companion (tests talk to it directly).</summary>
    internal PhoneCompanionServer? PhoneServer => _phone;

    /// <summary>Phone needs a test that can be edited.</summary>
    public bool CanUsePhone => CanEdit && !IsClosed;

    [RelayCommand]
    private void StartPhone()
    {
        if (!CanUsePhone || _phone is not null) return;
        try
        {
            _phone = new PhoneCompanionServer(new PhoneHost(this), new RemotePairing(), PhonePort, PhoneListens);
        }
        catch (SocketException e)
        {
            PhoneStatus = "Couldn't start the phone companion: " + e.Message;
            return;
        }
        _phone.Paired += () => Dispatcher.UIThread.Post(RefreshPhone);
        IsPhoneOn = true;
        PhoneStatus = "Scan the code with the phone's camera, or open the address and type the code.";
        RefreshPhone();
    }

    [RelayCommand]
    private void StopPhone()
    {
        ClosePhone();
        PhoneStatus = "Off. The phone was forgotten; it pairs again with a new code.";
    }

    /// <summary>Ends pairing: the dialog closed or Stop was pressed.</summary>
    private void ClosePhone()
    {
        if (_phone is null) return;
        _phone.Close();
        _phone = null;
        IsPhoneOn = false;
        PhoneCode = string.Empty;
        PhoneAddress = string.Empty;
        PhoneQr = null;
    }

    /// <summary>Shows the current code and its QR code (a new code after every pairing).</summary>
    private void RefreshPhone()
    {
        if (_phone is null) return;
        PhoneCode = _phone.Pairing.Code;
        var urls = _phone.Urls();
        PhoneAddress = urls.Count == 0 ? $"This computer has no local-network address. Port {_phone.Port}." : string.Join("  or  ", urls);
        PhoneQr = urls.Count == 0 ? null : QrBitmap(urls[0] + "#" + PhoneCode);
        var paired = _phone.Pairing.PairedCount;
        if (paired > 0) PhoneStatus = $"{paired.Plural("phone")} paired. Another phone pairs with the new code.";
    }

    private static Bitmap QrBitmap(string text)
    {
        using var stream = new MemoryStream(QrCodes.Png(text));
        return new Bitmap(stream);
    }

    /// <summary>What the phone shows: every test of the session with its readings.</summary>
    internal PhoneSessionView PhoneSnapshot() =>
        new(Title, Subtitle, Tests.Select(PhoneTestOf).ToList(), PhonePages(), PhoneDirections());

    private IReadOnlyList<Models.Planning.DirectionLink>? _phoneDirections;

    /// <summary>The links to the unit's site for the paired phone (Q66), read once; none when the site can't be read.</summary>
    private IReadOnlyList<Models.Planning.DirectionLink> PhoneDirections()
    {
        if (_phoneDirections is not null) return _phoneDirections;
        Attempt(() => _phoneDirections = Models.Planning.DirectionLinks.For(Unit.SiteID is { } site ? EquipmentManager.GetSite(site) : null), "Could not read the site.");
        return _phoneDirections ??= Array.Empty<Models.Planning.DirectionLink>();
    }

    private static PhoneTest PhoneTestOf(TestEntryViewModel t) =>
        new(t.Definition.Id, t.Number, t.Name, t.IsFeatureMissing ? t.MissingFeatureText : t.NotPerformed ? "Not performed" : t.Status,
            t.Inputs.Select(i => new PhoneInput(i.Input.Id, i.Label, i.Unit, i.Readings.Select(r => r.Value).ToList(), i.IsInvalid,
                i.IsChecklist ? i.Choices : Array.Empty<string>())).ToList());

    /// <summary>A value typed on the phone, put in the reading box as if typed here (checked and evaluated the same way).</summary>
    internal PhoneFillResult PhoneFill(PhoneFill fill)
    {
        if (IsClosed) return new(false, PhoneCompanionServer.ClosedMessage, null);
        if (!CanEdit) return new(false, "This test can't be changed.", null);
        var entry = Tests.FirstOrDefault(t => string.Equals(t.Definition.Id, fill.Test, StringComparison.Ordinal));
        var input = entry?.Inputs.FirstOrDefault(i => string.Equals(i.Input.Id, fill.Input, StringComparison.Ordinal));
        if (entry is null || input is null) return new(false, "That reading isn't in this test session.", null);
        if (entry.IsFeatureMissing) return new(false, $"{entry.Name}: {entry.MissingFeatureText}.", PhoneTestOf(entry));
        if (entry.NotPerformed) return new(false, $"{entry.Name} is marked Not performed.", PhoneTestOf(entry));
        var value = string.IsNullOrWhiteSpace(fill.Value) ? null : fill.Value.Trim();
        if (input.IsChecklist && value is not null && !input.Choices.Contains(value, StringComparer.Ordinal))
            return new(false, $"{input.Label}: choose {string.Join(", ", input.Choices)}.", PhoneTestOf(entry));
        if (input.ReadingAt(fill.Reading) is not { } reading) return new(false, $"{input.Label} has no reading {fill.Reading}.", PhoneTestOf(entry));
        reading.Value = value;
        var message = value is null ? $"{input.Label}: cleared."
            : reading.IsInvalid ? $"{input.Label}: \"{value}\" isn't a number."
            : $"{input.Label}: {value}. {entry.Name}: {entry.Status}.";
        PhoneStatus = "From the phone: " + message;
        return new(true, message, PhoneTestOf(entry));
    }

    /// <summary>Saves a photo from the phone as a one-image series linked to this test session (and the test, when given).</summary>
    internal async Task<string?> SavePhonePhotoAsync(byte[] image, string? testId)
    {
        if (IsClosed) return PhoneCompanionServer.ClosedMessage;
        if (IsReadOnly) return "This test can't be changed.";
        if (IsTrial) return "Trial run: photos aren't saved.";
        if (Unit.id is not { } unitId) return "This unit isn't saved yet.";
        if (testId is not null && Tests.All(t => !string.Equals(t.Definition.Id, testId, StringComparison.Ordinal)))
            return "That test isn't in this test session.";
        if (IsSigned && string.IsNullOrWhiteSpace(AmendmentReason)) return ImageSeriesManager.SignedLinkMessage;
        if (!EnsureSessionSaved()) return ValidationMessage ?? "The test couldn't be saved as a draft, so the photo can't be linked to it.";

        var folder = Path.Combine(Path.GetTempPath(), "Olympus phone photo " + Guid.NewGuid().ToString("N"));
        string? problem = null;
        var failure = await AttemptAsync(async () =>
        {
            try
            {
                var taken = DateTime.Now;
                var file = await Task.Run(() => PhonePhoto.WriteDicom(image, folder, taken));
                if (file is null)
                {
                    problem = "That isn't a picture Olympus can read. Send a JPEG or PNG photo.";
                    return;
                }
                var scan = await DicomSeriesLoader.ScanAsync(new[] { file }, null, CancellationToken.None);
                try
                {
                    if (scan.Series.FirstOrDefault() is not { } series)
                    {
                        problem = "The photo couldn't be read back. It wasn't saved.";
                        return;
                    }
                    var tests = testId is null ? Array.Empty<string>() : new[] { testId };
                    await SeriesSaver.SaveAsync(new SaveSeriesRequest(series, unitId, SeriesKinds.Test, PhonePhoto.ScanSetting, false, _sessionId, tests,
                        null, null, PhonePhotoDescription, null, null, ReasonForLinks) { MadeByOlympus = true }, null, CancellationToken.None);
                }
                finally
                {
                    foreach (var temp in scan.TempFolders) DeleteQuietly(temp);
                }
            }
            finally
            {
                DeleteQuietly(folder);
            }
        }, "The photo wasn't saved.");
        if ((problem ?? failure) is { } refused) return refused;
        RefreshImages();
        PhoneStatus = "Photo from the phone saved to the Images tab.";
        return null;
    }

    private static void DeleteQuietly(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The server's way in: every call runs on the UI thread, where the dialog's view models live.</summary>
    private sealed class PhoneHost(TestSessionEditorViewModel owner) : IPhoneCompanionHost
    {
        public Task<PhoneSessionView> SnapshotAsync() => OnUi(owner.PhoneSnapshot);

        public Task<PhoneFillResult> FillAsync(PhoneFill fill) => OnUi(() => owner.PhoneFill(fill));

        public Task<PhoneCellFillResult> FillCellAsync(PhoneCellFill fill) => OnUi(() => owner.PhoneFillCell(fill));

        public Task<string?> AddPhotoAsync(byte[] image, string? testId) =>
            Dispatcher.UIThread.CheckAccess() ? owner.SavePhonePhotoAsync(image, testId) : Dispatcher.UIThread.InvokeAsync(() => owner.SavePhonePhotoAsync(image, testId));

        private static Task<T> OnUi<T>(Func<T> work) =>
            Dispatcher.UIThread.CheckAccess() ? Task.FromResult(work()) : Dispatcher.UIThread.InvokeAsync(work).GetTask();
    }
}
