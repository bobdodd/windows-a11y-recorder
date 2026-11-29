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
    private AndroidLivePreviewSnapshot _current = new(AndroidLivePreviewState.WaitingForFrame, 0, null);

    public AndroidLivePreviewSnapshot Current => Volatile.Read(ref _current);

    internal void BeginSession(int session)
    {
        lock (_gate)
        {
            if (Accepting && session > _current.StreamSession)
            {
                _samples.Clear();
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
                    _samples.Clear();
                }
                if (phoneNanoseconds is > 0 and var time)
                {
                    if (_samples.LastOrDefault() is { } last && time < last.Time)
                    {
                        _samples.Clear();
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
                    }
                }
                Volatile.Write(ref _current, new(AndroidLivePreviewState.ShowingFrames, session, frame));
            }
        }
    }

    internal AndroidPreviewMotion? MotionAt(AndroidLivePreviewSnapshot preview)
    {
        if (preview.Frame is not { } frame)
        {
            return null;
        }
        AndroidPreviewSample[] earlier;
        lock (_gate)
        {
            earlier = preview.StreamSession == _current.StreamSession ? _samples.ToArray() : [];
        }
        var current = earlier.FirstOrDefault(sample => sample.Sequence == frame.Sequence) ?? AndroidPreviewSample.Read(frame);
        return current is null ? null : AndroidPreviewMotion.Detect(current, earlier);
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
                _samples.Clear();
                Volatile.Write(ref _current, new(state, _current.StreamSession, null));
            }
        }
    }

    private bool Accepting => _current.State is AndroidLivePreviewState.WaitingForFrame or AndroidLivePreviewState.ShowingFrames;
}
