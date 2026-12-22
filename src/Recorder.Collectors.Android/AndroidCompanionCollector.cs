using System.Globalization;
using System.Threading.Channels;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Records the companion app's connection, the phone clock and the phone
/// display (android-implementation-plan.md, slice 2).
///
/// At the start it connects to the companion app through adb forward. A
/// phone the app cannot be reached on does not stop the recording: the
/// collector records why, reports itself degraded, and the recording goes on
/// without the phone's clock. While connected it asks for a clock sample
/// every <see cref="SampleInterval"/>, and places each display change on the
/// session clock by the line fitted to the samples so far.
///
/// From slice 4, step 4c, it also asks the app, once the phone's sound is
/// being captured (<see cref="RaiseAccessibilityVolume"/>), to raise the
/// phone's Accessibility volume to at least
/// <see cref="AccessibilityVolumePercent"/>, and records what the app found
/// and did. The volume is left where it is when the recording ends.
///
/// From slice 7, step 7a, it asks the app for accessibility events when
/// the accessibility collector calls
/// <see cref="RequestAccessibilityEventsAsync"/>; that collector records them.
/// From step 7b, it asks for snapshots of the accessibility tree when the
/// tree collector calls <see cref="RequestAccessibilityTreesAsync"/>.
/// From slice 8, step 8a, it asks for notices of settings changes when the
/// settings collector calls <see cref="RequestSettingChangesAsync"/>.
/// From android-checks.md, step 4a, it asks for screenshots when the
/// screenshot collector calls <see cref="RequestScreenshotsAsync"/>.
/// From step 15, it asks how the phone itself is held, from its
/// accelerometer, as soon as it connects, and records each answer on
/// <see cref="AndroidCompanionRecords.OrientationChannel"/>.
/// </summary>
public sealed class AndroidCompanionCollector :
    ICaptureCollector, IPhoneClock, IPhoneDisplay, IPhoneAccessibilityEvents, IPhoneAccessibilityTrees, IPhoneScreenshots, IPhoneSettingChanges
{
    public const string Type = "android.companion";

    public static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The least Accessibility volume a recording asks for, as a share of
    /// its largest step: check 1 found TalkBack usable at about 80%, and the
    /// owner decided on 2026-11-09 to set it and leave it there.
    /// </summary>
    public const int AccessibilityVolumePercent = 80;

    private static readonly TimeSpan ClockTimeout = TimeSpan.FromSeconds(1);

    private readonly IAdb _adb;
    private readonly string _serial;
    private readonly Func<Func<long>, CancellationToken, Task<CompanionConnection>> _open;
    private readonly int? _volumePercent;
    private readonly PhoneClockMapper _mapper = new();
    private readonly PhoneDisplayHistory _displayHistory = new();
    private readonly object _gate = new();
    private readonly TaskCompletionSource<bool> _firstSample = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private CollectorInitializationContext? _context;
    private CompanionConnection? _connection;
    private CancellationTokenSource? _running;
    private Task? _sampling;
    private Task? _displays;
    private Task? _orientations;
    private Task? _watching;
    private Task? _volumes;
    private Task? _volumeRequest;
    private int _volumeAsked;
    private ulong _companionSequence;
    private ulong _clockSequence;
    private ulong _displaySequence;
    private ulong _orientationSequence;
    private long _lastOrientationTime = long.MinValue;
    private ulong _lifecycleSequence;
    private long _lastDisplayTime = long.MinValue;
    private int _missedSamples;
    private int _discontinuities;
    private volatile string? _lastDisplay;
    private volatile string? _lastVolume;
    private bool _stopping;

    /// <param name="open">Opens the connection; tests give a fake app. By default, <see cref="CompanionLink.OpenAsync"/>.</param>
    /// <param name="accessibilityVolumePercent">The least Accessibility volume to ask the app for, or null not to ask.</param>
    public AndroidCompanionCollector(
        IAdb adb,
        string serial,
        Func<Func<long>, CancellationToken, Task<CompanionConnection>>? open = null,
        int? accessibilityVolumePercent = null)
    {
        if (accessibilityVolumePercent is { } percent)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(percent, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100);
        }

        _volumePercent = accessibilityVolumePercent;
        ArgumentNullException.ThrowIfNull(adb);
        ArgumentException.ThrowIfNullOrWhiteSpace(serial);
        _adb = adb;
        _serial = serial;
        _open = open ?? ((now, cancellation) => CompanionLink.OpenAsync(_adb, _serial, now, cancellation));
        Descriptor = CollectorDescriptor.Create(
            Type,
            nameof(AndroidCompanionCollector),
            typeof(AndroidCompanionCollector).Assembly.GetName().Version?.ToString() ?? "0.0.0",
            [AndroidCompanionRecords.CompanionChannel, AndroidCompanionRecords.ClockChannel, AndroidCompanionRecords.DisplayChannel, AndroidCompanionRecords.OrientationChannel],
            "adb-forward-localabstract");
    }

    public CollectorDescriptor Descriptor { get; }

    public CollectorLifecycleState LifecycleState { get; private set; } = CollectorLifecycleState.Created;

    public CollectorHealthState HealthState { get; private set; } = CollectorHealthState.Unknown;

    public string? HealthReason { get; private set; }

    public string? Summary
    {
        get
        {
            // A companion that could not be reached, or was lost, is told by
            // HealthReason; the summary gives what was recorded.
            if (_connection is null)
            {
                return null;
            }

            var hello = _connection.Hello;
            var text = $"Companion app {hello.VersionName}: {_mapper.SampleCount.ToString(CultureInfo.InvariantCulture)} clock samples";
            if (_mapper.LargestErrorBound is { } bound)
            {
                text += $", largest error bound {Milliseconds(bound)} ms";
            }

            if (_lastDisplay is { } shown)
            {
                text += ", " + shown;
            }

            if (_lastVolume is { } volume)
            {
                text += ", " + volume;
            }

            if (_discontinuities > 0)
            {
                text += $", {_discontinuities.ToString(CultureInfo.InvariantCulture)} clock discontinuities";
            }

            if (_missedSamples > 0)
            {
                text += $", {_missedSamples.ToString(CultureInfo.InvariantCulture)} requests unanswered";
            }

            text += ".";

            return text;
        }
    }

    /// <summary>The fit the collector places phone times by.</summary>
    public PhoneClockMapper Mapper => _mapper;

    public Task<bool> FirstSample => _firstSample.Task;

    public PhoneTimeMapping? Map(long phoneNanoseconds) => _mapper.Map(phoneNanoseconds);

    public AndroidDisplayState? DisplayAt(long phoneNanoseconds) => _displayHistory.DisplayAt(phoneNanoseconds);

    public ValueTask<CapabilityResult> InitializeAsync(
        CollectorInitializationContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (LifecycleState != CollectorLifecycleState.Created)
            {
                return ValueTask.FromResult(new CapabilityResult(
                    CapabilityStatus.Incompatible,
                    Descriptor.Channels,
                    ["collector-already-initialized"],
                    false,
                    false));
            }

            _context = context;
            LifecycleState = CollectorLifecycleState.Ready;
            HealthState = CollectorHealthState.Healthy;
            return ValueTask.FromResult(CapabilityResult.Supported(Descriptor.Channels.ToArray()));
        }
    }

    public async ValueTask<CollectorTransitionResult> StartAsync(
        SessionBoundary boundary,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        CollectorInitializationContext context;
        lock (_gate)
        {
            if (LifecycleState != CollectorLifecycleState.Ready || _context is null)
            {
                return CollectorTransitionResult.Reject(
                    LifecycleState,
                    "invalid-transition",
                    $"Cannot start from {LifecycleState}.");
            }

            context = _context;
            LifecycleState = CollectorLifecycleState.Starting;
        }

        LifecycleState = CollectorLifecycleState.Running;
        EmitLifecycle("started", boundary.MonotonicNanoseconds, boundary.Utc);

        try
        {
            _connection = await _open(context.Clock.GetElapsedNanoseconds, cancellationToken).ConfigureAwait(false);
        }
        catch (CompanionUnavailableException exception)
        {
            _firstSample.TrySetResult(false);
            Unavailable(exception.Message, connectionLost: false);
            return CollectorTransitionResult.Success(LifecycleState);
        }

        var hello = _connection.Hello;
        Emit(
            AndroidCompanionRecords.CompanionChannel,
            ref _companionSequence,
            _connection.HelloReceivedAt,
            AndroidCompanionRecords.ConnectedEventType,
            new AndroidCompanionConnected(_serial, hello.Protocol, hello.VersionName, hello.VersionCode, hello.AndroidRelease, hello.Sdk),
            native: hello.Time,
            qualityFlags: ["receipt-time-stamp"]);

        _running = new CancellationTokenSource();
        var token = _running.Token;
        var connection = _connection;
        _sampling = Task.Run(() => SampleAsync(connection, token), CancellationToken.None);
        _displays = Task.Run(() => DisplaysAsync(connection, token), CancellationToken.None);
        _orientations = Task.Run(() => OrientationsAsync(connection), CancellationToken.None);
        _watching = Task.Run(() => WatchAsync(connection), CancellationToken.None);
        _volumes = Task.Run(() => VolumesAsync(connection), CancellationToken.None);
        return CollectorTransitionResult.Success(LifecycleState);
    }

    public async ValueTask<CollectorTransitionResult> StopAsync(
        SessionBoundary boundary,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        lock (_gate)
        {
            if (LifecycleState is CollectorLifecycleState.Stopped or CollectorLifecycleState.Disposed)
            {
                return CollectorTransitionResult.Success(LifecycleState);
            }

            if (LifecycleState is not (CollectorLifecycleState.Running or CollectorLifecycleState.Failed))
            {
                return CollectorTransitionResult.Reject(
                    LifecycleState,
                    "invalid-transition",
                    $"Cannot stop from {LifecycleState}.");
            }

            LifecycleState = CollectorLifecycleState.Stopping;
            _stopping = true;
        }

        _running?.Cancel();
        await WaitQuietlyAsync(_sampling).ConfigureAwait(false);
        _firstSample.TrySetResult(_mapper.SampleCount > 0);
        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }

        await WaitQuietlyAsync(_volumeRequest).ConfigureAwait(false);
        await WaitQuietlyAsync(_displays).ConfigureAwait(false);
        await WaitQuietlyAsync(_orientations).ConfigureAwait(false);
        await WaitQuietlyAsync(_volumes).ConfigureAwait(false);
        await WaitQuietlyAsync(_watching).ConfigureAwait(false);

        LifecycleState = CollectorLifecycleState.Stopped;
        EmitLifecycle("stopped", CollectorClosingTimestamp.Resolve(_context?.Clock, boundary), boundary.Utc);
        return CollectorTransitionResult.Success(LifecycleState);
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            _stopping = true;
        }

        _running?.Cancel();
        await WaitQuietlyAsync(_sampling).ConfigureAwait(false);
        _firstSample.TrySetResult(false);
        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }

        await WaitQuietlyAsync(_volumeRequest).ConfigureAwait(false);
        await WaitQuietlyAsync(_displays).ConfigureAwait(false);
        await WaitQuietlyAsync(_orientations).ConfigureAwait(false);
        await WaitQuietlyAsync(_volumes).ConfigureAwait(false);
        await WaitQuietlyAsync(_watching).ConfigureAwait(false);
        _running?.Dispose();
        LifecycleState = CollectorLifecycleState.Disposed;
    }

    private async Task SampleAsync(CompanionConnection connection, CancellationToken cancellation)
    {
        using var timer = new PeriodicTimer(SampleInterval);
        try
        {
            do
            {
                PhoneClockExchange exchange;
                try
                {
                    exchange = await connection.ExchangeClockAsync(ClockTimeout, cancellation).ConfigureAwait(false);
                }
                catch (CompanionUnavailableException) when (!connection.Closed.IsCompleted)
                {
                    Interlocked.Increment(ref _missedSamples);
                    continue;
                }
                catch (CompanionUnavailableException)
                {
                    // WatchAsync records the connection's end.
                    return;
                }

                var (segment, discontinuity) = _mapper.Add(exchange);
                if (discontinuity)
                {
                    Interlocked.Increment(ref _discontinuities);
                }

                Emit(
                    AndroidCompanionRecords.ClockChannel,
                    ref _clockSequence,
                    exchange.SessionMidpoint,
                    AndroidCompanionRecords.ClockSampleEventType,
                    new AndroidClockSample(
                        segment,
                        discontinuity,
                        exchange.RecorderSend,
                        exchange.PhoneReceive,
                        exchange.PhoneSend,
                        exchange.RecorderReceive,
                        exchange.ErrorBound),
                    native: exchange.PhoneMidpoint,
                    uncertainty: exchange.ErrorBound);
                _firstSample.TrySetResult(true);
            }
            while (await timer.WaitForNextTickAsync(cancellation).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Stopping.
        }
        finally
        {
            _firstSample.TrySetResult(_mapper.SampleCount > 0);
        }
    }

    private async Task DisplaysAsync(CompanionConnection connection, CancellationToken cancellation)
    {
        // Every display message is recorded, including those that arrive
        // as the recording stops, so this reads until the connection ends.
        await foreach (var received in connection.Displays.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            // Kept at once for the touch collector, which turns positions by
            // the rotation at each touch's phone time (slice 5).
            var display = received.Display;
            var payload = new AndroidDisplayState(display.Reason, display.Rotation, display.ModeWidth, display.ModeHeight)
            {
                ShownWidth = display.ShownWidth,
                ShownHeight = display.ShownHeight
            };
            _displayHistory.Add(display.Time, payload);

            // The first display arrives with the greeting, before the first
            // clock sample, so it waits for one.
            var mapped = await _firstSample.Task.ConfigureAwait(false) ? _mapper.Map(received.Display.Time) : null;
            _lastDisplay = string.Create(
                CultureInfo.InvariantCulture,
                $"screen rotated {display.Rotation} degrees, {display.ModeWidth} by {display.ModeHeight}");
            if (mapped is null)
            {
                // No clock sample was taken: the time the recorder read it.
                Emit(
                    AndroidCompanionRecords.DisplayChannel,
                    ref _displaySequence,
                    received.ReceivedAt,
                    AndroidCompanionRecords.DisplayEventType,
                    payload,
                    native: display.Time,
                    qualityFlags: ["receipt-time-stamp"]);
                continue;
            }

            var time = mapped.SessionNanoseconds;
            string[] flags = [];
            if (time < _lastDisplayTime)
            {
                time = _lastDisplayTime;
                flags = [AndroidCompanionRecords.FitHeldFlag];
            }

            _lastDisplayTime = time;
            Emit(
                AndroidCompanionRecords.DisplayChannel,
                ref _displaySequence,
                time,
                AndroidCompanionRecords.DisplayEventType,
                payload,
                native: display.Time,
                uncertainty: mapped.UncertaintyNanoseconds,
                clockMapping: AndroidCompanionRecords.FittedClockMapping,
                qualityFlags: flags);
        }
    }

    /// <summary>
    /// Asks the app how the phone is held and records each answer at its
    /// fitted phone time, as for the display (android-checks.md, step 15),
    /// until the connection ends.
    /// </summary>
    private async Task OrientationsAsync(CompanionConnection connection)
    {
        try
        {
            await connection.RequestOrientationAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (CompanionUnavailableException)
        {
            // The connection ended; the watcher says so.
            return;
        }

        await foreach (var received in connection.Orientations.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            var orientation = received.Orientation;
            var payload = new AndroidPhoneOrientation(orientation.Reason, orientation.Orientation, orientation.Degrees);
            var mapped = await _firstSample.Task.ConfigureAwait(false) ? _mapper.Map(orientation.Time) : null;
            if (mapped is null)
            {
                Emit(
                    AndroidCompanionRecords.OrientationChannel,
                    ref _orientationSequence,
                    received.ReceivedAt,
                    AndroidCompanionRecords.OrientationEventType,
                    payload,
                    native: orientation.Time,
                    qualityFlags: ["receipt-time-stamp"]);
                continue;
            }

            var time = mapped.SessionNanoseconds;
            string[] flags = [];
            if (time < _lastOrientationTime)
            {
                time = _lastOrientationTime;
                flags = [AndroidCompanionRecords.FitHeldFlag];
            }

            _lastOrientationTime = time;
            Emit(
                AndroidCompanionRecords.OrientationChannel,
                ref _orientationSequence,
                time,
                AndroidCompanionRecords.OrientationEventType,
                payload,
                native: orientation.Time,
                uncertainty: mapped.UncertaintyNanoseconds,
                clockMapping: AndroidCompanionRecords.FittedClockMapping,
                qualityFlags: flags);
        }
    }

    /// <summary>
    /// Asks the app, once per recording, to raise the Accessibility volume,
    /// if this collector was given a percent and is connected; the answer is
    /// recorded as it arrives. The sound collector calls it when the first
    /// sound packet arrives. Android keeps a volume for each output, and
    /// while the sound is captured the phone plays to the capture instead of
    /// its speaker (AudioService.setStreamVolume sets the volume of the
    /// output the stream plays to now), so the volume is set then: check 1
    /// found a volume set before the capture changed nothing.
    /// </summary>
    public void RaiseAccessibilityVolume()
    {
        if (_volumePercent is not { } percent || _connection is not { } connection || _stopping ||
            Interlocked.Exchange(ref _volumeAsked, 1) == 1)
        {
            return;
        }

        _volumeRequest = Task.Run(async () =>
        {
            try
            {
                await connection.RequestAccessibilityVolumeAsync(percent, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is CompanionUnavailableException or ObjectDisposedException)
            {
                // WatchAsync records the connection's end.
            }
        });
    }

    public async Task<ChannelReader<ReceivedAccessibilityEvent>?> RequestAccessibilityEventsAsync(CancellationToken cancellation)
    {
        if (_connection is not { } connection || connection.Closed.IsCompleted || _stopping)
        {
            return null;
        }

        try
        {
            await connection.RequestAccessibilityEventsAsync(cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is CompanionUnavailableException or ObjectDisposedException)
        {
            // WatchAsync records the connection's end.
            return null;
        }

        return connection.AccessibilityEvents;
    }

    internal Task<CompanionNavigationReply> NavigateTalkBackAsync(
        bool next, AndroidTalkBackScope scope, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_connection is not { } connection || connection.Closed.IsCompleted || _stopping)
        {
            return Task.FromResult(new CompanionNavigationReply(0, "connection-lost", 0));
        }

        return connection.Hello.Protocol >= CompanionProtocol.NavigationVersion
            ? connection.NavigateTalkBackAsync(next, scope, cancellation)
            : Task.FromResult(new CompanionNavigationReply(0, "companion-update-required", 0));
    }

    internal Task<CompanionNavigationReply> ProbeInteractionAsync(
        AndroidTalkBackScope scope, AndroidInteractionPoint point, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_connection is not { } connection || connection.Closed.IsCompleted || _stopping)
        {
            return Task.FromResult(new CompanionNavigationReply(0, "connection-lost", 0));
        }
        return connection.Hello.Protocol >= CompanionProtocol.InteractionProbeVersion
            ? connection.ProbeInteractionAsync(scope, point, cancellation)
            : Task.FromResult(new CompanionNavigationReply(0, "companion-update-required", 0));
    }

    internal Task<CompanionNavigationReply> CheckInvestigationInputAsync(AndroidTalkBackScope scope,
        AndroidInteractionPoint point, AndroidInvestigationInput input, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_connection is not { Closed.IsCompleted: false } connection || _stopping)
        {
            return Task.FromResult(new CompanionNavigationReply(0, "connection-lost", 0));
        }
        return connection.Hello.Protocol >= CompanionProtocol.InvestigationVersion
            ? connection.CheckInvestigationInputAsync(scope, point, input, cancellation)
            : Task.FromResult(new CompanionNavigationReply(0, "companion-update-required", 0));
    }

    internal Task<CompanionNavigationReply> ScrollAsync(AndroidTalkBackScope scope, AndroidScrollTarget target,
        AndroidScrollAction action, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_connection is not { Closed.IsCompleted: false } connection || _stopping)
        {
            return Task.FromResult(new CompanionNavigationReply(0, "connection-lost", 0));
        }
        return connection.Hello.Protocol >= CompanionProtocol.ScrollVersion
            ? connection.ScrollAsync(scope, target, action, cancellation)
            : Task.FromResult(new CompanionNavigationReply(0, "companion-update-required", 0));
    }

    internal Task<CompanionNavigationReply> DragAsync(AndroidTalkBackScope scope, AndroidInteractionPoint from,
        AndroidInteractionPoint to, TimeSpan duration, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_connection is not { Closed.IsCompleted: false } connection || _stopping)
        {
            return Task.FromResult(new CompanionNavigationReply(0, "connection-lost", 0));
        }
        return connection.Hello.Protocol >= CompanionProtocol.ScrollVersion
            ? connection.DragAsync(scope, from, to, duration, cancellation)
            : Task.FromResult(new CompanionNavigationReply(0, "companion-update-required", 0));
    }

    /// <summary>Hides the on-screen keyboard for keyboard testing, or shows it again as the phone had it.</summary>
    internal Task<CompanionNavigationReply> SetSoftKeyboardHiddenAsync(bool hidden, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_connection is not { Closed.IsCompleted: false } connection || _stopping)
        {
            return Task.FromResult(new CompanionNavigationReply(0, "connection-lost", 0));
        }
        return connection.Hello.Protocol >= CompanionProtocol.SoftKeyboardVersion
            ? connection.SetSoftKeyboardHiddenAsync(hidden, cancellation)
            : Task.FromResult(new CompanionNavigationReply(0, "companion-update-required", 0));
    }

    internal bool SupportsScreenInvestigation => !_stopping &&
        _connection is { Closed.IsCompleted: false, Hello.Protocol: >= CompanionProtocol.InvestigationVersion };

    public async Task<ChannelReader<ReceivedAccessibilityTree>?> RequestAccessibilityTreesAsync(CancellationToken cancellation)
    {
        if (_connection is not { } connection || connection.Closed.IsCompleted || _stopping)
        {
            return null;
        }

        try
        {
            await connection.RequestAccessibilityTreesAsync(cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is CompanionUnavailableException or ObjectDisposedException)
        {
            // WatchAsync records the connection's end.
            return null;
        }

        return connection.AccessibilityTrees;
    }

    public async Task<ChannelReader<ReceivedScreenshot>?> RequestScreenshotsAsync(CancellationToken cancellation)
    {
        if (_connection is not { } connection || connection.Closed.IsCompleted || _stopping)
        {
            return null;
        }

        try
        {
            await connection.RequestScreenshotsAsync(cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is CompanionUnavailableException or ObjectDisposedException)
        {
            // WatchAsync records the connection's end.
            return null;
        }

        return connection.Screenshots;
    }

    public async Task<ChannelReader<ReceivedSettingChange>?> RequestSettingChangesAsync(
        IReadOnlyList<AndroidSetting> settings,
        CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_connection is not { } connection || connection.Closed.IsCompleted || _stopping)
        {
            return null;
        }

        try
        {
            await connection.RequestSettingChangesAsync(settings, cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is CompanionUnavailableException or ObjectDisposedException)
        {
            // WatchAsync records the connection's end.
            return null;
        }

        return connection.SettingChanges;
    }

    private async Task VolumesAsync(CompanionConnection connection)
    {
        await foreach (var received in connection.AccessibilityVolumes.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            var volume = received.Volume;
            _lastVolume = DescribeVolume(volume);
            var payload = new AndroidAccessibilityVolume(
                volume.Reason,
                volume.MinimumPercent,
                volume.Separate,
                volume.Services,
                volume.Max,
                volume.Before,
                volume.Target,
                volume.After,
                volume.Outcome,
                volume.Detail);
            var mapped = await _firstSample.Task.ConfigureAwait(false) ? _mapper.Map(volume.Time) : null;
            if (mapped is null)
            {
                Emit(
                    AndroidCompanionRecords.CompanionChannel,
                    ref _companionSequence,
                    received.ReceivedAt,
                    AndroidCompanionRecords.AccessibilityVolumeEventType,
                    payload,
                    native: volume.Time,
                    qualityFlags: ["receipt-time-stamp"]);
                continue;
            }

            Emit(
                AndroidCompanionRecords.CompanionChannel,
                ref _companionSequence,
                mapped.SessionNanoseconds,
                AndroidCompanionRecords.AccessibilityVolumeEventType,
                payload,
                native: volume.Time,
                uncertainty: mapped.UncertaintyNanoseconds,
                clockMapping: AndroidCompanionRecords.FittedClockMapping);
        }
    }

    /// <summary>The Accessibility volume as the status line gives it.</summary>
    public static string DescribeVolume(CompanionAccessibilityVolume volume)
    {
        string Steps(int? value) => value is { } steps && volume.Max is { } max and > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{steps} of {max} steps ({Math.Round(steps * 100.0 / max):0}%)")
            : "unknown";

        return volume.Outcome switch
        {
            "raised" => $"Accessibility volume raised from {Steps(volume.Before)} to {Steps(volume.After)}",
            "already" => string.Create(
                CultureInfo.InvariantCulture,
                $"Accessibility volume already {Steps(volume.Before)}, at least the {volume.MinimumPercent}% asked for"),
            "not-separate" =>
                "Accessibility volume not changed: no service that uses it, such as TalkBack, is on, so it is the media volume",
            "refused" => $"Accessibility volume could not be raised: Android left it at {Steps(volume.After)}" +
                (volume.Detail is { } detail ? $" ({detail.TrimEnd('.')})" : ""),
            _ => "Accessibility volume could not be read" + (volume.Detail is { } failure ? $": {failure.TrimEnd('.')}" : "")
        };
    }

    private async Task WatchAsync(CompanionConnection connection)
    {
        var reason = await connection.Closed.ConfigureAwait(false);
        lock (_gate)
        {
            if (_stopping)
            {
                return;
            }
        }

        Unavailable(reason, connectionLost: true);
    }

    private void Unavailable(string reason, bool connectionLost)
    {
        var text = connectionLost
            ? $"The connection to the phone's companion app ended during the recording: {reason} The recording goes on without the phone's clock."
            : $"The phone's companion app could not be reached: {reason} The recording goes on without the phone's clock.";
        HealthState = CollectorHealthState.Degraded;
        HealthReason = text;
        var at = _context?.Clock.GetElapsedNanoseconds() ?? 0;
        Emit(
            AndroidCompanionRecords.CompanionChannel,
            ref _companionSequence,
            at,
            AndroidCompanionRecords.UnavailableEventType,
            new AndroidCompanionUnavailable(_serial, reason, connectionLost));
    }

    private void Emit<T>(
        string channel,
        ref ulong sequence,
        long monotonicNanoseconds,
        string eventType,
        T payload,
        long? native = null,
        long? uncertainty = null,
        string? clockMapping = null,
        string[]? qualityFlags = null)
    {
        var context = _context;
        if (context is null)
        {
            return;
        }

        var next = Interlocked.Increment(ref sequence);
        var record = RecorderEventFactory.Create(
            context.SessionId,
            Descriptor,
            channel,
            next,
            monotonicNanoseconds,
            eventType,
            payload,
            qualityFlags ?? []);
        record = record with
        {
            NativeTimestamp = native is { } value
                ? new NativeTimestamp(AndroidCompanionRecords.ClockDomain, value, "ns")
                : null,
            TimestampUncertaintyNanoseconds = uncertainty,
            ClockMappingId = clockMapping ?? record.ClockMappingId
        };
        context.EventSink.TryWrite(record);
    }

    private void EmitLifecycle(string action, long monotonicNanoseconds, DateTimeOffset utc)
    {
        var context = _context;
        if (context is null)
        {
            return;
        }

        var sequence = Interlocked.Increment(ref _lifecycleSequence);
        context.EventSink.TryWrite(RecorderEventFactory.Create(
            context.SessionId,
            Descriptor,
            "collector.lifecycle",
            sequence,
            monotonicNanoseconds,
            "collector-lifecycle",
            new { action, state = LifecycleState.ToString(), Utc = utc }));
    }

    private static async Task WaitQuietlyAsync(Task? task)
    {
        if (task is null)
        {
            return;
        }

        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopped.
        }
    }

    private static string Milliseconds(long nanoseconds) =>
        (nanoseconds / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture);
}
