namespace Recorder.Collectors.Android;

public enum AndroidLivePreviewState
{
    WaitingForFrame,
    ShowingFrames,
    StreamUnavailable,
    FramesUnavailable,
    Stopped
}

/// <summary>Pixels also used by the recording's PNG encoder. Treat the shared buffer as read-only.</summary>
public sealed record AndroidLivePreviewFrame(ulong Sequence, int Width, int Height, ReadOnlyMemory<byte> Rgb)
{
    public long? PhoneNanoseconds { get; init; }
}

public sealed record AndroidLivePreviewSnapshot(AndroidLivePreviewState State, int StreamSession, AndroidLivePreviewFrame? Frame);

/// <summary>
/// Latest full image plus bounded motion samples, not an archive channel.
/// PNG workers may finish conversion out of order,
/// and neither an old screen size nor a lower sequence can replace the latest.
/// </summary>
public sealed class AndroidLivePreview
{
    private readonly object _gate = new();
    private readonly Queue<AndroidPreviewSample> _samples = new();
    private AndroidPreviewActivity? _activity;
    private AndroidLivePreviewSnapshot _current = new(AndroidLivePreviewState.WaitingForFrame, 0, null);

    public AndroidLivePreviewSnapshot Current => Volatile.Read(ref _current);

    internal void BeginSession(int session)
    {
        lock (_gate)
        {
            if (Accepting && session > _current.StreamSession)
            {
                Clear();
                Volatile.Write(ref _current, new(AndroidLivePreviewState.WaitingForFrame, session, null));
            }
        }
    }

    internal void Publish(int session, ulong sequence, int width, int height, byte[] rgb, long? phoneNanoseconds = null)
    {
        lock (_gate)
        {
            if (Accepting && session == _current.StreamSession &&
                (_current.Frame is null || sequence > _current.Frame.Sequence))
            {
                var frame = new AndroidLivePreviewFrame(sequence, width, height, rgb) { PhoneNanoseconds = phoneNanoseconds };
                if (_samples.TryPeek(out var first) && (first.Width != width || first.Height != height) ||
                    phoneNanoseconds is null or <= 0)
                {
                    Clear();
                }
                if (phoneNanoseconds is > 0 and var time)
                {
                    if (_samples.LastOrDefault() is { } last && time < last.Time)
                    {
                        Clear();
                    }
                    if ((_samples.LastOrDefault() is not { } latest || time - latest.Time >= AndroidPreviewSample.Interval) &&
                        AndroidPreviewSample.Read(frame) is { } sample)
                    {
                        while (_samples.TryPeek(out var oldest) &&
                            (_samples.Count >= 15 || time - oldest.Time > AndroidPreviewSample.History))
                        {
                            _samples.Dequeue();
                        }
                        _samples.Enqueue(sample);
                        if (_activity is { } activity && activity.Width == width && activity.Height == height)
                        {
                            activity.Observe(sample);
                        }
                        else
                        {
                            _activity = new(sample);
                        }
                    }
                }
                Volatile.Write(ref _current, new(AndroidLivePreviewState.ShowingFrames, session, frame));
            }
        }
    }

    /// <summary>
    /// Short-term recurrent motion, plus ongoing change since <paramref name="activitySince"/>
    /// (phone time) when given. Ongoing change after <paramref name="activityUntil"/> is not counted,
    /// unless <paramref name="laterExcluded"/> is given: then later change counts in every other tile.
    /// If that later area grows beyond a bounded player or animation, only the earlier area is used.
    /// </summary>
    internal AndroidPreviewMotion? MotionAt(AndroidLivePreviewSnapshot preview, long? activitySince = null, long? activityUntil = null,
        bool[]? laterExcluded = null)
    {
        if (preview.Frame is not { } frame)
        {
            return null;
        }
        AndroidPreviewSample[] earlier;
        bool[]? ongoing = null;
        lock (_gate)
        {
            var same = preview.StreamSession == _current.StreamSession;
            earlier = same ? _samples.ToArray() : [];
            if (same && activitySince is { } since && _activity is { } activity &&
                activity.Width == frame.Width && activity.Height == frame.Height)
            {
                var until = activityUntil ?? long.MaxValue;
                ongoing = (activityUntil is not null && laterExcluded is not null ?
                    activity.Active(since, until, long.MaxValue, laterExcluded) : null) ?? activity.Active(since, until);
            }
        }
        var current = earlier.FirstOrDefault(sample => sample.Sequence == frame.Sequence) ?? AndroidPreviewSample.Read(frame);
        return current is null ? null : AndroidPreviewMotion.Detect(current, earlier).With(ongoing);
    }

    private void Clear()
    {
        _samples.Clear();
        _activity = null;
    }

    internal void StreamUnavailable() => End(AndroidLivePreviewState.StreamUnavailable);

    internal void FramesUnavailable() => End(AndroidLivePreviewState.FramesUnavailable);

    internal void Stop() => End(AndroidLivePreviewState.Stopped);

    private void End(AndroidLivePreviewState state)
    {
        lock (_gate)
        {
            if (Accepting ||
                (_current.State == AndroidLivePreviewState.FramesUnavailable && state == AndroidLivePreviewState.StreamUnavailable) ||
                (_current.State != AndroidLivePreviewState.Stopped && state == AndroidLivePreviewState.Stopped))
            {
                Clear();
                Volatile.Write(ref _current, new(state, _current.StreamSession, null));
            }
        }
    }

    private bool Accepting => _current.State is AndroidLivePreviewState.WaitingForFrame or AndroidLivePreviewState.ShowingFrames;
}
