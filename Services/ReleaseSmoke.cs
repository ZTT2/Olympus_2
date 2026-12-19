using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.ViewModels;

namespace Olympus_2.Services;

/// <summary>One page the release smoke test opened: how long it took and what went wrong (null: nothing).</summary>
public sealed record ReleaseSmokePage(string Name, long Milliseconds, string? Failure, double Scale);

/// <summary>The release smoke test's result, written to <c>smoke-report.json</c> and <c>smoke-report.txt</c>.</summary>
public sealed record ReleaseSmokeReport(string Version, DateTime Finished, IReadOnlyList<ReleaseSmokePage> Pages, IReadOnlyList<string> StartErrors)
{
    public bool Passed => Pages.Count > 0 && StartErrors.Count == 0 && Pages.All(p => p.Failure is null);

    public int Failed => Pages.Count(p => p.Failure is not null);

    /// <summary>The report as text: a line a page and the verdict.</summary>
    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Olympus {Version} release smoke test, {Finished:yyyy-MM-dd HH:mm}");
        foreach (var error in StartErrors) text.AppendLine($"FAIL start: {error}");
        foreach (var page in Pages)
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{(page.Failure is null ? "ok  " : "FAIL")} {page.Name}  {page.Milliseconds} ms  scale {page.Scale:0.###}{(page.Failure is null ? "" : "  " + page.Failure)}");
        text.AppendLine(Passed ? $"PASSED: {Pages.Count} pages" : $"FAILED: {Failed} of {Pages.Count} pages" + (StartErrors.Count > 0 ? ", errors at start" : ""));
        return text.ToString();
    }
}

/// <summary>
/// The release smoke test (B3.14): <c>Olympus_2 --smoke-test &lt;folder&gt;</c> starts the packed app on a new data folder inside
/// <c>&lt;folder&gt;</c>, adds the demonstration data, signs in as the administrator, opens every sidebar page in turn and checks
/// that no error was logged and the UI scale is sane (in range, the same as the scale service's, the scaled window content not
/// larger than the window). It writes <c>smoke-report.json</c> and <c>.txt</c> and a screenshot a page, then exits with 0 when
/// everything passed and 1 otherwise. <c>Packaging/release.ps1</c> and <c>release.sh</c> run it before they upload.
/// A real window, not a headless one: the scale bugs it is for only show on the real platform.
/// </summary>
public static class ReleaseSmoke
{
    public const string Argument = "--smoke-test";
    public const string ReportFile = "smoke-report.json";
    public const string TextReportFile = "smoke-report.txt";

    /// <summary>How long a page may take to settle before its checks run.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1.5);

    /// <summary>The longest the whole run may take; then it fails and Olympus closes.</summary>
    public static readonly TimeSpan RunLimit = TimeSpan.FromMinutes(8);

    /// <summary>The output folder of this run; null on a normal start.</summary>
    public static string? Folder { get; private set; }

    public static bool IsRunning => Folder is not null;

    /// <summary>
    /// The sidebar pages the smoke test opens, by their <see cref="HomeViewModel"/> command (the screenshot tests' list, less Daily QC
    /// and the Logbook, which an administrator does not open from the sidebar).
    /// </summary>
    public static readonly (string Name, string Command)[] Pages =
    [
        ("Dashboard", "GoToDashboardCommand"),
        ("Site Workspace", "GoToSiteWorkspaceCommand"),
        ("Equipment", "GoToEquipmentManagerCommand"),
        ("Boards", "GoToBoardsCommand"),
        ("Messages", "GoToMessagesCommand"),
        ("Follow-ups", "GoToFollowUpsCommand"),
        ("Quality Control", "GoToQualityControlCommand"),
        ("Dosimetry", "GoToDosimetryCommand"),
        ("Test Equipment", "GoToTestEquipmentCommand"),
        ("Shielding", "GoToShieldingCommand"),
        ("DICOM Viewer", "GoToDicomViewerCommand"),
        ("Simulation", "GoToSimulationCommand"),
        ("SimMed", "GoToSimMedCommand"),
        ("SimPhysics", "GoToSimPhysicsCommand"),
        ("CBT", "GoToCbtCommand"),
        ("Resources", "GoToResourcesCommand"),
        ("Test Suites", "GoToTestSuitesCommand"),
        ("Report Templates", "GoToReportTemplatesCommand"),
        ("Compliance", "GoToComplianceCommand"),
        ("Admin", "GoToAdminCommand"),
        ("Settings", "GoToSettingsCommand"),
        ("Client Dashboard", "GoToClientDashboardCommand"),
        ("Client Reports", "GoToClientReportViewerCommand"),
        ("Health Systems", "GoToHealthSystemsCommand"),
        ("Service Agreements", "GoToServiceAgreementsCommand"),
    ];

    /// <summary>The output folder after <see cref="Argument"/>, or null when the start is a normal one.</summary>
    public static string? FolderFrom(string[] args)
    {
        var at = Array.IndexOf(args, Argument);
        if (at < 0) return null;
        return at + 1 < args.Length && !args[at + 1].StartsWith("--", StringComparison.Ordinal)
            ? Path.GetFullPath(args[at + 1])
            : Path.Combine(Path.GetTempPath(), "olympus-smoke-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// First in <c>Program.Main</c> with <see cref="Argument"/>: a new data folder inside <paramref name="folder"/> (never the user's),
    /// no launch update, and a database key of its own, before anything reads the data folder.
    /// </summary>
    public static void Prepare(string folder)
    {
        var data = Path.Combine(folder, "data");
        if (Directory.Exists(data)) Directory.Delete(data, recursive: true);
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("OLYMPUS_DATA_DIR", data);
        Environment.SetEnvironmentVariable("OLYMPUS_NO_LAUNCH_UPDATE", "1");
        Folder = folder;
        GlobalConfig.databaseKey = DatabaseKey.Create();
    }

    /// <summary>
    /// What is wrong with the UI scale, or null: <paramref name="scale"/> (the main window's transform) must be in the allowed range
    /// (unless forced), equal the scale service's <paramref name="serviceScale"/>, and the scaled content must fit the window.
    /// </summary>
    public static string? CheckScale(double scale, double serviceScale, double min, double max, bool forced, Size content, Size client)
    {
        if (double.IsNaN(scale) || scale <= 0) return "no UI scale on the main window";
        if (!forced && (scale < min - 0.001 || scale > max + 0.001))
            return string.Format(CultureInfo.InvariantCulture, "UI scale {0:0.###} outside {1:0.##} to {2:0.##}", scale, min, max);
        if (Math.Abs(scale - serviceScale) > 0.01)
            return string.Format(CultureInfo.InvariantCulture, "UI scale {0:0.###} but the scale service says {1:0.###}", scale, serviceScale);
        if (client.Width > 0 && client.Height > 0 && (content.Width > client.Width + 2 || content.Height > client.Height + 2))
            return string.Format(CultureInfo.InvariantCulture, "content {0:0}x{1:0} is larger than the window {2:0}x{3:0}",
                content.Width, content.Height, client.Width, client.Height);
        return null;
    }

    /// <summary>Writes the report files into <paramref name="folder"/>.</summary>
    public static void Write(ReleaseSmokeReport report, string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ReportFile), JsonSerializer.Serialize(new
        {
            report.Version, report.Passed, report.Failed, report.Finished, report.StartErrors, report.Pages,
        }, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(folder, TextReportFile), report.ToText());
    }

    /// <summary>
    /// The run, on the UI thread once the main window is open: demonstration data, the administrator, every page; then the report
    /// and the exit. Never throws: a failure is in the report.
    /// </summary>
    public static async Task RunAsync(Window window, MainViewModel main, IClassicDesktopStyleApplicationLifetime desktop)
    {
        var folder = Folder!;
        var errors = new List<string>();
        void OnError(string message)
        {
            lock (errors) errors.Add(message);
        }

        List<string> TakeErrors()
        {
            lock (errors)
            {
                var taken = errors.ToList();
                errors.Clear();
                return taken;
            }
        }

        // A run that hangs still ends, failed.
        _ = Task.Delay(RunLimit).ContinueWith(_ =>
        {
            Write(new ReleaseSmokeReport(AppVersion(), DateTime.Now, [], [$"the run took longer than {RunLimit.TotalMinutes:0} minutes"]), folder);
            Environment.Exit(1);
        }, TaskScheduler.Default);

        LogService.ErrorWritten += OnError;
        var pages = new List<ReleaseSmokePage>();
        var startErrors = new List<string>();
        try
        {
            await Task.Run(() => DemoDataService.Add(DateTime.Today, includeImages: false));
            var admin = UserManager.GetUsers().First(u => u.IsAdministrator);
            GlobalConfig.currentUser = admin;
            main.CurrentUser = admin;
            main.GoToHomeCommand.Execute(null);
            await Task.Delay(SettleTime * 2);
            startErrors.AddRange(TakeErrors());

            var shots = Path.Combine(folder, "shots");
            Directory.CreateDirectory(shots);
            foreach (var (name, command) in Pages)
            {
                var clock = Stopwatch.StartNew();
                string? failure = null;
                try
                {
                    if (main.CurrentPage is not HomeViewModel home) failure = "not signed in";
                    else if (typeof(HomeViewModel).GetProperty(command)?.GetValue(home) is not ICommand go) failure = $"no {command}";
                    else go.Execute(null);
                }
                catch (Exception e)
                {
                    failure = $"{e.GetType().Name}: {e.Message}";
                }

                await Task.Delay(SettleTime);
                Dispatcher.UIThread.RunJobs();
                var scale = Scale(window, out var scaleProblem);
                failure ??= TakeErrors().FirstOrDefault() is { } error ? error : scaleProblem;
                TakeErrors();
                Shoot(window, Path.Combine(shots, $"{pages.Count + 1:00} {name}.png"));
                pages.Add(new ReleaseSmokePage(name, clock.ElapsedMilliseconds, failure, scale));
            }
        }
        catch (Exception e)
        {
            startErrors.Add($"{e.GetType().Name}: {e.Message}");
        }
        finally
        {
            LogService.ErrorWritten -= OnError;
        }

        var report = new ReleaseSmokeReport(AppVersion(), DateTime.Now, pages, startErrors);
        try { Write(report, folder); }
        catch (Exception e) { LogService.Error("The smoke test report could not be written", e); }
        LogService.Info($"Release smoke test: {(report.Passed ? "passed" : $"{report.Failed} pages failed")}");

        var code = report.Passed ? 0 : 1;
        Environment.ExitCode = code;
        GlobalConfig.currentUser = null;
        desktop.Shutdown(code);
        // A page that keeps the window open (an unsaved-work question) must not hold the release up.
        _ = Task.Delay(TimeSpan.FromSeconds(60)).ContinueWith(_ => Environment.Exit(code), TaskScheduler.Default);
    }

    private static string AppVersion() =>
        typeof(ReleaseSmoke).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    private static double Scale(Window window, out string? problem)
    {
        var host = window.FindControl<LayoutTransformControl>("ScaleHost");
        var scale = (host?.LayoutTransform as ScaleTransform)?.ScaleX ?? double.NaN;
        var settings = UiScaleService.Settings;
        var forced = Environment.GetEnvironmentVariable("OLYMPUS_UI_SCALE") is { Length: > 0 } || settings.ScaleOverride is not null;
        problem = CheckScale(scale, UiScaleService.CurrentScale, settings.MinScale, settings.MaxScale, forced,
            host?.Bounds.Size ?? default, window.ClientSize);
        return scale;
    }

    private static void Shoot(Window window, string path)
    {
        try
        {
            var size = window.ClientSize;
            var scaling = window.RenderScaling;
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)(size.Width * scaling), (int)(size.Height * scaling)), new Vector(96 * scaling, 96 * scaling));
            bitmap.Render(window);
            bitmap.Save(path, new PngBitmapEncoderOptions());
        }
        catch (Exception e)
        {
            LogService.Warn($"Smoke test: no screenshot of {Path.GetFileName(path)}", e);
        }
    }
}
