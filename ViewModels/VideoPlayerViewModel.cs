using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LibVLCSharp.Shared;
using Lucide.Avalonia;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The video player (glossary: video player, D286): plays a video file inside Olympus in a dialog. LibVLC decodes; each frame is
/// copied into <see cref="Frame"/>, so the picture is an ordinary Avalonia image (dialogs, themes and scaling work as everywhere
/// else). Play/Pause, a seek bar, the time, the volume and mute. Built only when <see cref="VideoEngine.TryGet"/> has an engine;
/// <see cref="Failed"/> tells the page to offer the computer's own player.
/// </summary>
public sealed partial class VideoPlayerViewModel : ViewModelBase, IDisposable
{
    private readonly DialogManager _dialog;
    private readonly LibVLC _libVlc;
    private readonly MediaPlayer _player;
    private Media? _media;

    // The decoder writes each frame into this unmanaged buffer; the display callback copies it into the bitmap.
    private readonly object _frameGate = new();
    private IntPtr _buffer;
    private int _width, _height, _pitch;
    private byte[] _row = [];
    private WriteableBitmap? _bitmap;
    private int _redrawPending;
    private bool _disposed;

    // Kept as fields: LibVLC holds only native pointers to these delegates, so they must not be collected while it plays.
    private readonly MediaPlayer.LibVLCVideoFormatCb _formatCallback;
    private readonly MediaPlayer.LibVLCVideoCleanupCb _cleanupCallback;
    private readonly MediaPlayer.LibVLCVideoLockCb _lockCallback;
    private readonly MediaPlayer.LibVLCVideoDisplayCb _displayCallback;

    public VideoPlayerViewModel(DialogManager dialog, LibVLC libVlc, string title, string filePath, bool isAudio = false)
    {
        IsAudio = isAudio;
        _dialog = dialog;
        _libVlc = libVlc;
        Title = title;
        FilePath = filePath;
        _player = new MediaPlayer(libVlc) { EnableHardwareDecoding = true };
        _formatCallback = OnFormat;
        _cleanupCallback = OnCleanup;
        _lockCallback = OnLock;
        _displayCallback = OnDisplay;
        _player.SetVideoFormatCallbacks(_formatCallback, _cleanupCallback);
        _player.SetVideoCallbacks(_lockCallback, null, _displayCallback);
        _player.Playing += (_, _) => Post(() => { IsPlaying = true; IsEnded = false; });
        _player.Paused += (_, _) => Post(() => IsPlaying = false);
        _player.Stopped += (_, _) => Post(() => IsPlaying = false);
        _player.EndReached += (_, _) => Post(() => { IsPlaying = false; IsEnded = true; Position = 1; ReportWatched(); });
        _player.EncounteredError += (_, _) => Post(() =>
        {
            IsPlaying = false;
            Failed = true;
            LogService.Warn($"The video player could not play '{FilePath}'.");
        });
        _player.LengthChanged += (_, e) => Post(() => LengthMs = e.Length);
        _player.TimeChanged += (_, e) => Post(() =>
        {
            TimeMs = e.Time;
            if (!_seeking && LengthMs > 0) SetPositionQuietly(Math.Clamp((double)e.Time / LengthMs, 0, 1));
            if (!_seeking) ReportWatched();
        });
        _volume = 80;
        _player.Volume = 80;
    }

    public string Title { get; }

    /// <summary>Runs once when playback reaches <see cref="WatchedFraction"/> of the length or the end (CBT-09: the video marks itself Done).</summary>
    public Action? Watched { get; set; }

    /// <summary>How far a video plays before it counts as watched: 90 %.</summary>
    public const double WatchedFraction = 0.9;

    private bool _watchedReported;

    private void ReportWatched()
    {
        if (_watchedReported || Position < WatchedFraction || Watched is not { } watched) return;
        _watchedReported = true;
        watched();
    }

    /// <summary>A sound recording (glossary: CBT sound recording): no picture comes, so the player shows a music sign, not "Opening".</summary>
    public bool IsAudio { get; }

    public bool IsVideo => !IsAudio;
    public string FilePath { get; }
    public string FileName => Path.GetFileName(FilePath);

    /// <summary>The latest frame (null until the first one).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowLoading))]
    private WriteableBitmap? _frame;

    /// <summary>Raised on the UI thread when <see cref="Frame"/> holds a new picture (the view redraws the image).</summary>
    public event EventHandler? FrameUpdated;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayPauseIcon), nameof(PlayPauseTip))]
    private bool _isPlaying;

    [ObservableProperty] private bool _isEnded;

    /// <summary>VLC could not play the file (a codec it lacks, a damaged file): the dialog offers the computer's own player.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowLoading))]
    private bool _failed;

    public bool ShowLoading => Frame is null && !Failed && !IsAudio;

    /// <summary>A sound recording plays: the music sign shows in place of the picture.</summary>
    public bool ShowAudioArt => IsAudio && !Failed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeText))]
    private long _lengthMs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeText))]
    private long _timeMs;

    /// <summary>Where the video is, 0 to 1 (the seek bar). Setting it from the bar seeks.</summary>
    [ObservableProperty] private double _position;

    private bool _settingPosition, _seeking;

    partial void OnPositionChanged(double value)
    {
        if (_settingPosition || _disposed) return;
        _seeking = true;
        try
        {
            if (_player.IsSeekable) _player.Position = (float)Math.Clamp(value, 0, 1);
            if (LengthMs > 0) TimeMs = (long)(value * LengthMs);
        }
        finally
        {
            _seeking = false;
        }
    }

    private void SetPositionQuietly(double value)
    {
        _settingPosition = true;
        try { Position = value; }
        finally { _settingPosition = false; }
    }

    /// <summary>0 to 100.</summary>
    [ObservableProperty] private int _volume;

    partial void OnVolumeChanged(int value)
    {
        if (_disposed) return;
        _player.Volume = Math.Clamp(value, 0, 100);
        if (value > 0 && IsMuted) IsMuted = false;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuteIcon), nameof(MuteTip))]
    private bool _isMuted;

    partial void OnIsMutedChanged(bool value)
    {
        if (!_disposed) _player.Mute = value;
    }

    public string TimeText => $"{Clock(TimeMs)} / {Clock(LengthMs)}";
    public LucideIconKind PlayPauseIcon => IsPlaying ? LucideIconKind.Pause : LucideIconKind.Play;
    public string PlayPauseTip => IsPlaying ? "Pause (Space)" : "Play (Space)";
    public LucideIconKind MuteIcon => IsMuted ? LucideIconKind.VolumeX : LucideIconKind.Volume2;
    public string MuteTip => IsMuted ? "Sound on (M)" : "Mute (M)";

    internal static string Clock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return t.TotalHours >= 1
            ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>Starts playing (the page calls it once the dialog shows).</summary>
    public void Start()
    {
        if (_disposed) return;
        _media = new Media(_libVlc, FilePath, FromType.FromPath);
        if (StartAtSeconds > 0) _media.AddOption($":start-time={StartAtSeconds.ToString(CultureInfo.InvariantCulture)}");   // a chapter from a search result (CBT.06)
        _player.Play(_media);
    }

    [RelayCommand]
    private void PlayPause()
    {
        if (_disposed || Failed) return;
        if (IsEnded)
        {
            IsEnded = false;
            _player.Stop();
            if (_media is not null) _player.Play(_media);
            return;
        }
        if (_player.IsPlaying) _player.Pause();
        else _player.Play();
    }

    /// <summary>Jumps by a number of seconds (the arrow keys: −10 and +10).</summary>
    [RelayCommand]
    private void Skip(string? seconds)
    {
        if (_disposed || !_player.IsSeekable || !int.TryParse(seconds, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)) return;
        var target = Math.Clamp(_player.Time + s * 1000L, 0, Math.Max(0, LengthMs - 500));
        _player.Time = target;
        TimeMs = target;
        if (LengthMs > 0) SetPositionQuietly((double)target / LengthMs);
    }

    [RelayCommand]
    private void ToggleMute() => IsMuted = !IsMuted;

    /// <summary>Hands the file to the computer's own player (after a failure, or by choice) and closes the dialog.</summary>
    [RelayCommand]
    private async Task OpenInSystemPlayer(Control? anchor)
    {
        var path = FilePath;
        Close();
        await LauncherService.OpenFileAsync(anchor, path);
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);

    // ------------------------------------------------------------------ frames (LibVLC's threads)

    private uint OnFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        // RV32: 32-bit BGRA in memory order, what Avalonia's Bgra8888 bitmaps hold.
        Marshal.Copy("RV32"u8.ToArray(), 0, chroma, 4);
        lock (_frameGate)
        {
            _width = (int)width;
            _height = (int)height;
            _pitch = _width * 4;
            pitches = (uint)_pitch;
            lines = (uint)_height;
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _buffer = Marshal.AllocHGlobal(_pitch * _height);
            _bitmap = new WriteableBitmap(new PixelSize(_width, _height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            var bitmap = _bitmap;
            Post(() =>
            {
                var old = Frame;
                Frame = bitmap;
                if (!ReferenceEquals(old, bitmap)) old?.Dispose();
            });
        }
        return 1;
    }

    private void OnCleanup(ref IntPtr opaque)
    {
        lock (_frameGate)
        {
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
    }

    // Lock, unlock and display all run on VLC's one video-output thread, after the format callback on that same thread, so the
    // buffer does not change between them. Display is skipped for a late frame: no lock is held across the calls.
    private IntPtr OnLock(IntPtr opaque, IntPtr planes)
    {
        Marshal.WriteIntPtr(planes, _buffer);
        return IntPtr.Zero;
    }

    private void OnDisplay(IntPtr opaque, IntPtr picture)
    {
        lock (_frameGate)
        {
            if (_bitmap is not { } bitmap || _buffer == IntPtr.Zero) return;
            using var target = bitmap.Lock();
            var rows = Math.Min(_height, target.Size.Height);
            if (_row.Length != _pitch) _row = new byte[_pitch];
            var bytes = Math.Min(_pitch, target.RowBytes);
            for (var y = 0; y < rows; y++)
            {
                Marshal.Copy(_buffer + y * _pitch, _row, 0, _pitch);
                Marshal.Copy(_row, 0, target.Address + y * target.RowBytes, bytes);
            }
        }
        // One redraw at a time: a slow UI thread skips frames instead of queuing them.
        if (Interlocked.Exchange(ref _redrawPending, 1) == 0)
            Post(() =>
            {
                Interlocked.Exchange(ref _redrawPending, 0);
                FrameUpdated?.Invoke(this, EventArgs.Empty);
            });
    }

    private void Post(Action action) => Dispatcher.UIThread.Post(() =>
    {
        if (!_disposed) action();
    });

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var player = _player;
        var media = _media;
        // Stop waits for the decoder threads; off the UI thread so closing the dialog never stalls the window.
        _ = Task.Run(() =>
        {
            try
            {
                player.Stop();
                player.Dispose();
                media?.Dispose();
            }
            catch (VLCException e) { LogService.Warn("Stopping the video player failed.", e); }
            catch (InvalidOperationException e) { LogService.Warn("Stopping the video player failed.", e); }
            lock (_frameGate)
            {
                if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
                _buffer = IntPtr.Zero;
            }
        });
    }
}
