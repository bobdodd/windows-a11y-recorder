using System.Runtime.InteropServices;
using Recorder.Coordinator;
using Recorder.Database;
using Recorder.WindowsCapture;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("Recorder.CaptureHost must run on Windows.");
    return 2;
}

NativeMethods.EnablePerMonitorDpiAwareness();

var outputRoot = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    "Windows A11y Recorder");
TimeSpan? duration = null;
var captureMicrophone = false;
var captureSystemAudio = false;
var captureBrowserEvidence = false;
string? chromiumExecutablePath = null;
string? browserStartUrl = null;
int? browserRemoteDebuggingPort = null;

for (var index = 0; index < args.Length; index++)
{
    switch (args[index])
    {
        case "--output" when index + 1 < args.Length:
            outputRoot = Path.GetFullPath(args[++index]);
            break;
        case "--duration-seconds" when
            index + 1 < args.Length &&
            int.TryParse(args[++index], out var seconds) &&
            seconds > 0:
            duration = TimeSpan.FromSeconds(seconds);
            break;
        case "--audio":
            captureMicrophone = true;
            captureSystemAudio = true;
            break;
        case "--microphone":
            captureMicrophone = true;
            break;
        case "--system-audio":
            captureSystemAudio = true;
            break;
        case "--browser":
            captureBrowserEvidence = true;
            break;
        case "--browser-path" when index + 1 < args.Length:
            captureBrowserEvidence = true;
            chromiumExecutablePath = Path.GetFullPath(args[++index]);
            break;
        case "--browser-url" when index + 1 < args.Length:
            captureBrowserEvidence = true;
            browserStartUrl = args[++index];
            break;
        case "--browser-remote-debugging-port" when
            index + 1 < args.Length &&
            int.TryParse(args[++index], out var port) &&
            port is > 0 and <= 65535:
            captureBrowserEvidence = true;
            browserRemoteDebuggingPort = port;
            break;
        default:
            Console.Error.WriteLine(
                "Usage: Recorder.CaptureHost [--output PATH] " +
                "[--duration-seconds NUMBER] " +
                "[--audio | --microphone | --system-audio] " +
                "[--browser] [--browser-path PATH] [--browser-url URL] " +
                "[--browser-remote-debugging-port PORT]");
            return 64;
    }
}
// The capture host records to the same database as the app. Only one of
// them can use it at a time.
SessionDatabase database;
try
{
    database = await SessionDatabase.StartAsync(RecorderDatabaseLocation.ForCurrentUser());
}
catch (Exception exception)
{
    Console.Error.WriteLine($"The database could not start. {exception.Message}");
    return 4;
}

await using var databaseLifetime = database;
// The capture host cannot ask, so it warns and records (RecordingSpace).
if (RecordingSpace.Warning(RecordingSpace.Read(
    [new RecordingFolder(outputRoot, "the recordings folder"),
     new RecordingFolder(RecorderDatabaseLocation.DataDirectory, "the recorder's database")])) is { } spaceWarning)
{
    Console.Error.WriteLine(spaceWarning);
}

await using var coordinator = new SessionCoordinator(WindowsCollectorFactory.Create, database);
try
{
    var status = await coordinator.StartAsync(new RecordingOptions
    {
        OutputRoot = outputRoot,
        CaptureMicrophone = captureMicrophone,
        CaptureSystemAudio = captureSystemAudio,
        CaptureBrowserEvidence = captureBrowserEvidence,
        ChromiumExecutablePath = chromiumExecutablePath,
        BrowserStartUrl = browserStartUrl,
        BrowserRemoteDebuggingPort = browserRemoteDebuggingPort
    });

    using var stopSignal = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        stopSignal.Cancel();
    };

    Console.WriteLine("Windows Accessibility Recorder");
    Console.WriteLine(
        $"Recording input, accessibility, windows, desktop frames" +
        $"{(captureMicrophone || captureSystemAudio ? ", audio" : string.Empty)}" +
        $"{(captureBrowserEvidence ? ", and instrumented browser evidence" : string.Empty)} to: " +
        status.SessionDirectory);
    Console.WriteLine(
        duration is null
            ? "Press Ctrl+C to stop."
            : $"Stopping automatically after {duration.Value.TotalSeconds:N0} seconds.");

    try
    {
        await Task.Delay(duration ?? Timeout.InfiniteTimeSpan, stopSignal.Token);
    }
    catch (OperationCanceledException) when (stopSignal.IsCancellationRequested)
    {
    }

    status = await coordinator.StopAsync();
    Console.WriteLine(
        $"Stopped. Accepted {status.AcceptedEvents:N0} records; " +
        $"dropped {status.DroppedEvents:N0}.");
    if (status.Database is { } stored)
    {
        Console.WriteLine(
            $"Database: {stored.Written:N0} written, {stored.Rejected:N0} rejected, " +
            $"{stored.Dropped:N0} dropped, {stored.Unwritten:N0} not written.");
    }

    if (status.State != RecordingSessionState.Completed)
    {
        Console.Error.WriteLine(status.Message);
    }

    return status.State == RecordingSessionState.Completed ? 0 : 3;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

internal static class NativeMethods
{
    private static readonly nint PerMonitorAwareV2 = new(-4);

    public static void EnablePerMonitorDpiAwareness()
    {
        _ = SetProcessDpiAwarenessContext(PerMonitorAwareV2);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessDpiAwarenessContext(nint value);
}
