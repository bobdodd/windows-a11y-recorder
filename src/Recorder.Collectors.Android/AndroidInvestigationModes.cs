using System.Globalization;
using System.Text.RegularExpressions;

namespace Recorder.Collectors.Android;

internal enum AndroidInvestigationInput { Explore, Tab, Tap }

internal interface IAndroidInvestigationModes
{
    Task<string?> SetTalkBackAsync(bool on, CancellationToken cancellation);
    Task<string?> TabAsync(CancellationToken cancellation);

    /// <summary>
    /// Why the phone cannot be sent Shift+Tab, which moves input focus backwards, or null when it can: Android's input
    /// command gives the later keys of a key combination the state of the modifiers held before them only from Android 13
    /// (API level 33), and before that sends every key of one with no modifier state, so the Tab would move input focus
    /// forwards.
    /// </summary>
    Task<string?> ShiftTabUnsupportedAsync(CancellationToken cancellation);

    /// <summary>Sends Shift+Tab as one key combination, Shift held while Tab is pressed; null when Android confirmed it.</summary>
    Task<string?> ShiftTabAsync(CancellationToken cancellation);
    Task<AndroidReopenResult> ReopenAsync(string package, CancellationToken cancellation);

    /// <summary>
    /// Closes the app fully, as Force stop in the phone's settings does, and opens it again from its launcher entry. What
    /// the app was holding, such as half-filled fields, is lost; its stored data is kept. Exploration uses it only as the
    /// last way off a place before the tester is asked (Decision 1 of the rule register).
    /// </summary>
    Task<AndroidReopenResult> RestartAsync(string package, CancellationToken cancellation);
    Task<string?> BackAsync(CancellationToken cancellation);

    /// <summary>
    /// The task in front and the packages of its activities, top first, as Android's activity manager lists them; null when
    /// it could not be read. It is only read, never changed.
    /// </summary>
    Task<AndroidFrontTask?> FrontTaskAsync(CancellationToken cancellation);
    Task<string?> RestoreAsync();
}

/// <summary>
/// The mode and key inputs as the explorer sends them: each input that reaches the phone takes the decision behind it as a
/// required argument (see <see cref="AndroidInputDecision"/>), so a send that states none does not build. The reads, which
/// send nothing, take none. <see cref="IAndroidInvestigationModes"/> is the phone's side, which this records.
/// </summary>
internal interface IAndroidExplorerInputs
{
    Task<string?> SetTalkBackAsync(bool on, AndroidInputDecision decision, CancellationToken cancellation);
    Task<string?> TabAsync(AndroidInputDecision decision, CancellationToken cancellation);

    /// <summary>See <see cref="IAndroidInvestigationModes.ShiftTabUnsupportedAsync"/>; sends nothing.</summary>
    Task<string?> ShiftTabUnsupportedAsync(CancellationToken cancellation);
    Task<string?> ShiftTabAsync(AndroidInputDecision decision, CancellationToken cancellation);
    Task<AndroidReopenResult> ReopenAsync(string package, AndroidInputDecision decision, CancellationToken cancellation);

    /// <summary>See <see cref="IAndroidInvestigationModes.RestartAsync"/>.</summary>
    Task<AndroidReopenResult> RestartAsync(string package, AndroidInputDecision decision, CancellationToken cancellation);
    Task<string?> BackAsync(AndroidInputDecision decision, CancellationToken cancellation);

    /// <summary>See <see cref="IAndroidInvestigationModes.FrontTaskAsync"/>; sends nothing.</summary>
    Task<AndroidFrontTask?> FrontTaskAsync(CancellationToken cancellation);
    Task<string?> RestoreAsync(AndroidInputDecision decision);
}

/// <summary>
/// The result of returning to the app: by default opening it again from its launcher entry, or Back where the way and
/// <see cref="ByBack"/> say so. Problem is null when Android accepted the request; Detail states what Android reported,
/// such as bringing the app's existing task to the front.
/// </summary>
internal sealed record AndroidReopenResult(string? Problem, string Detail)
{
    /// <summary>What the recorder did, for markers and the run status.</summary>
    public string Way { get; init; } = "opened the app again from its launcher entry";

    /// <summary>The start of the per-target sentence once the starting screen was confirmed.</summary>
    public string Then { get; init; } = "The app was then opened again from its launcher entry";

    /// <summary>True when the return was made with Back, not the launcher entry.</summary>
    public bool ByBack { get; init; }

    /// <summary>
    /// True when the content shown after the tap matched the screen under test again by its signature, with what changes by
    /// itself left out, so the tap did not leave the screen and no return input was sent.
    /// </summary>
    public bool Same { get; init; }

    /// <summary>
    /// The picker the tap opened and the return cancelled without choosing a value, in words, such as "a date picker";
    /// null when the tap opened no picker. No screen was recorded for it (stage 3a, change 9).
    /// </summary>
    public string? Picker { get; init; }
}

/// <summary>Temporarily changes one known service without changing the other services or the global switch.</summary>
internal sealed partial class AndroidInvestigationModes(IAdb adb, string serial) : IAndroidInvestigationModes
{
    private const string Setting = "enabled_accessibility_services";
    private static readonly TimeSpan CommandLimit = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan LaunchLimit = TimeSpan.FromSeconds(10);
    private string? _original;
    private string? _expected;
    private string? _pending;
    private string? _talkBack;
    private string? _user;

    /// <summary>
    /// Reads the active Android user once. Each command checks it again on the phone before it runs, so input
    /// never goes to another user. Back, Tab and reopening read it themselves: app exploration holds its own
    /// controls, separate from each screen investigation's, and may reopen the app before it has switched TalkBack.
    /// </summary>
    private async Task<bool> UserAsync(CancellationToken cancellation)
    {
        if (_user is not null)
        {
            return true;
        }
        var activeUser = await ShellAsync("am get-current-user", cancellation).ConfigureAwait(false);
        if (activeUser.ExitCode != 0 || !int.TryParse(activeUser.Output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return false;
        }
        _user = id.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    public async Task<string?> SetTalkBackAsync(bool on, CancellationToken cancellation)
    {
        if (!await UserAsync(cancellation).ConfigureAwait(false))
        {
            return "The active Android user could not be verified. No accessibility settings were changed.";
        }
        var current = await ReadAsync(cancellation).ConfigureAwait(false);
        if (current is null || !CompanionApp.IsOn(current))
        {
            return "The enabled accessibility services could not be read with the recorder companion enabled.";
        }
        _expected ??= _original = current;
        if (current != _expected || _pending is not null)
        {
            return "The accessibility service setting changed outside this investigation.";
        }
        var parts = current.Split(':');
        var existing = parts.Where(IsTalkBack).ToArray();
        if (existing.Length > 1)
        {
            return "More than one TalkBack service was enabled; none were changed.";
        }
        if (on == (existing.Length == 1))
        {
            return null;
        }
        _talkBack ??= existing.SingleOrDefault();
        if (on && _talkBack is null)
        {
            var result = await ShellAsync($"cmd package query-services --user {_user} --brief --components -a " +
                "android.accessibilityservice.AccessibilityService -p " + AndroidDeviceChecks.TalkBackPackage, cancellation)
                .ConfigureAwait(false);
            var found = result.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(value => IsTalkBack(value) && Component().IsMatch(value)).Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if (result.ExitCode != 0 || found.Length != 1)
            {
                return "One installed Google TalkBack service could not be identified. No screen-reader substitute was used.";
            }
            _talkBack = found[0];
        }
        var value = string.Join(':', on ? parts.Append(_talkBack!) : parts.Where(part => !IsTalkBack(part)));
        _pending = value; // A cancelled host command might already have written on the phone.
        if (!await ReplaceAsync(current, value, cancellation).ConfigureAwait(false))
        {
            return "The phone did not verify the requested TalkBack mode.";
        }
        _expected = value;
        _pending = null;
        return null;
    }

    public async Task<string?> TabAsync(CancellationToken cancellation)
    {
        if (!await UserAsync(cancellation).ConfigureAwait(false))
        {
            return "The active Android user was not verified for Tab.";
        }
        var result = await ShellAsync($"[ \"$(am get-current-user)\" = '{_user}' ] && input -d 0 keyevent KEYCODE_TAB",
            cancellation).ConfigureAwait(false);
        return result.ExitCode == 0 && string.IsNullOrWhiteSpace(result.Text) ? null : "Android did not confirm the Tab key command.";
    }

    public async Task<string?> ShiftTabUnsupportedAsync(CancellationToken cancellation)
    {
        var result = await ShellAsync("getprop ro.build.version.sdk", cancellation).ConfigureAwait(false);
        var level = result.Output.Trim();
        if (result.ExitCode != 0 || !int.TryParse(level, NumberStyles.None, CultureInfo.InvariantCulture, out var api))
        {
            return "the phone's Android version could not be read, so whether it sends Shift+Tab with the Shift state on the Tab key " +
                "was not known, and it was not sent";
        }
        return api >= 33 ? null : $"the phone's Android (API level {api}) sends a key combination with no Shift state on the Tab key, " +
            "as Android does before Android 13, so Shift+Tab was not sent";
    }

    public async Task<string?> ShiftTabAsync(CancellationToken cancellation)
    {
        if (!await UserAsync(cancellation).ConfigureAwait(false))
        {
            return "The active Android user was not verified for Shift+Tab.";
        }
        var result = await ShellAsync($"[ \"$(am get-current-user)\" = '{_user}' ] && input -d 0 keycombination KEYCODE_SHIFT_LEFT KEYCODE_TAB",
            cancellation).ConfigureAwait(false);
        return result.ExitCode == 0 && string.IsNullOrWhiteSpace(result.Text) ? null : "Android did not confirm the Shift+Tab key command.";
    }

    /// <summary>
    /// Sends Android Back to the active user. App exploration sends it only on an app screen other than home,
    /// because Back can end an app, and checks the screen it lands on.
    /// </summary>
    public async Task<string?> BackAsync(CancellationToken cancellation)
    {
        if (!await UserAsync(cancellation).ConfigureAwait(false))
        {
            return "The active Android user was not verified for Back.";
        }
        var result = await ShellAsync($"[ \"$(am get-current-user)\" = '{_user}' ] && input -d 0 keyevent KEYCODE_BACK",
            cancellation).ConfigureAwait(false);
        return result.ExitCode == 0 && string.IsNullOrWhiteSpace(result.Text) ? null : "Android did not confirm the Back key command.";
    }

    public async Task<AndroidFrontTask?> FrontTaskAsync(CancellationToken cancellation)
    {
        if (!await UserAsync(cancellation).ConfigureAwait(false))
        {
            return null;
        }
        var result = await adb.RunAsync(["-s", serial, "shell", $"[ \"$(am get-current-user)\" = '{_user}' ] && dumpsys activity activities"],
            LaunchLimit, cancellation).ConfigureAwait(false);
        return result.ExitCode == 0 ? AndroidFrontTask.Parse(result.Output) : null;
    }

    /// <summary>
    /// Opens the app again with the same intent a launcher icon sends: the main action, the launcher category,
    /// and a new task that is reset only when the app asks for it. Android brings an existing task to the front
    /// in the state it was last in. Back is not used here, because Back can end an app. The app is not force-stopped here;
    /// only <see cref="RestartAsync"/> does that.
    /// </summary>
    public async Task<AndroidReopenResult> ReopenAsync(string package, CancellationToken cancellation)
    {
        if (!Package().IsMatch(package) || !await UserAsync(cancellation).ConfigureAwait(false))
        {
            return new("The active Android user or the app's package was not verified, so the app was not reopened.", "");
        }
        var check = $"[ \"$(am get-current-user)\" = '{_user}' ] && ";
        var resolved = await ShellAsync(check + $"cmd package resolve-activity --brief --user {_user} " +
            $"-a android.intent.action.MAIN -c android.intent.category.LAUNCHER {package}", cancellation).ConfigureAwait(false);
        var component = resolved.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .LastOrDefault();
        if (resolved.ExitCode != 0 || component is null || !Component().IsMatch(component) ||
            !component.StartsWith(package + "/", StringComparison.Ordinal))
        {
            return new("Android reported no launcher entry for the app, so it could not be opened again the way the apps display opens it.", "");
        }
        var started = await adb.RunAsync(["-s", serial, "shell", check + $"am start --user {_user} -W " +
            $"-a android.intent.action.MAIN -c android.intent.category.LAUNCHER -f 0x10200000 -n '{component}'"],
            LaunchLimit, cancellation).ConfigureAwait(false);
        if (started.ExitCode != 0 || started.Text.Contains("Error", StringComparison.Ordinal))
        {
            return new("Android did not confirm opening the app from its launcher entry.", "");
        }
        var detail = started.Text.Contains("its current task has been brought to the front", StringComparison.Ordinal) ?
            "Android brought the app's existing task to the front." :
            started.Text.Contains("delivered to currently running top-most instance", StringComparison.Ordinal) ?
            "Android delivered the request to the app's existing top activity." :
            "Android started the app's launcher activity; it did not report an existing task.";
        return new(null, detail);
    }

    public async Task<AndroidReopenResult> RestartAsync(string package, CancellationToken cancellation)
    {
        if (!Package().IsMatch(package) || !await UserAsync(cancellation).ConfigureAwait(false))
        {
            return new("The active Android user or the app's package was not verified, so the app was not restarted.", "");
        }
        var stopped = await ShellAsync($"[ \"$(am get-current-user)\" = '{_user}' ] && am force-stop --user {_user} {package}",
            cancellation).ConfigureAwait(false);
        if (stopped.ExitCode != 0 || !string.IsNullOrWhiteSpace(stopped.Text))
        {
            return new("Android did not confirm closing the app fully, so it was not opened again.", "");
        }
        var opened = await ReopenAsync(package, cancellation).ConfigureAwait(false);
        return opened.Problem is not null ? opened with { Problem = "Android closed the app fully, but " +
                char.ToLowerInvariant(opened.Problem[0]) + opened.Problem[1..] } :
            opened with { Detail = "Android closed the app fully and opened it again from its launcher entry." };
    }

    public async Task<string?> RestoreAsync()
    {
        if (_original is null)
        {
            return null;
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var current = await ReadAsync(timeout.Token).ConfigureAwait(false);
            if (current == _original)
            {
                return null;
            }
            if (current is null || (current != _expected && current != _pending))
            {
                return "The original TalkBack setting could not be restored without overwriting a separate change. Check TalkBack on the phone.";
            }
            return await ReplaceAsync(current, _original, timeout.Token).ConfigureAwait(false) ? null :
                "The phone did not verify restoration of the original TalkBack setting. Check TalkBack on the phone.";
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            return "The original TalkBack setting could not be verified after the run. Check TalkBack on the phone.";
        }
    }

    private async Task<string?> ReadAsync(CancellationToken cancellation)
    {
        var result = await ShellAsync($"settings --user {_user} get secure {Setting}", cancellation).ConfigureAwait(false);
        var value = result.Output.Trim();
        return result.ExitCode == 0 && value.Split(':').All(part => Component().IsMatch(part)) ? value : null;
    }

    private async Task<bool> ReplaceAsync(string from, string to, CancellationToken cancellation)
    {
        var result = await ShellAsync($"[ \"$(settings --user {_user} get secure {Setting})\" = '{from}' ] && " +
            $"settings --user {_user} put secure {Setting} '{to}'", cancellation).ConfigureAwait(false);
        return result.ExitCode == 0 && await ReadAsync(cancellation).ConfigureAwait(false) == to;
    }

    private Task<AdbResult> ShellAsync(string command, CancellationToken cancellation) =>
        adb.RunAsync(["-s", serial, "shell", command], CommandLimit, cancellation);

    private static bool IsTalkBack(string value) =>
        value == AndroidDeviceChecks.TalkBackPackage + "/.TalkBackService" ||
        value == AndroidDeviceChecks.TalkBackPackage + "/" + AndroidDeviceChecks.TalkBackPackage + ".TalkBackService";

    [GeneratedRegex(@"\A[A-Za-z0-9._]+/[A-Za-z0-9._$]+\z")]
    private static partial Regex Component();

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z")]
    private static partial Regex Package();
}
