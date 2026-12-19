using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// A rolling log file in the data folder's Logs folder (one file per day, olympus-yyyy-MM-dd.log, the last
/// <see cref="DaysToKeep"/> days kept). Once started, everything Olympus writes to the console
/// ("[Olympus] …" messages) also goes to the log, so existing diagnostics are kept without changing them.
/// </summary>
public static class LogService
{
    public const int DaysToKeep = 14;
    private const string FilePrefix = "olympus-";
    private const string FileExtension = ".log";

    private static readonly object Gate = new();
    private static StreamWriter? _writer;
    private static string? _writerPath;

    public static string Folder => Path.Combine(GlobalConfig.appFolder, "Logs");

    /// <summary>Today's log file.</summary>
    public static string CurrentFile => Path.Combine(Folder, FileNameFor(DateTime.Now));

    public static bool IsStarted { get; private set; }

    internal static string FileNameFor(DateTime day) =>
        FilePrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + FileExtension;

    /// <summary>Starts logging (once): removes old files and copies console output into the log.</summary>
    public static void Start()
    {
        if (IsStarted) return;
        try
        {
            Directory.CreateDirectory(Folder);
            Prune(DateTime.Now);
            Console.SetOut(new TeeWriter(Console.Out));
            IsStarted = true;
            Info($"Olympus {typeof(LogService).Assembly.GetName().Version} started");
        }
        catch (Exception e)
        {
            // Logging must never stop the app from starting.
            Console.WriteLine($"[Olympus] Could not start the log: {e.Message}");
        }
    }

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message, Exception? error = null) => Write("WARN", message, error);
    public static void Error(string message, Exception? error = null)
    {
        Write("ERROR", message, error);
        ErrorWritten?.Invoke(error is null ? message : $"{message}: {error.GetType().Name}: {error.Message}");
    }

    /// <summary>Raised after each ERROR line (the release smoke test counts them, B3.14); on the thread that wrote it.</summary>
    public static event Action<string>? ErrorWritten;

    /// <summary>Times a block: on dispose, logs "<paramref name="name"/>: N ms".</summary>
    public static IDisposable Time(string name) => new Timer(name);

    private sealed class Timer : IDisposable
    {
        private readonly string _name;
        private readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
        private bool _done;

        public Timer(string name) => _name = name;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            Info($"{_name}: {_watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)} ms");
        }
    }

    private static void Write(string level, string message, Exception? error)
    {
        var text = error is null ? message : message + Environment.NewLine + error;
        WriteLine($"{Timestamp()} [{level}] {text}");
    }

    private static string Timestamp() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    /// <summary>Appends one line to today's file (opening the next day's file after midnight). Never throws.</summary>
    internal static void WriteLine(string line)
    {
        lock (Gate)
        {
            try
            {
                // The next day's file after midnight, or another file when the data folder changed (a test that
                // points Olympus at a data folder of its own must not keep the log there afterwards).
                var path = Path.Combine(Folder, FileNameFor(DateTime.Today));
                if (_writer is null || _writerPath != path)
                {
                    _writer?.Dispose();
                    Directory.CreateDirectory(Folder);
                    var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
                    _writerPath = path;
                }

                _writer.WriteLine(line);
            }
            catch
            {
                // A full disk or a locked file must not take the app down with it.
            }
        }
    }

    /// <summary>Deletes log files older than <see cref="DaysToKeep"/> days; returns how many were removed.</summary>
    public static int Prune(DateTime now)
    {
        if (!Directory.Exists(Folder)) return 0;
        var cutoff = now.Date.AddDays(-DaysToKeep);
        var removed = 0;
        foreach (var file in Directory.GetFiles(Folder, FilePrefix + "*" + FileExtension))
        {
            var name = Path.GetFileNameWithoutExtension(file)[FilePrefix.Length..];
            if (!DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ||
                day >= cutoff) continue;
            try
            {
                File.Delete(file);
                removed++;
            }
            catch (IOException)
            {
                // Still open somewhere: try again next start.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return removed;
    }

    /// <summary>The newest log files first (for the Admin page).</summary>
    public static string[] Files() =>
        Directory.Exists(Folder)
            ? Directory.GetFiles(Folder, FilePrefix + "*" + FileExtension).OrderByDescending(f => f, StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();

    /// <summary>Passes console output through unchanged and copies each completed line into the log.</summary>
    private sealed class TeeWriter : TextWriter
    {
        private readonly TextWriter _inner;
        private readonly StringBuilder _line = new();

        public TeeWriter(TextWriter inner) => _inner = inner;

        public override Encoding Encoding => _inner.Encoding;

        public override void Write(char value)
        {
            lock (_line)
            {
                try
                {
                    _inner.Write(value);
                }
                catch
                {
                    // No console attached (WinExe): the log still gets the line.
                }

                if (value == '\n')
                {
                    var text = _line.ToString();
                    _line.Clear();
                    WriteLine2(text);
                }
                else if (value != '\r')
                {
                    _line.Append(value);
                }
            }
        }

        public override void Write(string? value)
        {
            if (value is null) return;
            foreach (var c in value) Write(c);
        }

        public override void Write(char[] buffer, int index, int count)
        {
            for (var i = index; i < index + count; i++) Write(buffer[i]);
        }

        public override void Flush()
        {
            try
            {
                _inner.Flush();
            }
            catch
            {
            }
        }

        // Named differently from TextWriter.WriteLine so overload resolution can't loop back into this writer.
        private static void WriteLine2(string text)
        {
            if (text.Length == 0) return;
            LogService.WriteLine($"{Timestamp()} [CONSOLE] {text}");
        }
    }
}
