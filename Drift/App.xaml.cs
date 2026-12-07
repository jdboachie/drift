using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Drift;

public partial class App : Application
{
    private static readonly object Gate = new();
    private static MainWindow? _window;

    /// <summary>Drift's main window (not a private one).</summary>
    internal static MainWindow? Main => _window;
    private static DispatcherQueue? _queue;
    // Links handed over by another Drift before this one's window was up.
    private static readonly List<Uri> Early = new();

    public App()
    {
        InitializeComponent();
        // What went wrong, for the next look: %LOCALAPPDATA%\Drift\crash.log.
        UnhandledException += (_, e) =>
        {
            // XAML's own message too: for its errors it often says what failed when the exception doesn't.
            LogCrash(e.Exception, e.Message);
            // A button or menu item that failed shouldn't take every open tab down with it: noted, and
            // Drift carries on.
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash(e.ExceptionObject as Exception);
        // Always: every exception as it's thrown, caught or not, with where it came from, in first-chance.log. A crash
        // XAML reports only as a fail-fast ("Unspecified error", a stowed exception) starts as one of these, and the
        // crash dump Windows keeps doesn't hold it (2026-11-27: one at 13:43 couldn't be traced back for want of it;
        // the user: "always keep the instrumentation in... so we always have eyes on it").
        AppDomain.CurrentDomain.FirstChanceException += (_, e) => LogFirstChance(e.Exception);
        // A layout that never settles crashes with only "Layout cycle detected"; this names the elements going round,
        // in the debugger's output (attach cdb), and costs nothing till it happens. Always on, as the log above is.
        DebugSettings.LayoutCycleTracingLevel = LayoutCycleTracingLevel.High;
    }

    [ThreadStatic] private static bool _loggingFirstChance;
    private static readonly object FirstChanceGate = new();

    /// <summary>Past this, first-chance.log starts again, the last one kept as first-chance.old.log.</summary>
    private const long FirstChanceLogCap = 8 * 1024 * 1024;

    private static void LogFirstChance(Exception error)
    {
        // Writing the log may throw too: not again from inside itself.
        if (_loggingFirstChance) return;
        _loggingFirstChance = true;
        try
        {
            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Drift");
            var path = System.IO.Path.Combine(folder, "first-chance.log");
            var entry = $"{DateTime.Now:O} [{Environment.CurrentManagedThreadId}] {error.GetType().Name}: {error.Message}{Environment.NewLine}{new System.Diagnostics.StackTrace(1, false)}{Environment.NewLine}";
            // Threads take turns, or one's write is lost to the other's.
            lock (FirstChanceGate)
            {
                System.IO.Directory.CreateDirectory(folder);
                if (new System.IO.FileInfo(path) is { Exists: true, Length: > FirstChanceLogCap })
                    System.IO.File.Move(path, System.IO.Path.Combine(folder, "first-chance.old.log"), overwrite: true);
                System.IO.File.AppendAllText(path, entry);
            }
        }
        catch
        {
            // Nowhere to write it.
        }
        finally
        {
            _loggingFirstChance = false;
        }
    }

    internal static void LogCrash(Exception? error, string? message = null)
    {
        try
        {
            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Drift");
            System.IO.Directory.CreateDirectory(folder);
            var said = string.IsNullOrWhiteSpace(message) ? "" : $"{message}{Environment.NewLine}";
            System.IO.File.AppendAllText(System.IO.Path.Combine(folder, "crash.log"),
                $"{DateTime.Now:O}{Environment.NewLine}{said}{error}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Nowhere to write it.
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        StartupTrace.Mark("launched");
        // Registered as a browser from somewhere else (the app moved, or was rebuilt elsewhere):
        // point Windows at this copy.
        DefaultBrowser.RefreshIfRegistered();
        // The web engine starts while the window is made, rather than when the tab in front first asks for it.
        MainWindow.StartEngine();

        var uris = CommandLine.UrisIn(Environment.GetCommandLineArgs().Skip(1)).ToList();
        lock (Gate)
        {
            uris.AddRange(Early);
            Early.Clear();
            _queue = DispatcherQueue.GetForCurrentThread();
            _window = new MainWindow(uris);
        }
        StartupTrace.Mark("window built");
        _window.Activate();
        StartupTrace.Mark("activated");
        StartupTrace.MarkFirstFrame();
    }

    /// <summary>
    /// Another Drift was started and handed its arguments over (Program.Main): open its links here.
    /// Raised on a background thread.
    /// </summary>
    internal static void OnRedirected(AppActivationArguments activation)
    {
        var uris = CommandLine.UrisIn(activation);
        lock (Gate)
        {
            if (_window is null || _queue is null)
            {
                Early.AddRange(uris);
                return;
            }
            var window = _window;
            _queue.TryEnqueue(() => window.OpenFromLaunch(uris));
        }
    }
}
