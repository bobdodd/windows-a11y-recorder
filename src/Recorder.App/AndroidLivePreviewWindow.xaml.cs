using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Recorder.Analysis;
using Recorder.Collectors.Android;

namespace Recorder.App;

public partial class AndroidLivePreviewWindow : Window
{
    private static readonly Duration NoWait = new(TimeSpan.Zero);
    private readonly AndroidLivePreview _preview;
    private readonly AndroidLiveTree _liveTree;
    private readonly IPhoneDisplay? _display;
    private readonly AndroidInteractionExploration? _exploration;
    private readonly Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> _visionProfile;
    private readonly Func<CancellationToken, Task<ProjectDescription?>> _description;
    private readonly Func<string, bool> _recordMarker;
    private readonly Action<Task> _trackExploration;
    private readonly Func<string?> _recordingFolder;
    private readonly Func<CancellationToken, Task<(IReadOnlyList<string> Recordings, string? Problem, string? Project)>> _projectRecordings;
    private readonly DispatcherTimer _timer;
    private AndroidLiveTreeWindow? _treeWindow;
    private AndroidInteractionWindow? _interactionsWindow;
    private WriteableBitmap? _bitmap;
    private AndroidLivePreviewState? _state;
    private int _streamSession;
    private ulong? _sequence;
    private bool _renderFailed;

    public AndroidLivePreviewWindow(AndroidLivePreview preview, AndroidLiveTree liveTree, IPhoneDisplay? display,
        AndroidInteractionExploration? exploration,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> visionProfile,
        Func<CancellationToken, Task<ProjectDescription?>> description,
        Func<string, bool> recordMarker, Func<string?> recordingFolder,
        Func<CancellationToken, Task<(IReadOnlyList<string> Recordings, string? Problem, string? Project)>> projectRecordings, Action<Task> trackExploration)
    {
        _recordingFolder = recordingFolder;
        _projectRecordings = projectRecordings;
        _preview = preview;
        _liveTree = liveTree;
        _display = display;
        _exploration = exploration;
        _visionProfile = visionProfile;
        _description = description;
        _recordMarker = recordMarker;
        _trackExploration = trackExploration;
        InitializeComponent();
        _timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(34)
        };
        _timer.Tick += (_, _) => RefreshFrame();
        Loaded += (_, _) =>
        {
            _timer.Start();
            RefreshFrame();
            CloseButton.Focus();
        };
        Closed += (_, _) =>
        {
            StopExploration();
            _timer.Stop();
            ClearImage();
        };
    }

    internal void StopExploration()
    {
        _interactionsWindow?.Stop();
    }

    private void RefreshFrame()
    {
        if (_renderFailed || WindowState == WindowState.Minimized || !IsVisible)
        {
            return;
        }

        var snapshot = _preview.Current;
        if (_streamSession != snapshot.StreamSession || snapshot.Frame is null)
        {
            ClearImage();
            _streamSession = snapshot.StreamSession;
        }

        if (_state != snapshot.State)
        {
            _state = snapshot.State;
            SetStatus(snapshot.State switch
            {
                AndroidLivePreviewState.ShowingFrames => "Showing the live recording stream.",
                AndroidLivePreviewState.StreamUnavailable => "The phone's screen stream is unavailable. The recording can continue without it.",
                AndroidLivePreviewState.FramesUnavailable => "Preview frames are unavailable. The phone's video stream is still being recorded.",
                AndroidLivePreviewState.Stopped => "The Android recording has stopped.",
                _ => "Waiting for a picture from the phone."
            });
        }

        if (snapshot.Frame is not { } frame || frame.Sequence == _sequence ||
            !MemoryMarshal.TryGetArray(frame.Rgb, out var rgb) || rgb.Array is null)
        {
            return;
        }

        try
        {
            TryPresent(frame, rgb.Array, rgb.Offset);
        }
        catch (COMException exception)
        {
            Trace.TraceWarning("Android preview could not draw a frame: {0}", exception.Message);
            _renderFailed = true;
            _timer.Stop();
            ClearImage();
            SetStatus("Windows could not draw the preview. Close and reopen it to try again. This does not stop the recording.");
        }
    }

    private void TryPresent(AndroidLivePreviewFrame frame, byte[] rgb, int offset)
    {
        var bitmap = _bitmap ?? new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Rgb24, null);
        if (!bitmap.TryLock(NoWait))
        {
            // If the render thread is busy, try the newest picture next tick.
            return;
        }

        try
        {
            bitmap.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height), rgb, checked(frame.Width * 3), offset);
        }
        finally
        {
            bitmap.Unlock();
        }

        if (_bitmap is null)
        {
            _bitmap = bitmap;
            PhoneImage.Source = bitmap;
        }
        _sequence = frame.Sequence;
    }

    private void SetStatus(string text)
    {
        PreviewStatus.Text = text;
        var peer = UIElementAutomationPeer.FromElement(PreviewStatus) ??
            UIElementAutomationPeer.CreatePeerForElement(PreviewStatus);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void ClearImage()
    {
        if (_bitmap is not null)
        {
            PhoneImage.Source = null;
            _bitmap = null;
            _sequence = null;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            StopExploration();
            Close();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        StopExploration();
        Close();
    }

    private void InteractionsButton_Click(object sender, RoutedEventArgs e) => OpenInvestigation(exploreApp: false);

    /// <summary>
    /// Explores the app as the project's one exploration: it carries on from the state saved at the end of the newest of
    /// the project's earlier recordings that saved one, and says which before any input is sent. With none saved it asks
    /// before starting from nothing. A state that cannot be read is refused with the reason and nothing is sent; it is never
    /// repaired. What it looked in, the project and each of its recordings with what each held, is written to the Explorer
    /// lane and, for a run it starts, to the report.
    /// </summary>
    private async void ExploreButton_Click(object sender, RoutedEventArgs e)
    {
        if (_interactionsWindow is not null)
        {
            OpenInvestigation(exploreApp: true);
            return;
        }
        ExploreButton.IsEnabled = false;
        try
        {
            var current = _recordingFolder();
            var (recordings, problem, project) = await _projectRecordings(CancellationToken.None);
            if (problem is not null)
            {
                PreviewStatus.Text = $"Explore app could not look for this project's saved exploration: {problem}. Nothing was sent to the " +
                    "phone. Choose New exploration to start one from nothing.";
                _recordMarker($"Recorder Explore app start: the project's saved exploration could not be looked for: {problem}. Nothing was sent to the phone.");
                return;
            }
            // What was looked in goes to the Explorer lane and the report, so a run that did not carry on can be read later.
            var lookup = AndroidSavedExploration.Lookup(project, recordings, current);
            var earlier = recordings.Where(folder => current is null || !SameFolder(folder, current));
            if (AndroidSavedExploration.NewestIn(earlier) is not { } newest)
            {
                // Starting from nothing in a project with recordings is asked, as a run expected to carry on may not.
                if (MessageBox.Show(this, $"No earlier recording in this project holds an exploration that was not removed. {lookup} " +
                        "Start a new exploration from nothing?", "Explore app", MessageBoxButton.YesNo, MessageBoxImage.Question,
                        MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    PreviewStatus.Text = $"No exploration was started, and nothing was sent to the phone. {lookup}";
                    _recordMarker($"Recorder Explore app start: {lookup} No earlier recording holds an exploration that was not removed; " +
                        "the tester chose not to start from nothing, so nothing was sent to the phone.");
                    return;
                }
                var fresh = $"{lookup} No earlier recording holds an exploration that was not removed; the tester chose to start from nothing.";
                PreviewStatus.Text = "No earlier recording in this project holds an exploration that was not removed, so this one starts from nothing.";
                _recordMarker($"Recorder Explore app start: {fresh}");
                OpenInvestigation(exploreApp: true, lookup: fresh);
                return;
            }
            AndroidSavedExploration state;
            try
            {
                state = AndroidSavedExploration.Load(newest);
            }
            catch (AndroidSavedStateException ex)
            {
                PreviewStatus.Text = $"The exploration cannot carry on from recording {Path.GetFileName(Path.TrimEndingDirectorySeparator(newest))}, " +
                    $"the newest in this project that saved one: {ex.Message}. Nothing was sent to the phone. Choose New exploration to start one " +
                    "from nothing.";
                _recordMarker($"Recorder Explore app start: {lookup} The newest saved state, in recording " +
                    $"{Path.GetFileName(Path.TrimEndingDirectorySeparator(newest))}, was refused: {ex.Message}. Nothing was sent to the phone.");
                return;
            }
            // A later recording of the project whose folder is not where the recordings are cannot be looked in, so it is said.
            var unseen = earlier.SkipWhile(folder => !SameFolder(folder, newest)).Skip(1).Count(folder => !Directory.Exists(folder));
            var removed = AndroidSavedExploration.RemovedAfter(earlier, newest);
            PreviewStatus.Text = $"Carrying on this project's exploration from the state saved at the end of recording {state.Recording}" +
                (state.Recordings.Count > 1 ? $", which has run over {state.Recordings.Count} recordings." : ".") +
                (removed == 0 ? "" : $" {(removed == 1 ? "1 later recording was" : $"{removed} later recordings were")} removed from the " +
                    $"exploration, so {(removed == 1 ? "its" : "their")} results are left out.") +
                (unseen == 0 ? "" : $" {(unseen == 1 ? "1 later recording" : $"{unseen} later recordings")} of the project " +
                    $"{(unseen == 1 ? "is" : "are")} not in the recordings folder, so {(unseen == 1 ? "its" : "their")} saved state could not be looked for.");
            var carrying = $"{lookup} It carries on from the state saved at the end of recording {state.Recording}.";
            _recordMarker($"Recorder Explore app start: {carrying}");
            OpenInvestigation(exploreApp: true, state, carrying);
        }
        finally
        {
            ExploreButton.IsEnabled = true;
        }
    }

    /// <summary>Starts an exploration from nothing, whatever the project's recordings saved.</summary>
    private void NewExplorationButton_Click(object sender, RoutedEventArgs e)
    {
        const string chosen = "The tester chose New exploration, so this exploration started from nothing and no saved state was looked for.";
        if (_interactionsWindow is null)
        {
            PreviewStatus.Text = "Starting a new exploration from nothing; no saved state is carried on.";
            _recordMarker($"Recorder Explore app start: {chosen}");
        }
        OpenInvestigation(exploreApp: true, lookup: chosen);
    }

    /// <summary>
    /// Takes the last recording of the project's exploration out of it, after asking: the newest recording, this one too,
    /// whose state was saved and not removed. The next exploration then carries on from the recording before it.
    /// </summary>
    private async void RemoveLastButton_Click(object sender, RoutedEventArgs e)
    {
        if (_interactionsWindow is not null)
        {
            PreviewStatus.Text = "Close the investigation window before removing a recording, so no run carries on from the one removed. " +
                "Nothing was changed.";
            return;
        }
        RemoveLastButton.IsEnabled = false;
        try
        {
            var current = _recordingFolder();
            var (recordings, problem, _) = await _projectRecordings(CancellationToken.None);
            if (problem is not null)
            {
                PreviewStatus.Text = $"The last recording could not be found: {problem}. Nothing was changed.";
                return;
            }
            // This recording's own state, saved by a run in it, is the exploration's newest when it has one.
            var all = current is null || recordings.Any(folder => SameFolder(folder, current)) ? recordings : [.. recordings, current];
            if (AndroidSavedExploration.NewestIn(all) is not { } last)
            {
                PreviewStatus.Text = "No recording of this project holds an exploration that has not been removed, so there is nothing " +
                    "to remove. Nothing was changed.";
                return;
            }
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(last));
            var before = AndroidSavedExploration.NewestIn(all.Where(folder => !SameFolder(folder, last)));
            var then = before is null ? "the next exploration starts from nothing, as no recording before it holds one" :
                $"the next exploration carries on from recording {Path.GetFileName(Path.TrimEndingDirectorySeparator(before))}";
            if (MessageBox.Show(this, $"Remove recording {name} from this project's exploration? Its results are left out and {then}. " +
                    "The recording and its saved state are kept.", "Remove last recording", MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                PreviewStatus.Text = "No recording was removed.";
                return;
            }
            try
            {
                AndroidSavedExploration.Remove(last, DateTimeOffset.Now);
            }
            catch (Exception ex) when (ex is AndroidSavedStateException or IOException or UnauthorizedAccessException)
            {
                PreviewStatus.Text = $"Recording {name} could not be removed from the exploration: {ex.Message}. Nothing was changed.";
                return;
            }
            PreviewStatus.Text = $"Recording {name} was removed from this project's exploration; {then}.";
        }
        finally
        {
            RemoveLastButton.IsEnabled = true;
        }
    }

    private static bool SameFolder(string one, string other) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(one)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(other)),
            StringComparison.OrdinalIgnoreCase);

    // One investigation or exploration at a time: both send phone input through the same exploration service.
    private void OpenInvestigation(bool exploreApp, AndroidSavedExploration? continuing = null, string? lookup = null)
    {
        if (_interactionsWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }
            open.Activate();
            return;
        }
        // Keep the existing tree beside the starting frame. Do not interpret it
        // before the model returns or substitute a later tree during matching.
        var start = _exploration?.Capture();
        var picture = start is null ? _preview.Current.Frame : start.Frame;
        var tree = start?.Tree ?? _liveTree.Current;
        var window = new AndroidInteractionWindow(picture, tree, _display, _exploration, start,
            _visionProfile, _description, _recordMarker, _trackExploration, exploreApp, continuing,
            exploreApp ? _recordingFolder() : null, lookup) { Owner = this };
        PlaceTreeWindow(window);
        _interactionsWindow = window;
        window.Closed += (_, _) =>
        {
            _interactionsWindow = null;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (IsActive && IsVisible)
                {
                    (exploreApp ? ExploreButton : InteractionsButton).Focus();
                }
            }));
        };
        window.Show();
    }

    private void TreeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_treeWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }
            open.Activate();
            return;
        }

        var window = new AndroidLiveTreeWindow(_liveTree) { Owner = this };
        PlaceTreeWindow(window);
        _treeWindow = window;
        window.Closed += (_, _) =>
        {
            _treeWindow = null;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (IsActive && IsVisible)
                {
                    TreeButton.Focus();
                }
            }));
        };
        window.Show();
    }

    private void PlaceTreeWindow(Window window)
    {
        // Put both views on screen when the preview is on the primary
        // display and there is room. Otherwise use the normal owned-window
        // placement so a preview on another display keeps its inspector there.
        var area = SystemParameters.WorkArea;
        if (!area.Contains(Left, Top) || Left + ActualWidth > area.Right)
        {
            return;
        }

        const double gap = 8;
        var right = area.Right - Left - ActualWidth - gap;
        var left = Left - area.Left - gap;
        var room = Math.Max(right, left);
        if (room < window.MinWidth || area.Height < window.MinHeight)
        {
            return;
        }
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Width = Math.Min(window.Width, room);
        window.Height = Math.Min(window.Height, area.Height);
        window.Left = right >= left ? Left + ActualWidth + gap : Left - gap - window.Width;
        window.Top = Math.Clamp(Top, area.Top, area.Bottom - window.Height);
    }
}
