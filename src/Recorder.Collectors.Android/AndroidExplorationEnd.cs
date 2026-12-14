namespace Recorder.Collectors.Android;

/// <summary>
/// Waiting for an exploration to end once the tester has stopped it. Stop is heeded at the exploration's next check, which
/// is normally at once; if some work on the phone's screen holds it up, stopping the recording must not wait on it for
/// ever, so the wait has a grace. It is not a limit on the run: it starts only after the tester's own Stop.
/// </summary>
public static class AndroidExplorationEnd
{
    /// <summary>How long stopping a recording waits for a stopped exploration to end before going on without it.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);

    /// <summary>
    /// True once <paramref name="completion"/> has ended within <paramref name="grace"/>, with any fault it ended with
    /// thrown as before; false when it is still running, and then any fault it ends with later is observed, not left to
    /// surface unobserved.
    /// </summary>
    public static async Task<bool> EndedWithinAsync(Task completion, TimeSpan grace)
    {
        using var waiting = new CancellationTokenSource();
        if (await Task.WhenAny(completion, Task.Delay(grace, waiting.Token)).ConfigureAwait(false) == completion)
        {
            waiting.Cancel();
            await completion.ConfigureAwait(false);
            return true;
        }
        _ = completion.ContinueWith(ended => _ = ended.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return false;
    }
}
