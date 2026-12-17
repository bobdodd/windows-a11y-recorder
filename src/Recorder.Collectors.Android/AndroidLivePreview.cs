using Recorder.Contracts;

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

    /// <summary>
    /// The latest phone time at which the phone sent this same picture again, as it does for a still screen. Identical
    /// repeats are not written as frames, but they show the screen still looked like this at that later time.
    /// </summary>
    public long? RepeatedPhoneNanoseconds { get; init; }

    /// <summary>The latest phone time this picture is known to have been shown: its own time or its latest repeat.</summary>
    public long? ShownPhoneNanoseconds => RepeatedPhoneNanoseconds is { } repeated && repeated > (PhoneNanoseconds ?? 0) ?
        repeated : PhoneNanoseconds;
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
                var frame = new AndroidLivePreviewFrame(sequence, width, height, rgb)
                {
                    PhoneNanoseconds = phoneNanoseconds,
                    RepeatedPhoneNanoseconds = _pendingRepeat is { } pending && pending.Session == session && pending.Sequence == sequence &&
                        phoneNanoseconds is > 0 ? pending.Time : null
                };
                _pendingRepeat = null;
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
                if (_slides is { } slides && phoneNanoseconds is > 0 and var shown)
                {
                    slides.Frame(frame, shown);
                }
            }
        }
    }

    /// <summary>
    /// The phone sent the picture of frame <paramref name="sequence"/> again at <paramref name="phoneNanoseconds"/>.
    /// Frames are converted on worker threads, so a repeat can arrive before its frame is published; it is then kept
    /// until that frame arrives. Motion samples are not changed: a repeat is not a new picture.
    /// </summary>
    internal void Repeated(int session, ulong sequence, long? phoneNanoseconds)
    {
        if (phoneNanoseconds is not { } time || time <= 0)
        {
            return;
        }
        lock (_gate)
        {
            if (!Accepting || session != _current.StreamSession)
            {
                return;
            }
            if (_current.Frame is { } frame && frame.Sequence == sequence)
            {
                if (frame.PhoneNanoseconds is > 0 && time > (frame.ShownPhoneNanoseconds ?? 0))
                {
                    Volatile.Write(ref _current, _current with { Frame = frame with { RepeatedPhoneNanoseconds = time } });
                    _slides?.Repeat(frame, time);
                }
            }
            else if (_current.Frame is null || sequence > _current.Frame.Sequence)
            {
                _pendingRepeat = _pendingRepeat is { } pending && pending.Session == session && pending.Sequence == sequence ?
                    pending with { Time = Math.Max(pending.Time, time) } : (session, sequence, time);
            }
        }
    }

    private (int Session, ulong Sequence, long Time)? _pendingRepeat;

    /// <summary>
    /// Short-term recurrent motion, plus ongoing change since <paramref name="activitySince"/>
    /// (phone time) when given. Ongoing change after <paramref name="activityUntil"/> is not counted,
    /// unless <paramref name="laterExcluded"/> is given: then later change counts in every other tile.
    /// If that later area grows beyond a bounded player or animation, only the earlier area is used.
    /// Short-term motion is judged up to the latest time the phone showed this picture, its repeats included,
    /// so movement that ended in a still picture is not taken for ongoing motion. Pictures from before
    /// <paramref name="historySince"/> (phone time), such as those of leaving and returning or of the recorder scrolling a list
    /// back to its start, are not used for it.
    /// </summary>
    internal AndroidPreviewMotion? MotionAt(AndroidLivePreviewSnapshot preview, long? activitySince = null, long? activityUntil = null,
        bool[]? laterExcluded = null, long? historySince = null)
    {
        if (preview.Frame is not { } frame)
        {
            return null;
        }
        AndroidPreviewSample[] earlier;
        bool[]? ongoing = null;
        long[][]? ongoingChanges = null;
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
                ongoingChanges = ongoing is null ? null :
                    activity.ChangeTimes().Select(times => times.Where(time => time > since).ToArray()).ToArray();
            }
        }
        var current = earlier.FirstOrDefault(sample => sample.Sequence == frame.Sequence) ?? AndroidPreviewSample.Read(frame);
        var history = historySince is { } since0 ? earlier.Where(sample => sample.Time >= since0).ToArray() : earlier;
        return current is null ? null : AndroidPreviewMotion.Detect(current, history, frame.ShownPhoneNanoseconds).With(ongoing, ongoingChanges);
    }

    /// <summary>
    /// The picture tiles' change times on the phone's clock, from the activity the preview keeps, for the quiet watch.
    /// Null when the stream changed or no activity was kept for frames of this size.
    /// </summary>
    internal (int Width, int Height, long[][] Times)? TileChanges(AndroidLivePreviewSnapshot preview)
    {
        if (preview.Frame is not { } frame)
        {
            return null;
        }
        lock (_gate)
        {
            return preview.StreamSession == _current.StreamSession && _activity is { } activity &&
                activity.Width == frame.Width && activity.Height == frame.Height ?
                (frame.Width, frame.Height, activity.ChangeTimes()) : null;
        }
    }

    private AndroidSlideTracker? _slides;

    /// <summary>
    /// Starts following the quiet watch's moving items, each by the motion tiles of its area, for slide shows; replaces
    /// any items followed before. Nothing is followed when there is no picture or no item. <paramref name="moves"/> gives
    /// the moves input may cause over an item, for telling them from its own changes (see <see cref="AndroidSlideTracker"/>).
    /// </summary>
    internal void TrackSlides(IReadOnlyList<(int Item, int[] Tiles, long LastChange, bool[]? Ignored)> items,
        Func<IReadOnlyList<(long Time, AndroidNodeBounds Area)>>? moves = null, Func<AndroidNodeBounds, bool>? covered = null)
    {
        lock (_gate)
        {
            _slides = Accepting && items.Count > 0 && _current.Frame is { PhoneNanoseconds: > 0 } frame ?
                new(frame.Width, frame.Height, frame, items, moves, covered) : null;
        }
    }

    /// <summary>What the slide tracker saw, or empty when nothing is followed.</summary>
    internal IReadOnlyList<AndroidSlideTrackState> Slides()
    {
        lock (_gate)
        {
            return _slides?.States() ?? [];
        }
    }

    /// <summary>
    /// The screen under test left the front at phone time <paramref name="since"/>: slides taken from then on are dropped
    /// and pictures are not followed until <see cref="ResumeSlides"/>.
    /// </summary>
    internal void PauseSlides(long since)
    {
        lock (_gate)
        {
            _slides?.Pause(since);
        }
    }

    /// <summary>The screen under test is in front again at phone time <paramref name="now"/>.</summary>
    internal void ResumeSlides(long now)
    {
        lock (_gate)
        {
            _slides?.Resume(now);
        }
    }

    /// <summary>The recorder sent input at phone time <paramref name="time"/>; see <see cref="AndroidSlideTracker.Input"/>.</summary>
    internal void SlideInput(long time)
    {
        lock (_gate)
        {
            _slides?.Input(time);
        }
    }

    internal void StopSlides()
    {
        lock (_gate)
        {
            _slides = null;
        }
    }

    private void Clear()
    {
        _samples.Clear();
        _activity = null;
        _slides?.Lose();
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
