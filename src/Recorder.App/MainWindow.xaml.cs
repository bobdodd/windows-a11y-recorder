using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Npgsql;
using Recorder.Collectors.Android;
using Recorder.Coordinator;
using Recorder.Database;
using Recorder.Database.RecordingFiles;
using Recorder.Recreation;
using Recorder.Session;
using Recorder.WindowsCapture;

namespace Recorder.App;

public partial class MainWindow : Window
{
    private static readonly string[] BrowserChannels =
    [
        "browser.lifecycle",
        "browser.listener",
        "browser.dispatch",
        "browser.timer",
        "browser.scheduler",
        "browser.navigation",
        "browser.dom",
        "browser.cookie",
        "browser.interaction",
        "browser.layout",
        "browser.presentation",
        "browser.network",
        "browser.resources",
        "browser.accessibility",
        "browser.compositor",
        "browser.animation",
        "browser.script"
    ];
    private static readonly HashSet<string> FilteredChannels =
    [
        "input.keyboard",
        "input.keyboard-hook",
        "input.mouse",
        "input.mouse-hook",
        Recorder.Contracts.AndroidTouchRecords.KeyChannel,
        Recorder.Contracts.AndroidTouchRecords.TouchChannel,
        "accessibility.uia.events",
        "window.foreground",
        "system.preferences",
        "graphics.desktop.frames",
        Recorder.Contracts.AndroidFrameRecords.FramesChannel,
        Recorder.Contracts.AndroidScreenshotRecords.Channel,
        "graphics.magnifier",
        "browser.preferences",
        "system.assistive-technology",
        Recorder.Contracts.AndroidTalkBackRecords.SpeechChannel,
        "audio.microphone",
        "audio.system",
        Recorder.Contracts.AndroidSoundRecords.Channel,
        "audio.screen-reader",
        "session.annotations",
        Recorder.Contracts.AndroidExplorerRecords.Channel,
        .. BrowserChannels
    ];
    private static readonly JsonSerializerOptions InspectorJsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _playbackTimer;
    private readonly Stopwatch _playbackStopwatch = new();
    private readonly BusyIndicator _busy;
    // "Phone sound" while a recording of a phone is open (Android slice 4b).
    private string _systemSoundName = "System audio";
    // "Phone keys" and "Touches" while a recording of a phone is open
    // (Android slice 5b).
    private string _keysName = "Keyboard";
    private string _pointerName = "Mouse";
    private string _automationName = "UIA";
    // The TalkBack collector of the Android recording in progress, for its
    // reminder at Stop; null for a desktop recording.
    private AndroidTalkBackCollector? _talkBack;

    private readonly HashSet<string> _announcedHealthReasons =
        new(StringComparer.Ordinal);
    private SessionCoordinator? _coordinator;
    private RecreationSession? _recreation;
    private SessionDatabase? _database;
    private string? _databaseStartError;
    private SessionAudioPlayer? _audioPlayer;
    private SessionPlaybackArchive? _playbackArchive;
    private RecordingFileDocuments? _recordedDocuments;
    private HashSet<string> _visibleTimelineChannels = new(StringComparer.Ordinal);
    private long _visibleTimelineEventCount;

    // The status line shows the event at or before the playhead. Lookups
    // are coalesced: while one runs, only the latest position waits, and a
    // result is discarded if the recording, filters, or status line changed
    // since it was requested.
    private long? _pendingNearestPosition;
    private bool _nearestLookupRunning;
    private long _nearestVersion;
    private long _playbackAnchorNanoseconds;
    private long _playbackPositionNanoseconds;
    private long _timelineViewportStartNanoseconds;
    private long _timelineViewportDurationNanoseconds;
    private int _displayedFrameIndex = -1;
    private bool _allowClose;
    private bool _transitioning;
    private bool _isPlaying;
    private bool _updatingSlider;
    private bool _updatingTimelineControls;
    private bool _updatingBrowserNavigationSelection;

    public MainWindow()
    {
        InitializeComponent();
        _busy = new BusyIndicator(
            this,
            BusyPanel,
            BusyProgressBar,
            BusyTextBlock);
        OutputRootTextBox.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Windows A11y Recorder");
        ChromiumPathTextBox.Text = GetDefaultChromiumExecutablePath();
        LoadCheckSettings();
        _statusTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(250),
            DispatcherPriority.Background,
            (_, _) => RefreshStatus(),
            Dispatcher);
        _playbackTimer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(33),
            DispatcherPriority.Render,
            (_, _) => AdvancePlayback(),
            Dispatcher);
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        Closing += OnClosing;
        Loaded += OnLoaded;
    }

    // The database starts before a recording can. Recordings are stored in
    // it and opened from it, so while it cannot start the app neither
    // records nor opens recordings, and says why.
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        LoadLayout();
        _transitioning = true;
        StartButton.IsEnabled = false;
        OpenRecordingButton.IsEnabled = false;
        StatusTextBlock.Text = "Starting the database.";
        var busy = _busy.Begin("Starting the database.");
        try
        {
            _database = await SessionDatabase.StartAsync(RecorderDatabaseLocation.ForCurrentUser());
            StatusTextBlock.Text = _database.InterruptedRecordingsAtStart == 0
                ? "Ready to record."
                : $"Ready to record. {_database.InterruptedRecordingsAtStart:N0} recordings left open " +
                    "by an earlier run were marked interrupted in the database.";
            busy.Dispose();
            _busy.AnnounceCompleted(StatusTextBlock.Text);
        }
        catch (Exception exception)
        {
            _databaseStartError = exception.Message;
            StatusTextBlock.Text = DatabaseUnavailableText;
            busy.Dispose();
            MessageBox.Show(
                this,
                $"{exception.Message}{Environment.NewLine}{Environment.NewLine}" +
                "Recordings cannot be made or opened until the database starts. " +
                "Close the app and start it again.",
                "The database could not start",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            busy.Dispose();
            _transitioning = false;
            StartButton.IsEnabled = _database is not null;
            OpenRecordingButton.IsEnabled = _database is not null;
        }

        await ShowProjectChoicesAsync();
        await StartAnalysisAsync();
        OfferModelSetup();
    }

    private string DatabaseUnavailableText =>
        "The database could not start, so recordings cannot be made or opened. " +
        _databaseStartError;

    private async void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_transitioning || _database is null)
        {
            return;
        }

        // An Android recording (android-implementation-plan.md, slices 2 to
        // 4) records the companion app, the phone clock, the display, the
        // screen, the phone's sound and the PC's microphone; the PC's other
        // collectors are not used.
        var android = AndroidTargetRadioButton.IsChecked == true;
        string? androidSerial = null;
        if (android)
        {
            if (_androidReport is not { Phone: PhoneState.Connected, Serial: { } serial })
            {
                MessageBox.Show(
                    this,
                    "The phone is not connected and allowed. The Android device checks panel says what to do.",
                    "No phone to record",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            androidSerial = serial;
        }
        else if (!AnyChannelSelected())
        {
            MessageBox.Show(
                this,
                "Select at least one capture channel.",
                "No capture channels selected",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        string? chromiumPath = null;
        string? browserStartUrl = null;
        string? browserProfileDirectory = null;
        var fullWalkInterval = 0;
        if (!android && !TryValidateBrowserCapture(
                out chromiumPath,
                out browserStartUrl,
                out browserProfileDirectory,
                out fullWalkInterval))
        {
            return;
        }

        // The drives a recording writes to are checked before it starts, and
        // the user decides whether to record when one is low or cannot be
        // read (owner, 2026-12-05; RecordingSpace).
        if (!await ConfirmFreeSpaceAsync())
        {
            return;
        }

        // The recording's readable name, asked for each time (owner,
        // 2026-11-14: "Prompt on Start"); it may be left empty, and one
        // another recording in the project has is refused before it starts
        // (recording-names.md).
        if (AskRecordingName(androidSerial) is not { } naming)
        {
            return;
        }

        PausePlayback();
        _transitioning = true;
        SetConfigurationEnabled(false);
        OpenRecordingButton.IsEnabled = false;
        StatusTextBlock.Text = "Starting recording.";
        _announcedHealthReasons.Clear();
        _talkBack = null;
        var busy = _busy.Begin("Starting recording.");

        try
        {
            _coordinator = android
                ? new SessionCoordinator(
                    _ => AndroidCollectors(androidSerial!, naming.Project),
                    _database)
                : new SessionCoordinator(WindowsCollectorFactory.Create, _database);
            var status = await _coordinator.StartAsync(new RecordingOptions
            {
                OutputRoot = OutputRootTextBox.Text,
                ProjectId = naming.Project,
                Name = naming.Name,
                AndroidPreRecordingTextSizes = naming.TextSizes,
                CaptureKeyboardAndMouse = !android && InputCheckBox.IsChecked == true,
                CaptureUiAutomation = !android && AutomationCheckBox.IsChecked == true,
                CaptureForegroundWindow = !android && WindowCheckBox.IsChecked == true,
                CaptureDesktopFrames = !android && FramesCheckBox.IsChecked == true,
                CaptureMicrophone = android || MicrophoneCheckBox.IsChecked == true,
                CaptureSystemAudio = !android && SystemAudioCheckBox.IsChecked == true,
                CaptureBrowserEvidence = !android && BrowserEvidenceCheckBox.IsChecked == true,
                ChromiumExecutablePath = chromiumPath,
                BrowserStartUrl = browserStartUrl,
                BrowserProfileDirectory = browserProfileDirectory,
                BrowserFullWalkInterval = fullWalkInterval
            });
            SessionFolderTextBox.Text = status.SessionDirectory;
            StartButton.IsEnabled = false;
            StopButton.IsEnabled = true;
            MarkerButton.IsEnabled = true;
            OpenFolderButton.IsEnabled = true;
            EnableAndroidLivePreview();
            ApplyLayout();
            _statusTimer.Start();
            RefreshStatus();
            busy.Dispose();
            var started = naming.Name is { } named ? $"Recording {named} started." : "Recording started.";
            _busy.AnnounceCompleted(naming.TextSizes is null ? started : $"Text-size snapshot collected for this recording. {started}");
            StopButton.Focus();
        }
        catch (Exception exception)
        {
            await CloseAndroidLivePreviewAsync();
            StatusTextBlock.Text = "Recording could not start.";
            busy.Dispose();
            MessageBox.Show(
                this,
                exception.Message,
                "Recording could not start",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            await DisposeCoordinatorAsync();
            SetConfigurationEnabled(true);
            OpenRecordingButton.IsEnabled = true;
            StartButton.IsEnabled = true;
            StartButton.Focus();
        }
        finally
        {
            busy.Dispose();
            _transitioning = false;
        }
    }

    private async Task<bool> ConfirmFreeSpaceAsync()
    {
        var folders = new[]
        {
            new RecordingFolder(OutputRootTextBox.Text, "the recordings folder"),
            new RecordingFolder(RecorderDatabaseLocation.DataDirectory, "the recorder's database")
        };
        // A network share can be slow to answer; Start cannot be pressed
        // again while it is read.
        _transitioning = true;
        IReadOnlyList<RecordingVolume> volumes;
        try
        {
            volumes = await Task.Run(() => RecordingSpace.Read(folders));
        }
        finally
        {
            _transitioning = false;
        }

        if (RecordingSpace.Warning(volumes) is not { } warning)
        {
            return true;
        }

        StatusTextBlock.Text = "Free space is low or could not be read.";
        return MessageBox.Show(
            this,
            warning + Environment.NewLine + Environment.NewLine + "Record anyway?",
            "Low free space",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    // The companion collector is first, so it is started first and stopped
    // last: the screen collector places its packets by the companion's clock
    // fit, and its first packets wait for the first clock sample. The sound
    // collector comes after the screen collector, whose server sends the
    // sound, and so stops before it (slice 4). The PC's microphone is
    // recorded with the phone, as the design decided ("phone plus PC's mic").
    // When the first sound packet arrives, the companion raises the phone's
    // Accessibility volume to at least 80% and leaves it there (slice 4,
    // step 4c). The touch collector reads the phone's raw input events with
    // getevent, placing them by the companion's clock fit and turning each
    // position by the companion's display rotation (slice 5). The TalkBack
    // collector reads TalkBack's log lines with logcat, placed the same way
    // (slice 6); it is kept so that Stop can remind the tester that
    // TalkBack's log level is still Verbose. The accessibility collector
    // asks the companion app for every accessibility event and places each
    // by the same clock fit (slice 7, step 7a); it comes after the companion
    // collector and so stops before it. The settings collector reads the
    // phone's settings with adb at the start and the stop, and again each
    // time the companion app reports one changed (slice 8, step 8a). The
    // device collector reads the display density at the start and the
    // stop, and the version of each app the tree collector saw at the stop
    // (android-checks.md, step 2); it comes before the tree collector, and
    // so stops after it. The screenshot collector asks the companion app for
    // a screenshot at the start and each time a window settles, and writes
    // each as a PNG (android-checks.md, step 4a).
    private Recorder.Contracts.ICaptureCollector[] AndroidCollectors(string serial, Guid project)
    {
        var adb = new AdbProcess(AndroidTools.Adb(AndroidTools.DataFolder));
        var companion = new AndroidCompanionCollector(
            adb,
            serial,
            accessibilityVolumePercent: AndroidCompanionCollector.AccessibilityVolumePercent);
        var server = Path.Combine(AndroidTools.BundledFolder(AppContext.BaseDirectory), AndroidTools.ScrcpyServer.Name);
        var screen = new AndroidScreenCollector(adb, serial, server, companion);
        _androidLivePreview = screen.LivePreview;
        _androidLiveDisplay = companion;
        _talkBack = new AndroidTalkBackCollector(adb, serial, companion);
        var trees = new AndroidAccessibilityTreeCollector(serial, companion, companion);
        _androidLiveTree = trees.LiveTree;
        var touch = new AndroidTouchCollector(adb, serial, companion, companion);
        var accessibility = new AndroidAccessibilityCollector(serial, companion, companion);
        _androidInteractionExploration = new(screen.LivePreview, trees.LiveTree, accessibility, touch, companion, adb, serial, _talkBack);
        // Each input the explorer sends, with what it was for, and each place it decided, go on the recording's Explorer channel.
        _androidInteractionExploration.ConfigureExplorerLog(() => _coordinator?.ElapsedNanoseconds,
            (type, payload, at) => _coordinator?.AddExplorerEvent(type, payload, at) == true);
        _androidInvestigationProject = project;
        var settings = new AndroidSettingsCollector(adb, serial, companion, companion);
        // A toast's time on screen comes from the phone's Time to take action setting as recorded, and the longest wait
        // for one from the project's settings.
        _androidInteractionExploration.ConfigureMessageTimeout(() => settings.Current(Recorder.Session.PhoneStatusChecks.MessageTimeoutSetting));
        _androidInteractionExploration.ConfigureToastWaitCap(ToastWaitCapAsync);
        return
        [
            companion,
            screen,
            new AndroidSoundCollector(serial, screen, companion, companion.RaiseAccessibilityVolume),
            touch,
            _talkBack,
            accessibility,
            new AndroidDeviceCollector(adb, serial, trees),
            trees,
            new AndroidScreenshotCollector(serial, companion, companion),
            settings,
            new Recorder.Collectors.Audio.AudioCollector(new Recorder.Collectors.Audio.AudioCaptureOptions(true, false))
        ];
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        await StopRecordingAsync();
    }

    private void MarkerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_coordinator?.AddMarker(MarkerNoteTextBox.Text) == true)
        {
            StatusTextBlock.Text = string.IsNullOrWhiteSpace(MarkerNoteTextBox.Text)
                ? "Marker added."
                : $"Marker added: {MarkerNoteTextBox.Text.Trim()}";
            MarkerNoteTextBox.Clear();
            MarkerNoteTextBox.Focus();
        }
    }

    private void BrowseProfileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose browser profile folder",
            InitialDirectory = Directory.Exists(BrowserProfileTextBox.Text.Trim())
                ? BrowserProfileTextBox.Text.Trim()
                : string.Empty,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true)
        {
            BrowserProfileTextBox.Text = dialog.FolderName;
        }
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose session output folder",
            InitialDirectory = OutputRootTextBox.Text,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true)
        {
            OutputRootTextBox.Text = dialog.FolderName;
        }
    }

    private void BrowseChromiumButton_Click(object sender, RoutedEventArgs e)
    {
        var initialDirectory = Path.GetDirectoryName(ChromiumPathTextBox.Text);
        var dialog = new OpenFileDialog
        {
            Title = "Choose instrumented Chromium executable",
            Filter = "Chromium executable (chrome.exe)|chrome.exe|Executable files (*.exe)|*.exe",
            CheckFileExists = true,
            Multiselect = false
        };
        if (Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }
        if (dialog.ShowDialog(this) == true)
        {
            ChromiumPathTextBox.Text = dialog.FileName;
        }
    }

    private async void OpenRecordingButton_Click(object sender, RoutedEventArgs e)
    {
        var initialDirectory = Directory.Exists(SessionFolderTextBox.Text)
            ? SessionFolderTextBox.Text
            : OutputRootTextBox.Text;
        var dialog = new OpenFolderDialog
        {
            Title = "Open recorded session",
            InitialDirectory = initialDirectory,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true)
        {
            await LoadSessionAsync(dialog.FolderName);
        }
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var path = SessionFolderTextBox.Text;
        if (Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{path}\"",
                UseShellExecute = true
            });
        }
    }

    private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isPlaying)
        {
            PausePlayback();
        }
        else
        {
            StartPlayback();
        }
    }

    private void PreviousFrameButton_Click(object sender, RoutedEventArgs e)
    {
        StepFrame(-1);
    }

    private void NextFrameButton_Click(object sender, RoutedEventArgs e)
    {
        StepFrame(1);
    }

    private void PlaybackSlider_ValueChanged(
        object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updatingSlider || _playbackArchive is null)
        {
            return;
        }

        SeekTo((long)(e.NewValue * 1_000_000_000), synchronizeAudio: _isPlaying);
    }

    private void AudioVolumeSlider_ValueChanged(
        object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized)
        {
            return;
        }

        ApplyAudioLevels();
    }

    private void TimelineFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (IsInitialized)
        {
            ApplyTimelineFilters();
        }
    }

    private void SelectAllFiltersButton_Click(object sender, RoutedEventArgs e)
    {
        SetAllTimelineFilters(true);
    }

    private void ClearAllFiltersButton_Click(object sender, RoutedEventArgs e)
    {
        SetAllTimelineFilters(false);
    }

    private void TimelineZoomSlider_ValueChanged(
        object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (IsInitialized && !_updatingTimelineControls)
        {
            ApplyTimelineZoom();
        }
    }

    private void FitTimelineButton_Click(object sender, RoutedEventArgs e)
    {
        TimelineZoomSlider.Value = 0;
        ApplyTimelineZoom();
        TimelineZoomSlider.Focus();
    }

    private void TimelinePanScrollBar_ValueChanged(
        object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (_playbackArchive is null || _updatingTimelineControls)
        {
            return;
        }

        SetTimelineViewport((long)(e.NewValue * 1_000_000_000));
    }

    private void TimelineControl_LookupFailed(object? sender, string message)
    {
        _nearestVersion++;
        PlaybackStatusTextBlock.Text = $"The timeline could not be read: {message}";
    }

    // A click in the NVDA mode or window strip moves the playhead there, so
    // the NVDA mode and NVDA window rows of the properties panel show the
    // mode, the window, and their basis.
    private void TimelineControl_PositionRequested(object? sender, long positionNanoseconds)
    {
        if (_playbackArchive is null)
        {
            return;
        }

        PausePlayback();
        SeekTo(positionNanoseconds, synchronizeAudio: false);
    }

    private void TimelineControl_SelectedEventChanged(
        object? sender,
        TimelineEventSelectedEventArgs e)
    {
        if (e.TimelineEvent is null)
        {
            EventDetailsTextBox.Text =
                "Select an event in the timeline to inspect its complete recorded values.";
            return;
        }

        PausePlayback();
        SeekTo(e.TimelineEvent.MonotonicNanoseconds, synchronizeAudio: false);
        if (!DetailsShown)
        {
            // With the details hidden, the status line names the selected
            // event, in place of the event at the playhead the seek looked
            // up; the lookup's result is discarded.
            _nearestVersion++;
            _pendingNearestPosition = null;
            PlaybackStatusTextBlock.Text =
                $"Selected {FormatTime(e.TimelineEvent.MonotonicNanoseconds)} | " +
                $"{e.TimelineEvent.Channel} | {e.TimelineEvent.EventType} | " +
                (_playbackArchive?.Describe(e.TimelineEvent) ?? e.TimelineEvent.Summary) +
                (e.AtPoint.Count > 1 ? $" | {e.AtPoint.Count - 1} more at this point" : string.Empty);
        }

        try
        {
            var archive = _playbackArchive ??
                throw new InvalidOperationException("No recording is open.");
            // Where the zoom draws several events at the clicked point, the
            // values of every one of them, in timeline order.
            if (e.AtPoint.Count > 1)
            {
                var text = new System.Text.StringBuilder();
                text.Append(System.Globalization.CultureInfo.InvariantCulture,
                    $"{e.AtPoint.Count} events at this point of the timeline, from " +
                    $"{FormatTime(e.AtPoint[0].MonotonicNanoseconds)} to {FormatTime(e.AtPoint[^1].MonotonicNanoseconds)}");
                text.Append(e.MoreAtPoint
                    ? $"; more are at this point than the {SessionTimelineControl.MostAtPoint} listed, zoom in to see them."
                    : ".");
                for (var i = 0; i < e.AtPoint.Count; i++)
                {
                    var item = e.AtPoint[i];
                    text.AppendLine().AppendLine();
                    text.Append(System.Globalization.CultureInfo.InvariantCulture,
                        $"Event {i + 1} of {e.AtPoint.Count}{(Equals(item, e.TimelineEvent) ? ", selected" : string.Empty)}: " +
                        $"{FormatTime(item.MonotonicNanoseconds)} | {item.Channel} | {archive.Describe(item)}");
                    text.AppendLine();
                    text.Append(EventValues(archive, item));
                }

                EventDetailsTextBox.Text = text.ToString();
            }
            else
            {
                EventDetailsTextBox.Text = EventValues(archive, e.TimelineEvent);
            }
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                InvalidDataException or InvalidOperationException or JsonException)
        {
            EventDetailsTextBox.Text =
                $"The complete record for event {e.TimelineEvent.EventId} " +
                $"could not be read: {exception.Message}";
        }
        EventDetailsTextBox.CaretIndex = 0;
        EventDetailsTextBox.ScrollToHome();
        AutomationProperties.SetHelpText(
            EventDetailsTextBox,
            $"Selected {e.TimelineEvent.Channel}, " +
            $"{e.TimelineEvent.EventType}, " +
            $"{FormatTime(e.TimelineEvent.MonotonicNanoseconds)}");
    }

    // An event's complete recorded values. A key record's outcome, and the
    // records it was joined with, come before the record
    // (screen-reader-activity.md, "Key disposition").
    private static string EventValues(SessionPlaybackArchive archive, SessionTimelineEvent item)
    {
        using var document = JsonDocument.Parse(archive.ReadEventJson(item));
        var json = JsonSerializer.Serialize(document.RootElement, InspectorJsonOptions);

        // An explorer record in words, before the record.
        if (document.RootElement.TryGetProperty("payload", out var explorerPayload) &&
            ExplorerTimeline.Describe(item.Channel, item.EventType, explorerPayload) is { Count: > 0 } explorer)
        {
            json = string.Join(Environment.NewLine, explorer) + Environment.NewLine + Environment.NewLine + json;
        }

        // A record of NVDA's windows: the window and its part in it come
        // before the record (screen-reader-activity.md, "2c-3, NVDA's
        // windows").
        // A window snapshot's tree as an outline, before the record
        // (screen-reader-activity.md, "2c-4, what NVDA's windows show").
        if (WindowSnapshots.IsSnapshot(item.Channel, item.EventType) &&
            document.RootElement.TryGetProperty("payload", out var snapshot))
        {
            json = WindowSnapshots.Outline(snapshot) + Environment.NewLine + Environment.NewLine + json;
        }

        if (archive.ScreenReaderWindows.Describe(item) is { Count: > 0 } window)
        {
            json = string.Join(Environment.NewLine, window) + Environment.NewLine + Environment.NewLine + json;
        }

        // A mouse hook record's outcome, before the record, as a key's
        // (screen-reader-activity.md, "The mouse hook").
        if (archive.Mouse.Of(item.EventId) is { } mouse)
        {
            // What was sent to the page after a click (accessibility-requests.md,
            // "Actions, keys, and clicks"), after the mouse outcome.
            var afterClick = archive.AccessibilityRequests.SentAfter(item.EventId) is { } sentAfterClick
                ? $"{sentAfterClick} (accessibility requests, {archive.AccessibilityRequests.Rule}){Environment.NewLine}"
                : string.Empty;
            json = $"Mouse outcome ({archive.Mouse.Rule}): {mouse.Text}{Environment.NewLine}" +
                string.Join(Environment.NewLine, mouse.Details) + Environment.NewLine + afterClick + Environment.NewLine + json;
        }

        // An accessibility request record's outcome, before the record
        // (accessibility-requests.md, "The player").
        if (archive.AccessibilityRequests.Of(item.EventId) is { } request)
        {
            json = $"Accessibility request ({archive.AccessibilityRequests.Rule}): {request.Text}{Environment.NewLine}" +
                string.Join(Environment.NewLine, request.Details) + Environment.NewLine + Environment.NewLine + json;
        }

        // What was sent to the page after a key (accessibility-requests.md,
        // "Actions, keys, and clicks"), after the key's outcome.
        var afterKey = archive.Mouse.Of(item.EventId) is null && archive.AccessibilityRequests.SentAfter(item.EventId) is { } sent
            ? $"{sent} (accessibility requests, {archive.AccessibilityRequests.Rule}){Environment.NewLine}"
            : string.Empty;
        // The reading position after a record that moved it, or the key or
        // click its request is linked with (screen-reader-activity.md, "The
        // reading position (step 4)"), first.
        var reading = archive.ReadingPosition.Of(item.EventId) is { } position
            ? position + Environment.NewLine + Environment.NewLine
            : string.Empty;
        // What NVDA had to announce there (screen-reader-activity.md, "What
        // NVDA had to announce"), after the reading position.
        if (archive.NvdaAnnouncements.OfEvent(item.EventId) is { } announced)
        {
            reading += announced + Environment.NewLine + Environment.NewLine;
        }
        return reading + (archive.KeyDispositions.Of(item.EventId) is { } outcome
            ? $"Key outcome ({archive.KeyDispositions.Rule}): {outcome.Text}{Environment.NewLine}" +
              string.Join(Environment.NewLine, outcome.Details) + Environment.NewLine +
              afterKey + Environment.NewLine + json
            : afterKey.Length > 0 ? afterKey + Environment.NewLine + json : json);
    }

    private void BrowserNavigationFilter_Click(object sender, RoutedEventArgs e) =>
        ApplyBrowserNavigationFilter();

    // Lists the navigations of the kinds selected in the filter, and shows
    // how many of each kind the recording holds. Every navigation stays in
    // the recording; the filter only chooses which are listed.
    private void ApplyBrowserNavigationFilter()
    {
        var navigations = _playbackArchive?.BrowserNavigations ?? [];
        var boxes = new (BrowserNavigationKind Kind, System.Windows.Controls.CheckBox Box)[]
        {
            (BrowserNavigationKind.Page, ShowPageNavigationsCheckBox),
            (BrowserNavigationKind.Iframe, ShowIframeNavigationsCheckBox),
            (BrowserNavigationKind.BrowserUi, ShowBrowserUiNavigationsCheckBox),
            (BrowserNavigationKind.OtherFrame, ShowOtherFrameNavigationsCheckBox)
        };
        var shown = new HashSet<BrowserNavigationKind>();
        foreach (var (kind, box) in boxes)
        {
            var count = navigations.Count(item => item.Kind == kind);
            box.Content = $"{BrowserNavigationKinds.DescribePlural(kind)} ({count:N0})";
            if (box.IsChecked == true)
            {
                shown.Add(kind);
            }
        }

        var selected = BrowserNavigationListBox.SelectedItem;
        var listed = navigations.Where(item => shown.Contains(item.Kind)).ToArray();
        _updatingBrowserNavigationSelection = true;
        BrowserNavigationListBox.ItemsSource = _playbackArchive is null ? null : listed;
        if (selected is BrowserNavigationCorrelation navigation &&
            listed.Contains(navigation))
        {
            BrowserNavigationListBox.SelectedItem = navigation;
            BrowserNavigationListBox.ScrollIntoView(navigation);
        }

        _updatingBrowserNavigationSelection = false;
        AutomationProperties.SetHelpText(
            BrowserNavigationListBox,
            $"{listed.Length:N0} of {navigations.Count:N0} navigations listed. " +
            "Select a navigation to seek to it and inspect its correlated browser evidence.");
    }

    private void BrowserNavigationListBox_SelectionChanged(
        object sender,
        System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_updatingBrowserNavigationSelection ||
            BrowserNavigationListBox.SelectedItem is not
                BrowserNavigationCorrelation navigation)
        {
            return;
        }

        PausePlayback();
        _updatingBrowserNavigationSelection = true;
        SeekTo(navigation.SeekNanoseconds, synchronizeAudio: false);
        _updatingBrowserNavigationSelection = false;
        DisplayBrowserCorrelation(navigation);
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (HandleLayoutKey(e))
        {
            e.Handled = true;
            return;
        }

        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
        {
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
            TimelineZoomSlider.IsEnabled)
        {
            if (e.Key is Key.OemPlus or Key.Add)
            {
                TimelineZoomSlider.Value = Math.Min(
                    TimelineZoomSlider.Maximum,
                    TimelineZoomSlider.Value + 1);
                e.Handled = true;
                return;
            }

            if (e.Key is Key.OemMinus or Key.Subtract)
            {
                TimelineZoomSlider.Value = Math.Max(
                    TimelineZoomSlider.Minimum,
                    TimelineZoomSlider.Value - 1);
                e.Handled = true;
                return;
            }

            if (e.Key is Key.D0 or Key.NumPad0)
            {
                TimelineZoomSlider.Value = 0;
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Space && PlayPauseButton.IsEnabled)
        {
            if (_isPlaying)
            {
                PausePlayback();
            }
            else
            {
                StartPlayback();
            }

            e.Handled = true;
        }
    }

    private async Task StopRecordingAsync()
    {
        if (_transitioning ||
            _coordinator?.State != RecordingSessionState.Recording)
        {
            return;
        }

        _transitioning = true;
        _statusTimer.Stop();
        StopButton.IsEnabled = false;
        MarkerButton.IsEnabled = false;
        StatusTextBlock.Text = "Stopping and storing the recording.";
        string? completedSession = null;
        var busy = _busy.Begin("Stopping recording and storing its events.");

        try
        {
            await CloseAndroidLivePreviewAsync();
            var status = await _coordinator.StopAsync();
            completedSession = status.SessionDirectory;
            RefreshStatus(status);
            StatusTextBlock.Text = status.State == RecordingSessionState.Completed
                ? "Recording completed and stored."
                : $"Recording stopped with errors. {status.Message}";
            if (status.Database?.Problem is { } databaseProblem)
            {
                StatusTextBlock.Text += $" Database: {databaseProblem}";
            }
            if (_talkBack?.StopReminder is { } reminder)
            {
                StatusTextBlock.Text += $" {reminder}";
            }
            _busy.AnnounceCompleted(StatusTextBlock.Text);
        }
        catch (Exception exception)
        {
            StatusTextBlock.Text = "Recording stopped with an error.";
            busy.Dispose();
            MessageBox.Show(
                this,
                exception.Message,
                "Recording error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            await DisposeCoordinatorAsync();
            busy.Dispose();
            SetConfigurationEnabled(true);
            OpenRecordingButton.IsEnabled = true;
            StartButton.IsEnabled = true;
            OpenFolderButton.IsEnabled =
                Directory.Exists(SessionFolderTextBox.Text);
            _transitioning = false;
            ApplyLayout();
            if (SidePanel.IsVisible)
            {
                StartButton.Focus();
            }
            else
            {
                SettingsToggle.Focus();
            }
        }

        if (Directory.Exists(completedSession))
        {
            await LoadSessionAsync(completedSession);
        }
    }

    // A recording is opened from the database; its frames and audio are
    // read from the session folder. A recording the database does not hold,
    // or one still being recorded, is not opened, and the reason is shown.
    // A recording stored as failed or interrupted opens with the events the
    // database holds, and its stored status is shown with it.
    private async Task LoadSessionAsync(string sessionDirectory)
    {
        PausePlayback();
        SetPlaybackEnabled(false);
        OpenRecordingButton.IsEnabled = false;
        PlaybackStatusTextBlock.Text = "Loading recording...";
        var busy = _busy.Begin("Loading recording for playback.");

        try
        {
            var opened = await OpenFromDatabaseAsync(sessionDirectory);
            var archive = opened.Archive ?? throw new InvalidDataException(
                opened.Reason ?? "The database could not open this recording.");
            var place = opened.RecordingFile is null ? "from the database" : "from its recording file";
            var source = opened.Status is null or RecordingStatus.Completed
                ? place
                : $"{place}. Stored as {opened.Status.Value.ToString().ToLowerInvariant()}";
            if (opened.FileNote is { } note)
            {
                source += $". {note.TrimEnd('.')}";
            }

            CloseAudio();
            CloseRecordingFile();
            _playbackArchive = archive;
            _recordedDocuments = opened.Documents;
            _playbackPositionNanoseconds = 0;
            _displayedFrameIndex = -1;
            ResetFrameView();
            TimelineControl.SetSession(
                _playbackArchive.Timeline,
                _playbackArchive.DurationNanoseconds);
            TimelineControl.SetUnrecordablePeriods(_playbackArchive.InputRecordability.Unrecordable);
            TimelineControl.SetScreenReaderModeSpans(_playbackArchive.ScreenReaderMode.Spans);
            TimelineControl.SetScreenReaderWindowSpans(_playbackArchive.ScreenReaderWindows.Spans);
            TimelineControl.SetReadingPositionSpans(_playbackArchive.ReadingPosition.Spans);
            TimelineControl.SetTalkBackSpeechSpans(_playbackArchive.TalkBackSpeech.Spans);
            BindReadingSteps();
            BindAnnouncements();
            BindAccessibilityTree();
            BindPhoneScreens();
            BindAnalysis();
            ApplyBrowserNavigationFilter();
            BrowserCorrelationTextBox.Text =
                _playbackArchive.BrowserNavigations.Count == 0
                    ? "This recording contains no browser navigation evidence."
                    : "Select a browser navigation, or move through playback, " +
                      "to inspect its correlated DOM and interaction evidence.";
            TimelineZoomSlider.Value = 0;
            ApplyTimelineFilters();
            ApplyTimelineZoom();
            PlaybackSlider.Maximum =
                _playbackArchive.DurationNanoseconds / 1_000_000_000d;
            ConfigureAudio(_playbackArchive);
            NameInputLanes(IsPhoneInput(_playbackArchive));
            SetPlaybackEnabled(_playbackArchive.Frames.Count > 0);
            SessionFolderTextBox.Text = _playbackArchive.SessionDirectory;
            OpenFolderButton.IsEnabled = true;
            VideoPlaceholderTextBlock.Visibility =
                _playbackArchive.Frames.Count == 0
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            VideoPlaceholderTextBlock.Text = _playbackArchive.Frames.Count == 0
                ? "This recording contains no desktop or phone frames."
                : string.Empty;
            AutomationProperties.SetName(
                VideoImage,
                _playbackArchive.FrameSource == SessionFrameSource.Phone
                    ? "Recorded phone screen frame"
                    : "Recorded desktop video frame");
            SeekTo(0, synchronizeAudio: false);
            PlaybackStatusTextBlock.Text =
                $"{_playbackArchive.Manifest.SessionId} | " +
                $"{_playbackArchive.Frames.Count:N0} frames | " +
                $"{_playbackArchive.Timeline.Count:N0} events | " +
                $"{_playbackArchive.AudioTracks.Count} audio tracks | " +
                $"Read {source}";
            _nearestVersion++;
            ApplyLayout();
            busy.Dispose();
            _busy.AnnounceCompleted(
                $"Recording loaded {source}. " +
                $"{_playbackArchive.Frames.Count:N0} frames, " +
                $"{_playbackArchive.Timeline.Count:N0} events.");
            PlayPauseButton.Focus();
        }
        catch (Exception exception)
        {
            CloseRecordingFile();
            _playbackArchive = null;
            ApplyBrowserNavigationFilter();
            BrowserCorrelationTextBox.Text =
                "The recording could not be opened.";
            VideoImage.Source = null;
            _frameSource = null;
            VideoPlaceholderTextBlock.Text = "The recording could not be opened.";
            VideoPlaceholderTextBlock.Visibility = Visibility.Visible;
            PlaybackStatusTextBlock.Text = "Recording load failed.";
            ResetFrameView();
            ApplyLayout();
            DisplayPropertiesAt(0);
            BindReadingSteps();
            BindAnnouncements();
            BindAccessibilityTree();
            BindPhoneScreens();
            BindAnalysis();
            busy.Dispose();
            MessageBox.Show(
                this,
                exception.Message,
                "Could not open recording",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            busy.Dispose();
            OpenRecordingButton.IsEnabled =
                _coordinator?.State != RecordingSessionState.Recording;
        }
    }

    // A recording read from its recording file keeps the file open until
    // another recording is opened.
    private void CloseRecordingFile()
    {
        _recordedDocuments = null;
        (_playbackArchive?.Timeline as IDisposable)?.Dispose();
    }

    private async Task<DatabasePlaybackResult> OpenFromDatabaseAsync(
        string sessionDirectory)
    {
        if (_database is null)
        {
            return new DatabasePlaybackResult(
                null,
                null,
                DatabaseUnavailableText);
        }

        try
        {
            return await _database.OpenRecordingAsync(sessionDirectory);
        }
        catch (Exception exception) when (
            exception is NpgsqlException or InvalidOperationException or
                InvalidDataException or IOException or JsonException or
                ObjectDisposedException)
        {
            return new DatabasePlaybackResult(
                null,
                null,
                $"The database could not be read: {exception.Message}");
        }
    }

    private void StartPlayback()
    {
        if (_playbackArchive is null ||
            _playbackArchive.Frames.Count == 0)
        {
            return;
        }

        if (_playbackPositionNanoseconds >= _playbackArchive.DurationNanoseconds)
        {
            SeekTo(0, synchronizeAudio: false);
        }

        _playbackAnchorNanoseconds = _playbackPositionNanoseconds;
        _playbackStopwatch.Restart();
        _isPlaying = true;
        PlayPauseButton.Content = "_Pause";
        SynchronizeAudio(_playbackPositionNanoseconds, play: true);
        _playbackTimer.Start();
    }

    private void PausePlayback()
    {
        if (_isPlaying && _playbackArchive is not null)
        {
            var elapsedNanoseconds = checked(_playbackStopwatch.Elapsed.Ticks * 100);
            var position = Math.Min(
                _playbackAnchorNanoseconds + elapsedNanoseconds,
                _playbackArchive.DurationNanoseconds);
            _isPlaying = false;
            SetPlaybackPosition(position);
        }

        _playbackTimer.Stop();
        _playbackStopwatch.Stop();
        _isPlaying = false;
        PlayPauseButton.Content = "_Play";
        _audioPlayer?.Pause();
    }

    private void AdvancePlayback()
    {
        if (!_isPlaying || _playbackArchive is null)
        {
            return;
        }

        var elapsedNanoseconds = checked(_playbackStopwatch.Elapsed.Ticks * 100);
        var position = _playbackAnchorNanoseconds + elapsedNanoseconds;
        if (position >= _playbackArchive.DurationNanoseconds)
        {
            SeekTo(_playbackArchive.DurationNanoseconds, synchronizeAudio: false);
            PausePlayback();
            PlaybackStatusTextBlock.Text = "Playback completed.";
            return;
        }

        SetPlaybackPosition(position);
        StartDueAudio(position);
    }

    private void SeekTo(long positionNanoseconds, bool synchronizeAudio)
    {
        if (_playbackArchive is null)
        {
            return;
        }

        var position = Math.Clamp(
            positionNanoseconds,
            0,
            _playbackArchive.DurationNanoseconds);
        _playbackPositionNanoseconds = position;
        if (_isPlaying)
        {
            _playbackAnchorNanoseconds = position;
            _playbackStopwatch.Restart();
        }

        SetPlaybackPosition(position);
        if (synchronizeAudio)
        {
            SynchronizeAudio(position, play: true);
        }
        else if (!_isPlaying)
        {
            SynchronizeAudio(position, play: false);
        }
    }

    private void SetPlaybackPosition(long positionNanoseconds)
    {
        if (_playbackArchive is null)
        {
            return;
        }

        _playbackPositionNanoseconds = positionNanoseconds;
        _updatingSlider = true;
        PlaybackSlider.Value = positionNanoseconds / 1_000_000_000d;
        _updatingSlider = false;
        TimelineControl.PositionNanoseconds = positionNanoseconds;
        EnsurePlayheadVisible(positionNanoseconds);
        PlaybackTimeTextBlock.Text =
            $"{FormatTime(positionNanoseconds)} / " +
            $"{FormatTime(_playbackArchive.DurationNanoseconds)}";
        AutomationProperties.SetHelpText(
            PlaybackSlider,
            $"{FormatTime(positionNanoseconds)} of " +
            $"{FormatTime(_playbackArchive.DurationNanoseconds)}");
        DisplayFrameAt(positionNanoseconds);
        DisplayPropertiesAt(positionNanoseconds);
        DisplayReadingStepAt(positionNanoseconds);
        DisplayAnnouncementAt(positionNanoseconds);
        DisplayAccessibilityTreeAt(positionNanoseconds);
        DisplayPhoneVisitAt(positionNanoseconds);
        DisplayNearestEvent(positionNanoseconds);
        DisplayBrowserCorrelationAt(positionNanoseconds);
    }

    private void DisplayBrowserCorrelationAt(long positionNanoseconds)
    {
        if (_updatingBrowserNavigationSelection ||
            _playbackArchive is null ||
            _playbackArchive.BrowserNavigations.Count == 0)
        {
            return;
        }

        // A navigation of the top-level page is shown from its first frame
        // until the next one's first frame, so the correlation describes the
        // page the frame shows. Iframe navigations are also in the primary
        // page, so the frame type, not primaryPage, selects them.
        var navigation = _playbackArchive.BrowserNavigations
            .Where(item =>
                item.IsPageNavigation &&
                item.SeekNanoseconds <= positionNanoseconds)
            .OrderBy(item => item.SeekNanoseconds)
            .ThenBy(item => item.StartNanoseconds)
            .LastOrDefault() ??
            _playbackArchive.BrowserNavigations
                .LastOrDefault(item =>
                    item.StartNanoseconds <= positionNanoseconds &&
                    positionNanoseconds < item.EndNanoseconds);
        if (navigation is null)
        {
            return;
        }

        _updatingBrowserNavigationSelection = true;
        BrowserNavigationListBox.SelectedItem = navigation;
        BrowserNavigationListBox.ScrollIntoView(navigation);
        _updatingBrowserNavigationSelection = false;
        DisplayBrowserCorrelation(navigation);
    }

    private void DisplayBrowserCorrelation(
        BrowserNavigationCorrelation navigation)
    {
        var completion = navigation.CompletedNanoseconds is null
            ? "No matching navigation completion was recorded."
            : navigation.Committed == true
                ? $"Completed as {navigation.Outcome ?? "committed"}."
                : $"Completed as {navigation.Outcome ?? "not committed"}.";
        var truncation = navigation.TruncatedCheckpointCount == 0
            ? "No correlated checkpoint was marked truncated."
            : $"{navigation.TruncatedCheckpointCount:N0} of " +
              $"{navigation.CheckpointCount:N0} correlated checkpoints " +
              "were marked truncated.";
        var accessibilityTruncation =
            navigation.TruncatedAccessibilityCheckpointCount == 0
                ? "No correlated accessibility checkpoint was marked truncated."
                : $"{navigation.TruncatedAccessibilityCheckpointCount:N0} of " +
                  $"{navigation.AccessibilityCheckpointCount:N0} correlated " +
                  "accessibility checkpoints were marked truncated.";
        BrowserCorrelationTextBox.Text =
            $"{navigation.Url}{Environment.NewLine}" +
            $"{completion} Correlation basis: {navigation.CorrelationBasis}." +
            $"{Environment.NewLine}{DescribeFirstFrame(navigation)}" +
            $"{Environment.NewLine}" +
            $"Renderer: {navigation.RendererProcessId?.ToString() ?? "not recorded"}; " +
            $"DOM checkpoints: {navigation.CheckpointCount:N0}; " +
            $"DOM nodes: {navigation.DomNodeCount:N0}; " +
            $"accessibility checkpoints: {navigation.AccessibilityCheckpointCount:N0}; " +
            $"accessibility nodes: {navigation.AccessibilityNodeCount:N0}; " +
            $"dispatches: {navigation.DispatchCount:N0}; " +
            $"listener invocations: {navigation.ListenerInvocationCount:N0}; " +
            $"related records: {navigation.RelatedEventCount:N0}." +
            $"{Environment.NewLine}{truncation} {accessibilityTruncation}";
        BrowserCorrelationTextBox.CaretIndex = 0;
        BrowserCorrelationTextBox.ScrollToHome();
        AutomationProperties.SetHelpText(
            BrowserCorrelationTextBox,
            $"Navigation at {FormatTime(navigation.StartNanoseconds)}. " +
            DescribeFirstFrame(navigation) + " " +
            $"{navigation.CheckpointCount:N0} DOM checkpoints, " +
            $"{navigation.AccessibilityCheckpointCount:N0} accessibility checkpoints, " +
            $"{navigation.DispatchCount:N0} dispatches, and " +
            $"{navigation.ListenerInvocationCount:N0} listener invocations. " +
            truncation + " " + accessibilityTruncation);
    }

    private static string DescribeFirstFrame(BrowserNavigationCorrelation navigation) =>
        navigation.FirstFrameBasis switch
        {
            BrowserNavigationFrameBasis.PresentationFeedback =>
                $"First frame: {FormatTime(navigation.SeekNanoseconds)}, the first captured frame " +
                "composed after Chromium presented the page's first rendering update.",
            BrowserNavigationFrameBasis.NavigationCompletion =>
                $"First frame: {FormatTime(navigation.SeekNanoseconds)}, the first captured frame " +
                "composed after the navigation completed. No rendering update of its document was " +
                (navigation.Kind == BrowserNavigationKind.Page
                    ? "recorded as presented, so this frame can still show the previous page."
                    : "recorded as presented. A frame of this kind is often not drawn, for " +
                      "example when it is hidden or off screen."),
            _ => "No captured frame was matched to this navigation; playback goes to its start."
        };

    private void DisplayFrameAt(long positionNanoseconds)
    {
        if (_playbackArchive is null || _playbackArchive.Frames.Count == 0)
        {
            return;
        }

        var index = FindFrameAtOrBefore(
            _playbackArchive.Frames,
            positionNanoseconds);
        if (index != _displayedFrameIndex || _redrawFrame)
        {
            ShowFrame(index);
        }

        // Fingers move between the phone's frames, which arrive only when
        // its screen changes, so they are drawn at every position.
        DisplayTouchesAt(positionNanoseconds);
    }

    private void ShowFrame(int index)
    {
        _redrawFrame = false;
        _displayedFrameIndex = index;
        if (index < 0 || _playbackArchive is null)
        {
            _frameSource = null;
            _frameHelpText = string.Empty;
            VideoImage.Source = null;
            return;
        }

        var frame = _playbackArchive.Frames[index];
        using var stream = new FileStream(
            frame.AbsolutePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        _frameSource = FrameImage(frame, bitmap, out var view);
        VideoImage.Source = _frameSource;
        _frameHelpText =
            $"{(_playbackArchive.FrameSource == SessionFrameSource.Phone ? "Phone" : "Desktop")} frame " +
            $"{index + 1} of {_playbackArchive.Frames.Count}, " +
            $"{FormatTime(frame.MonotonicNanoseconds)}{view}";
        SetVideoHelpText(string.Empty);
    }

    private async void DisplayNearestEvent(long positionNanoseconds)
    {
        if (_playbackArchive is null || _visibleTimelineEventCount == 0)
        {
            _nearestVersion++;
            PlaybackStatusTextBlock.Text = "No events match the current filters.";
            return;
        }

        _pendingNearestPosition = positionNanoseconds;
        if (_nearestLookupRunning)
        {
            return;
        }

        _nearestLookupRunning = true;
        try
        {
            while (_pendingNearestPosition is { } position && _playbackArchive is { } archive)
            {
                _pendingNearestPosition = null;
                var version = _nearestVersion;
                var item = await archive.Timeline
                    .AtOrBeforeAsync(position, _visibleTimelineChannels)
                    .ConfigureAwait(true);
                if (version != _nearestVersion || !ReferenceEquals(archive, _playbackArchive))
                {
                    continue;
                }

                PlaybackStatusTextBlock.Text = item is null
                    ? "No matching event before this position."
                    : $"{FormatTime(item.MonotonicNanoseconds)} | " +
                      $"{item.Channel} | {archive.Describe(item)}";
            }
        }
        catch (Exception exception) when (
            exception is NpgsqlException or InvalidOperationException or
                InvalidDataException or ObjectDisposedException or IOException)
        {
            _pendingNearestPosition = null;
            PlaybackStatusTextBlock.Text =
                $"The timeline could not be read: {exception.Message}";
        }
        finally
        {
            _nearestLookupRunning = false;
        }
    }

    private void StepFrame(int direction)
    {
        if (_playbackArchive is null || _playbackArchive.Frames.Count == 0)
        {
            return;
        }

        PausePlayback();
        var current = FindFrameAtOrBefore(
            _playbackArchive.Frames,
            _playbackPositionNanoseconds);
        var target = direction < 0
            ? Math.Max(0, current - 1)
            : Math.Min(_playbackArchive.Frames.Count - 1, current + 1);
        SeekTo(
            _playbackArchive.Frames[target].MonotonicNanoseconds,
            synchronizeAudio: false);
    }

    private void ConfigureAudio(SessionPlaybackArchive archive)
    {
        _audioPlayer = new SessionAudioPlayer(archive.AudioTracks);
        NameSystemSound(IsPhoneSound(archive));
        ApplyAudioLevels();
    }

    // A recording of a phone has the phone's sound where a recording of the
    // desktop has the system sound (Android slice 4b): its lane, filter and
    // slider are the system sound's, named "Phone sound".
    private static bool IsPhoneSound(SessionPlaybackArchive archive) =>
        !archive.AudioTracks.Any(track => track.Stream == "system") &&
        (archive.FrameSource == SessionFrameSource.Phone ||
         archive.AudioTracks.Any(track => track.Stream == Recorder.Contracts.AndroidSoundRecords.StreamName));

    private void NameSystemSound(bool phone)
    {
        _systemSoundName = phone ? "Phone sound" : "System audio";
        SystemAudioVolumeLabel.Content = phone ? "P_hone sound:" : "S_ystem audio:";
        AutomationProperties.SetName(SystemAudioVolumeSlider, $"{_systemSoundName} playback gain");
        FilterSystemAudioCheckBox.Content = phone ? "Phone sound" : "System _audio";
        ShowTimelineLegend();
    }

    // A recording of a phone has the phone's hardware keys and touches
    // where a recording of the desktop has the keyboard and the mouse
    // (Android slice 5b): their lanes and filters are the keyboard's and
    // the mouse's, named "Phone keys" and "Touches".
    private static bool IsPhoneInput(SessionPlaybackArchive archive) =>
        archive.FrameSource == SessionFrameSource.Phone ||
        archive.PhoneTouches.Recorded ||
        archive.Timeline.ChannelCounts.ContainsKey(Recorder.Contracts.AndroidTouchRecords.KeyChannel) ||
        archive.TalkBackSpeech.Recorded ||
        archive.PhoneAccessibility.TreesRecorded ||
        archive.PhoneAccessibility.FocusRecorded ||
        archive.PhoneSettings.Recorded;

    private void NameInputLanes(bool phone)
    {
        _keysName = phone ? "Phone keys" : "Keyboard";
        _pointerName = phone ? "Touches" : "Mouse";
        FilterKeyboardCheckBox.Content = phone ? "Phone _keys" : "_Keyboard";
        FilterMouseCheckBox.Content = phone ? "Touches" : "_Mouse";
        // What TalkBack said takes the screen reader's filter (Android
        // slice 6, step 6b).
        FilterAssistiveTechnologyCheckBox.Content = phone ? "TalkBack said" : "Screen reader";
        // The phone's accessibility events take UI Automation's filter
        // (Android slice 7, step 7c).
        _automationName = phone ? "Accessibility" : "UIA";
        FilterAutomationCheckBox.Content = phone ? "Accessibility _events" : "_UI Automation";
        // The phone's settings take the Windows settings filter (Android
        // slice 8, step 8a).
        FilterPreferencesCheckBox.Content = phone ? "Phone settings" : "Windows settings";
        ShowTimelineLegend();
    }

    private void ShowTimelineLegend() =>
        TimelineLegendTextBlock.Text = $"{_keysName} | {_pointerName} | {_automationName} | Window | Frames | Mic | {_systemSoundName}";

    private void ApplyAudioLevels()
    {
        var microphoneGain = MicrophoneVolumeSlider.Value;
        var systemGain = SystemAudioVolumeSlider.Value;
        var screenReaderGain = ScreenReaderVolumeSlider.Value;
        _audioPlayer?.SetGains(microphoneGain, systemGain, screenReaderGain);
        MicrophoneVolumeTextBlock.Text = FormatGain(microphoneGain);
        SystemAudioVolumeTextBlock.Text = FormatGain(systemGain);
        ScreenReaderVolumeTextBlock.Text = FormatGain(screenReaderGain);
        AutomationProperties.SetHelpText(
            MicrophoneVolumeSlider,
            $"Microphone playback gain {FormatGain(microphoneGain)}");
        AutomationProperties.SetHelpText(
            SystemAudioVolumeSlider,
            $"{_systemSoundName} playback gain {FormatGain(systemGain)}");
        AutomationProperties.SetHelpText(
            ScreenReaderVolumeSlider,
            $"Screen reader playback gain {FormatGain(screenReaderGain)}");
    }

    private void SynchronizeAudio(long positionNanoseconds, bool play)
    {
        _audioPlayer?.Seek(positionNanoseconds, play);
    }

    private void StartDueAudio(long positionNanoseconds)
    {
        _audioPlayer?.StartDueTracks(positionNanoseconds);
    }

    private void CloseAudio()
    {
        _audioPlayer?.Dispose();
        _audioPlayer = null;
    }

    private void SetPlaybackEnabled(bool enabled)
    {
        PlayPauseButton.IsEnabled = enabled;
        PreviousFrameButton.IsEnabled = enabled;
        NextFrameButton.IsEnabled = enabled;
        PlaybackSlider.IsEnabled = enabled;
        InspectPageButton.IsEnabled = enabled && _recordedDocuments is not null;
        SaveMp4Button.IsEnabled = enabled;
        var timelineEnabled = _playbackArchive is not null &&
            _playbackArchive.DurationNanoseconds > 0;
        TimelineZoomSlider.IsEnabled = timelineEnabled;
        FitTimelineButton.IsEnabled = timelineEnabled;
        TimelinePanScrollBar.IsEnabled = timelineEnabled &&
            TimelineZoomSlider.Value > 0;
    }

    private void ApplyTimelineFilters()
    {
        if (_playbackArchive is null)
        {
            _visibleTimelineChannels = new HashSet<string>(StringComparer.Ordinal);
            _visibleTimelineEventCount = 0;
            FilterSummaryTextBlock.Text = "No recording loaded.";
            return;
        }

        var visibleChannels = new HashSet<string>(StringComparer.Ordinal);
        AddVisibleChannel(FilterKeyboardCheckBox, "input.keyboard", visibleChannels);
        AddVisibleChannel(FilterKeyboardCheckBox, "input.keyboard-hook", visibleChannels);
        AddVisibleChannel(FilterMouseCheckBox, "input.mouse", visibleChannels);
        AddVisibleChannel(FilterMouseCheckBox, "input.mouse-hook", visibleChannels);
        // A phone's hardware keys and touches take the keyboard's and the
        // mouse's places and filters (Android slice 5b).
        AddVisibleChannel(
            FilterKeyboardCheckBox,
            Recorder.Contracts.AndroidTouchRecords.KeyChannel,
            visibleChannels);
        AddVisibleChannel(
            FilterMouseCheckBox,
            Recorder.Contracts.AndroidTouchRecords.TouchChannel,
            visibleChannels);
        AddVisibleChannel(
            FilterAutomationCheckBox,
            "accessibility.uia.events",
            visibleChannels);
        // The phone's accessibility events and tree snapshots take UI
        // Automation's place and filter, named "Accessibility events"
        // (Android slice 7, step 7c).
        AddVisibleChannel(
            FilterAutomationCheckBox,
            Recorder.Contracts.AndroidAccessibilityRecords.EventsChannel,
            visibleChannels);
        AddVisibleChannel(
            FilterAutomationCheckBox,
            Recorder.Contracts.AndroidAccessibilityRecords.TreeChannel,
            visibleChannels);
        AddVisibleChannel(FilterWindowCheckBox, "window.foreground", visibleChannels);
        AddVisibleChannel(FilterPreferencesCheckBox, "system.preferences", visibleChannels);
        AddVisibleChannel(FilterPreferencesCheckBox, Recorder.Contracts.AndroidSettingsRecords.Channel, visibleChannels);
        AddVisibleChannel(FilterPreferencesCheckBox, Recorder.Contracts.AndroidDeviceRecords.Channel, visibleChannels);
        AddVisibleChannel(FilterMagnifierCheckBox, "graphics.magnifier", visibleChannels);
        AddVisibleChannel(FilterBrowserSettingsCheckBox, "browser.preferences", visibleChannels);
        AddVisibleChannel(FilterAssistiveTechnologyCheckBox, "system.assistive-technology", visibleChannels);
        // What TalkBack said takes the screen reader's place and filter,
        // named "TalkBack said" (Android slice 6, step 6b).
        AddVisibleChannel(
            FilterAssistiveTechnologyCheckBox,
            Recorder.Contracts.AndroidTalkBackRecords.SpeechChannel,
            visibleChannels);
        AddVisibleChannel(
            FilterFramesCheckBox,
            "graphics.desktop.frames",
            visibleChannels);
        AddVisibleChannel(
            FilterFramesCheckBox,
            Recorder.Contracts.AndroidFrameRecords.FramesChannel,
            visibleChannels);
        // The phone's screenshots go with its frames (android-checks.md, step 4a).
        AddVisibleChannel(
            FilterFramesCheckBox,
            Recorder.Contracts.AndroidScreenshotRecords.Channel,
            visibleChannels);
        AddVisibleChannel(FilterMicrophoneCheckBox, "audio.microphone", visibleChannels);
        AddVisibleChannel(FilterSystemAudioCheckBox, "audio.system", visibleChannels);
        // A phone's sound takes the system sound's place and filter.
        AddVisibleChannel(
            FilterSystemAudioCheckBox,
            Recorder.Contracts.AndroidSoundRecords.Channel,
            visibleChannels);
        AddVisibleChannel(FilterScreenReaderAudioCheckBox, "audio.screen-reader", visibleChannels);
        AddVisibleChannel(
            FilterMarkersCheckBox,
            "session.annotations",
            visibleChannels);
        // The explorer's records have a lane and filter of their own, apart
        // from the tester's markers.
        AddVisibleChannel(
            FilterExplorerCheckBox,
            Recorder.Contracts.AndroidExplorerRecords.Channel,
            visibleChannels);
        if (FilterBrowserCheckBox.IsChecked == true)
        {
            foreach (var channel in BrowserChannels)
            {
                visibleChannels.Add(channel);
            }
        }
        var showOther = FilterOtherCheckBox.IsChecked == true;

        var timeline = _playbackArchive.Timeline;
        _visibleTimelineChannels = timeline.ChannelCounts.Keys
            .Where(channel =>
                visibleChannels.Contains(channel) ||
                (showOther && !FilteredChannels.Contains(channel)))
            .ToHashSet(StringComparer.Ordinal);
        _visibleTimelineEventCount = _visibleTimelineChannels.Sum(
            channel => timeline.ChannelCounts[channel]);
        _nearestVersion++;
        TimelineControl.SetVisibleChannels(_visibleTimelineChannels);
        FilterSummaryTextBlock.Text =
            $"{_visibleTimelineEventCount:N0} of " +
            $"{timeline.Count:N0} events shown" + ExplorerFilterNote(timeline);
        DisplayNearestEvent(_playbackPositionNanoseconds);
    }

    // A recording of a phone made before the explorer had its own lane
    // holds the explorer's notes as markers, which stay there.
    private static string ExplorerFilterNote(ISessionTimeline timeline) =>
        !timeline.ChannelCounts.ContainsKey(Recorder.Contracts.AndroidExplorerRecords.Channel) &&
        timeline.ChannelCounts.ContainsKey(Recorder.Contracts.AndroidAccessibilityRecords.TreeChannel) &&
        timeline.ChannelCounts.ContainsKey("session.annotations")
            ? ". This recording has no Explorer lane: it was made before the explorer had one, so any notes the explorer wrote are under Markers."
            : string.Empty;

    private static void AddVisibleChannel(
        System.Windows.Controls.CheckBox checkBox,
        string channel,
        ISet<string> channels)
    {
        if (checkBox.IsChecked == true)
        {
            channels.Add(channel);
        }
    }

    private void SetAllTimelineFilters(bool selected)
    {
        FilterKeyboardCheckBox.IsChecked = selected;
        FilterMouseCheckBox.IsChecked = selected;
        FilterAutomationCheckBox.IsChecked = selected;
        FilterWindowCheckBox.IsChecked = selected;
        FilterPreferencesCheckBox.IsChecked = selected;
        FilterMagnifierCheckBox.IsChecked = selected;
        FilterBrowserSettingsCheckBox.IsChecked = selected;
        FilterAssistiveTechnologyCheckBox.IsChecked = selected;
        FilterFramesCheckBox.IsChecked = selected;
        FilterMicrophoneCheckBox.IsChecked = selected;
        FilterSystemAudioCheckBox.IsChecked = selected;
        FilterMarkersCheckBox.IsChecked = selected;
        FilterExplorerCheckBox.IsChecked = selected;
        FilterBrowserCheckBox.IsChecked = selected;
        FilterOtherCheckBox.IsChecked = selected;
        ApplyTimelineFilters();
    }

    private void ApplyTimelineZoom()
    {
        if (_playbackArchive is null ||
            _playbackArchive.DurationNanoseconds <= 0)
        {
            return;
        }

        // The slider gives the zoom as a power of two, from 1 to 4,096
        // times: at the greatest, about 32 to 64 of the occupancy buckets
        // are visible, however long the recording (session-database.md).
        var zoom = Math.Pow(2, Math.Max(0, TimelineZoomSlider.Value));
        var duration = Math.Max(
            1,
            (long)(_playbackArchive.DurationNanoseconds / zoom));
        _timelineViewportDurationNanoseconds = duration;
        TimelineZoomTextBlock.Text = $"{zoom:0}×";
        AutomationProperties.SetHelpText(
            TimelineZoomSlider,
            $"{zoom:0} times zoom, visible duration {FormatTime(duration)}");

        var centeredStart = _playbackPositionNanoseconds - duration / 2;
        SetTimelineViewport(centeredStart);
        TimelinePanScrollBar.IsEnabled = zoom > 1;
    }

    private void SetTimelineViewport(long startNanoseconds)
    {
        if (_playbackArchive is null)
        {
            return;
        }

        var maximumStart = Math.Max(
            0,
            _playbackArchive.DurationNanoseconds -
            _timelineViewportDurationNanoseconds);
        _timelineViewportStartNanoseconds = Math.Clamp(
            startNanoseconds,
            0,
            maximumStart);
        TimelineControl.SetViewport(
            _timelineViewportStartNanoseconds,
            _timelineViewportDurationNanoseconds);

        _updatingTimelineControls = true;
        TimelinePanScrollBar.Maximum = maximumStart / 1_000_000_000d;
        TimelinePanScrollBar.ViewportSize =
            _timelineViewportDurationNanoseconds / 1_000_000_000d;
        TimelinePanScrollBar.LargeChange =
            Math.Max(0.001, TimelinePanScrollBar.ViewportSize * 0.9);
        TimelinePanScrollBar.SmallChange =
            Math.Max(0.0001, TimelinePanScrollBar.ViewportSize * 0.1);
        TimelinePanScrollBar.Value =
            _timelineViewportStartNanoseconds / 1_000_000_000d;
        _updatingTimelineControls = false;
        AutomationProperties.SetHelpText(
            TimelinePanScrollBar,
            $"Visible range starts at {FormatTime(_timelineViewportStartNanoseconds)}");
    }

    private void EnsurePlayheadVisible(long positionNanoseconds)
    {
        if (_timelineViewportDurationNanoseconds <= 0)
        {
            return;
        }

        var viewportEnd = _timelineViewportStartNanoseconds +
            _timelineViewportDurationNanoseconds;
        if (positionNanoseconds < _timelineViewportStartNanoseconds)
        {
            SetTimelineViewport(
                positionNanoseconds - _timelineViewportDurationNanoseconds / 10);
        }
        else if (positionNanoseconds > viewportEnd)
        {
            SetTimelineViewport(
                positionNanoseconds -
                _timelineViewportDurationNanoseconds * 9 / 10);
        }
    }

    private void RefreshStatus()
    {
        if (_coordinator is not null)
        {
            RefreshStatus(_coordinator.GetStatus());
        }
    }

    private void RefreshStatus(RecordingSessionStatus status)
    {
        if (status.State == RecordingSessionState.Recording)
        {
            StatusTextBlock.Text = status.DroppedEvents == 0
                ? "Recording."
                : $"Recording with {status.DroppedEvents:N0} dropped events.";
        }

        DurationTextBlock.Text =
            $"Duration: {status.Elapsed:hh\\:mm\\:ss}";
        EvidenceTextBlock.Text =
            $"Events: {status.AcceptedEvents:N0} accepted, " +
            $"{status.DroppedEvents:N0} dropped" +
            DatabaseEvidenceText(status.Database);
        var collectorLines = status.Collectors.Select(collector =>
            (collector.HealthReason is null
                ? $"{collector.CollectorType}: {collector.Lifecycle}, {collector.Health}" +
                    (collector.Summary is null ? "" : ".")
                : $"{collector.CollectorType}: {collector.Lifecycle}, " +
                    $"{collector.Health}. {collector.HealthReason}") +
            (collector.Summary is { } summary && summary != collector.HealthReason ? $" {summary}" : ""))
            .ToArray();
        // The text is refreshed four times a second while recording; it is
        // left as it is while some of it is being selected or is selected,
        // so a selection is not lost as it is made.
        var text = string.Join(Environment.NewLine, collectorLines);
        var selecting = CollectorStatusText.IsMouseCaptured ||
            (CollectorStatusText.IsKeyboardFocused && CollectorStatusText.SelectionLength > 0);
        if (!selecting && CollectorStatusText.Text != text)
        {
            CollectorStatusText.Text = text;
        }

        // A collector that stops supplying evidence while recording is spoken
        // once, because the recording continues and nothing else would tell a
        // screen-reader user that part of the evidence has ended.
        if (status.State == RecordingSessionState.Recording)
        {
            foreach (var collector in status.Collectors)
            {
                if (collector.HealthReason is { } reason &&
                    _announcedHealthReasons.Add(
                        $"{collector.CollectorType}\n{reason}"))
                {
                    _busy.AnnounceAlert(reason);
                }
            }

            // Spoken once per recording, for the same reason.
            if (status.Database?.Unavailable == true &&
                _announcedHealthReasons.Add("database\nunavailable"))
            {
                _busy.AnnounceAlert(
                    "The database is not accepting writes. Its events are being held " +
                    "until it does.");
            }
        }
    }

    private string DatabaseEvidenceText(RecordingDatabaseStatus? database)
    {
        if (database is null)
        {
            return _databaseStartError is null ? string.Empty : ". Database: not running";
        }

        var text = $". Database: {database.Written:N0} written";
        if (database.Rejected > 0)
        {
            text += $", {database.Rejected:N0} rejected";
        }

        if (database.Dropped > 0)
        {
            text += $", {database.Dropped:N0} dropped";
        }

        if (database.Unwritten > 0)
        {
            text += $", {database.Unwritten:N0} not written";
        }

        return database.Unavailable ? text + ", not accepting writes" : text;
    }

    private void SetConfigurationEnabled(bool enabled)
    {
        InputCheckBox.IsEnabled = enabled;
        AutomationCheckBox.IsEnabled = enabled;
        WindowCheckBox.IsEnabled = enabled;
        FramesCheckBox.IsEnabled = enabled;
        MicrophoneCheckBox.IsEnabled = enabled;
        SystemAudioCheckBox.IsEnabled = enabled;
        BrowserEvidenceCheckBox.IsEnabled = enabled;
        BrowserCaptureGroupBox.IsEnabled = enabled;
        DesktopTargetRadioButton.IsEnabled = enabled;
        AndroidTargetRadioButton.IsEnabled = enabled;
        // Installing the companion app during a recording would end its
        // connection, so the button waits for the recording to end.
        CompanionButton.IsEnabled = enabled && !_companionSetupRunning;
        OutputRootTextBox.IsEnabled = enabled;
        BrowseButton.IsEnabled = enabled;
        // The project is chosen before a recording starts.
        ProjectComboBox.IsEnabled = enabled && _database is not null;
        NewProjectButton.IsEnabled = enabled && _database is not null;
    }

    private bool AnyChannelSelected() =>
        InputCheckBox.IsChecked == true ||
        AutomationCheckBox.IsChecked == true ||
        WindowCheckBox.IsChecked == true ||
        FramesCheckBox.IsChecked == true ||
        MicrophoneCheckBox.IsChecked == true ||
        SystemAudioCheckBox.IsChecked == true ||
        BrowserEvidenceCheckBox.IsChecked == true;

    private bool TryValidateBrowserCapture(
        out string? chromiumPath,
        out string? browserStartUrl,
        out string? browserProfileDirectory,
        out int fullWalkInterval)
    {
        chromiumPath = null;
        browserStartUrl = null;
        browserProfileDirectory = null;
        fullWalkInterval = 0;
        if (BrowserEvidenceCheckBox.IsChecked != true)
        {
            return true;
        }

        if (FullWalkCheckBox.IsChecked == true)
        {
            if (!int.TryParse(
                    FullWalkIntervalTextBox.Text.Trim(),
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.CurrentCulture,
                    out fullWalkInterval) ||
                fullWalkInterval < 1)
            {
                fullWalkInterval = 0;
                ShowBrowserValidationError(
                    "Enter a whole number from 1 for how often each page is walked in full.",
                    FullWalkIntervalTextBox);
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(ChromiumPathTextBox.Text))
        {
            ShowBrowserValidationError(
                "Choose the instrumented Chromium executable.",
                ChromiumPathTextBox);
            return false;
        }

        try
        {
            chromiumPath = Path.GetFullPath(ChromiumPathTextBox.Text.Trim());
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            ShowBrowserValidationError(
                "Enter a valid path to the instrumented Chromium executable.",
                ChromiumPathTextBox);
            return false;
        }
        if (!File.Exists(chromiumPath))
        {
            ShowBrowserValidationError(
                "The selected instrumented Chromium executable does not exist.",
                ChromiumPathTextBox);
            return false;
        }

        // An empty profile folder is a new profile for the recording. A
        // folder given must exist, as it is a profile prepared beforehand.
        var profileText = BrowserProfileTextBox.Text.Trim();
        if (profileText.Length > 0)
        {
            try
            {
                browserProfileDirectory = Path.GetFullPath(profileText);
            }
            catch (Exception exception) when (
                exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                ShowBrowserValidationError(
                    "Enter a valid browser profile folder, or leave it empty for a new profile.",
                    BrowserProfileTextBox);
                return false;
            }

            if (!Directory.Exists(browserProfileDirectory))
            {
                ShowBrowserValidationError(
                    "The browser profile folder does not exist. Choose a prepared profile folder, or leave it empty for a new profile.",
                    BrowserProfileTextBox);
                return false;
            }
        }

        var startUrlText = BrowserStartUrlTextBox.Text.Trim();
        if (startUrlText.Length == 0)
        {
            return true;
        }

        if (!Uri.TryCreate(startUrlText, UriKind.Absolute, out _))
        {
            ShowBrowserValidationError(
                "Enter an absolute starting website address, or about:blank.",
                BrowserStartUrlTextBox);
            return false;
        }

        browserStartUrl = startUrlText;
        return true;
    }

    private void ShowBrowserValidationError(
        string message,
        System.Windows.Controls.Control control)
    {
        MessageBox.Show(
            this,
            message,
            "Instrumented Chromium configuration",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        control.Focus();
    }

    private static string GetDefaultChromiumExecutablePath() =>
        RecreationBrowser.DefaultExecutablePath(AppContext.BaseDirectory);

    private async void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        if (_allowClose)
        {
            return;
        }

        SaveLayout();
        ClosePanelWindows();
        CloseReportWindows();
        _analysisTimer?.Stop();
        StopAndroidChecks();
        eventArgs.Cancel = true;
        if (_transitioning)
        {
            return;
        }

        PausePlayback();
        CloseAudio();
        if (_coordinator?.State == RecordingSessionState.Recording)
        {
            await StopRecordingAsync();
        }

        await DisposeCoordinatorAsync();
        await CloseRecreationAsync();
        if (_database is not null)
        {
            var busy = _busy.Begin("Stopping the database.");
            try
            {
                await _database.DisposeAsync();
            }
            catch (Exception)
            {
                // The server is stopped with pg_ctl's fast mode. If that
                // fails, the next start attaches to the running server or
                // recovers the cluster, so closing is not held up.
            }
            finally
            {
                busy.Dispose();
                _database = null;
            }
        }

        _allowClose = true;
        Application.Current.Shutdown();
    }

    // Slice 3a: opens the fixed test page. A recreation already open is
    // closed first, so at most one is open.
    private async void OpenFixedRecreationButton_Click(object sender, RoutedEventArgs e)
    {
        OpenFixedRecreationButton.IsEnabled = false;
        var busy = _busy.Begin("Opening the recreation.");
        try
        {
            await CloseRecreationAsync();
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Windows A11y Recorder",
                "recreations",
                Guid.NewGuid().ToString("N"));
            _recreation = await RecreationSession.OpenAsync(
                ChromiumPathTextBox.Text.Trim(),
                directory,
                FixedRecreation.Create(),
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"The recreation could not be opened. {exception.Message}",
                "Recreation",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            busy.Dispose();
            OpenFixedRecreationButton.IsEnabled = true;
        }
    }

    // Slice 3b: recreates a recorded page as it was at the frame shown. The
    // auditor chooses the page from the top-level documents at the frame. A
    // recreation already open is closed first, so at most one is open.
    private async void InspectPageButton_Click(object sender, RoutedEventArgs e)
    {
        if (_playbackArchive is null || _recordedDocuments is not { } documents || _displayedFrameIndex < 0)
        {
            MessageBox.Show(
                this,
                "No frame is shown, or this recording was not read from its recording file.",
                "Inspect page at this frame",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        var frame = _playbackArchive.Frames[_displayedFrameIndex].MonotonicNanoseconds;
        var browserPreferences = _playbackArchive.BrowserPreferences;
        var chromium = ChromiumPathTextBox.Text.Trim();
        InspectPageButton.IsEnabled = false;
        PausePlayback();
        try
        {
            IReadOnlyList<RecordedDocumentChoice> choices;
            using (_busy.Begin("Finding the pages at this frame."))
            {
                choices = await Task.Run(() => documents.At(frame));
            }
            if (choices.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "No top-level page was recorded at or before this frame.",
                    "Inspect page at this frame",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }
            var dialog = new RecordedDocumentDialog(this, FormatTime(frame), choices, FormatTime);
            if (dialog.ShowDialog() != true || dialog.Chosen is not { } chosen)
            {
                return;
            }
            using (_busy.Begin("Opening the recreation."))
            {
                var timings = new List<RecreationTiming>();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                await CloseRecreationAsync();
                timings.Add(new RecreationTiming("Closing the previous recreation", Math.Round(clock.Elapsed.TotalMilliseconds, 1)));
                // Moved to the recreation library on 2026-10-14, so that
                // the analysis worker rebuilds a page at a moment with the
                // same code (docs/architecture/recording-summary.md,
                // decision 7).
                var content = await Task.Run(() =>
                    RecordedPageAtFrame.Content(documents, browserPreferences, chosen, frame, FormatTime, timings));
                var directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Windows A11y Recorder",
                    "recreations",
                    Guid.NewGuid().ToString("N"));
                _recreation = await RecreationSession.OpenAsync(chromium, directory, content, CancellationToken.None, earlierTimings: timings);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"The page could not be recreated. {exception.Message}",
                "Inspect page at this frame",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            InspectPageButton.IsEnabled = _playbackArchive is not null && _recordedDocuments is not null;
        }
    }

    private async Task CloseRecreationAsync()
    {
        if (_recreation is not null)
        {
            var recreation = _recreation;
            _recreation = null;
            await recreation.DisposeAsync();
        }
    }

    private async Task DisposeCoordinatorAsync()
    {
        await CloseAndroidLivePreviewAsync();
        if (_coordinator is not null)
        {
            await _coordinator.DisposeAsync();
            _coordinator = null;
        }
    }

    private static int FindFrameAtOrBefore(
        IReadOnlyList<SessionVideoFrame> frames,
        long positionNanoseconds)
    {
        var low = 0;
        var high = frames.Count - 1;
        var result = -1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            if (frames[middle].MonotonicNanoseconds <= positionNanoseconds)
            {
                result = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return result;
    }

    private static string FormatTime(long nanoseconds)
    {
        var value = TimeSpan.FromTicks(Math.Max(0, nanoseconds) / 100);
        return $"{(int)value.TotalHours:00}:{value.Minutes:00}:" +
            $"{value.Seconds:00}.{value.Milliseconds:000}";
    }

    private static string FormatGain(double decibels) =>
        decibels > 0
            ? $"+{decibels:0} dB"
            : $"{decibels:0} dB";
}
