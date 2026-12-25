using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Recorder.Analysis;
using Recorder.Collectors.Android;

namespace Recorder.App;

public partial class AndroidInteractionWindow : Window
{
    private readonly CancellationTokenSource _closed = new();
    private bool _running = true;
    private bool _isClosed;
    private InvestigationReport? _saved;
    private string _savedName = "";
    private string _savedTitle = AndroidInteractionReportDocument.Title;
    private readonly bool _exploreApp;
    private TaskCompletionSource<bool>? _tester;
    private TaskCompletionSource<IReadOnlyList<bool>?>? _permission;

    private const string ReturnHelp =
        "Select after you have put the app back on its home screen. The recorder checks the screen before it continues.";

    public AndroidInteractionWindow(AndroidLivePreviewFrame? frame,
        AndroidLiveTreeSnapshot tree, IPhoneDisplay? display,
        AndroidInteractionExploration? exploration, AndroidInteractionSnapshot? start,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> vision,
        Func<CancellationToken, Task<ProjectDescription?>> description,
        Func<string, bool> marker, Action<Task> track, bool exploreApp = false, AndroidSavedExploration? continuing = null,
        string? saveIn = null, string? lookup = null)
    {
        InitializeComponent();
        _exploreApp = exploreApp;
        RunStatus.Text = "Preparing one screenshot for model discovery.";
        if (exploreApp)
        {
            Title = "App exploration";
            RunStatus.Text = "Preparing to explore the app. The screen it is on now" +
                (start?.App is { } app ? $", \"{AndroidScreenSignature.LabelOf(app)}\"," : "") + " is taken as home.";
            if (continuing is not null)
            {
                RunStatus.Text = $"Preparing to continue the exploration saved at the end of recording {continuing.Recording}. " +
                    "The screens it finished are not tested again; the phone's place is found first, then the next unfinished screen is tested.";
            }
            Report.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, AndroidInteractionReportDocument.ExplorationTitle);
            Report.SetValue(System.Windows.Automation.AutomationProperties.HelpTextProperty,
                "Select text and use Ctrl+C to copy. The summary lists each screen found, the app navigation, then one section per screen with its vision targets and separate swipe, Explore by Touch, Tab, and direct-touch findings.");
            CloseReport.Content = "_Stop exploration";
            CloseReport.SetValue(System.Windows.Automation.AutomationProperties.HelpTextProperty,
                "Stops exploring and shows a report of what was tested so far, marked as stopped manually. Closing the window instead discards the report.");
        }
        // The model's use in this window's run, question by question, as each answer counted it (phase P): each question's
        // own use ends its note in the recording, and the run's total by kind of question is in the report and a last note.
        var spent = new ModelUsageTally();
        string Spent(string kind, ModelUsageTally used)
        {
            var total = used.Total;
            spent.Add(kind, total);
            return "model use: " + total.Words();
        }
        Closed += (_, _) =>
        {
            _isClosed = true;
            Stop();
        };
        ContentRendered += Start;

        async void Start(object? sender, EventArgs args)
        {
            ContentRendered -= Start;
            if (_isClosed)
            {
                return;
            }
            RunStatus.Focus();
            var progress = new Progress<string>(status =>
            {
                if (!_isClosed && _running)
                {
                    ShowStatus(status);
                }
            });
            if (exploreApp)
            {
                await ExploreAsync(progress);
                return;
            }
            var task = RunAsync(progress);
            track(task.ContinueWith(_ => { }, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default));
            try
            {
                var result = await task;
                if (!_isClosed)
                {
                    var created = DateTimeOffset.Now;
                    var composed = AndroidInteractionReportDocument.Compose(result, created);
                    Report.Document = AndroidInteractionReportDocument.Render(composed);
                    _saved = composed;
                    _savedName = $"screen-investigation-{(result.Frame is { } shown ? $"frame-{shown}-" : "")}{created:yyyyMMdd-HHmmss}.docx";
                    SaveReport.IsEnabled = true;
                    ShowStatus(result.Status);
                }
            }
            catch (OperationCanceledException) when (_closed.IsCancellationRequested)
            {
                if (!_isClosed)
                {
                    ShowStatus("Screen investigation was cancelled.");
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("Android screen investigation stopped: {0}", ex.GetType().Name);
                if (!_isClosed)
                {
                    ShowStatus("The screen investigation report could not be completed.");
                }
            }
            finally
            {
                _running = false;
                if (!_isClosed)
                {
                    CloseReport.Content = "_Close report";
                    CloseReport.IsEnabled = true;
                }
            }
        }

        async Task ExploreAsync(IProgress<string> progress)
        {
            // The project's description is what the model reads to understand and name each place (stage 3b). The
            // recording keeps what was given, never the test account's password.
            ProjectDescription? described = null;
            try
            {
                described = await description(_closed.Token);
            }
            catch (OperationCanceledException) when (_closed.IsCancellationRequested)
            {
                throw;
            }
            marker($"Recorder project description for app exploration: {AndroidScreenUnderstandingVision.DescriptionJson(described)}");
            exploration?.UnderstandScreensWith(async (question, token) =>
            {
                var tag = Guid.NewGuid().ToString("N")[..8];
                if (!marker($"Recorder model screen understanding {tag}: started; {question.Place}."))
                {
                    return new("the recording no longer accepts annotations", null);
                }
                var used = new ModelUsageTally();
                try
                {
                    return await AndroidInteractionScan.UnderstandAsync(question, described, vision, progress, token, used).ConfigureAwait(false);
                }
                finally
                {
                    marker($"Recorder model screen understanding {tag}: ended; {Spent("screen understanding", used)}.");
                }
            });
            // At every placement decision in the app, the model is asked where the phone is (step 3 part 4c).
            exploration?.PlaceScreensWith(async (question, token) =>
            {
                var tag = Guid.NewGuid().ToString("N")[..8];
                if (!marker($"Recorder model placement question {tag}: started; {question.Candidates.Count} known places."))
                {
                    return new("the recording no longer accepts annotations", null);
                }
                var used = new ModelUsageTally();
                try
                {
                    return await AndroidInteractionScan.PlaceAsync(question, described, vision, progress, token, used).ConfigureAwait(false);
                }
                finally
                {
                    marker($"Recorder model placement question {tag}: ended; {Spent("placement", used)}.");
                }
            });
            // When a route's control is not in the tree after its screen was brought back, the model is asked where it is.
            exploration?.FindControlsWith(async (question, token) =>
            {
                var tag = Guid.NewGuid().ToString("N")[..8];
                if (!marker($"Recorder model route control question {tag}: started; {question.Place}."))
                {
                    return new("the recording no longer accepts annotations", null);
                }
                var used = new ModelUsageTally();
                try
                {
                    return await AndroidInteractionScan.FindControlAsync(question, described, vision, progress, token, used).ConfigureAwait(false);
                }
                finally
                {
                    marker($"Recorder model route control question {tag}: ended; {Spent("route control", used)}.");
                }
            });
            // Before an area that changed by itself is named a slide show, the model is asked what it is.
            exploration?.JudgeMovingWith(async (question, token) =>
            {
                var tag = Guid.NewGuid().ToString("N")[..8];
                if (!marker($"Recorder model moving content question {tag}: started; {question.Place}."))
                {
                    return new("the recording no longer accepts annotations", null);
                }
                var used = new ModelUsageTally();
                try
                {
                    return await AndroidInteractionScan.JudgeMovingAsync(question, described, vision, progress, token, used).ConfigureAwait(false);
                }
                finally
                {
                    marker($"Recorder model moving content question {tag}: ended; {Spent("moving content", used)}.");
                }
            });
            // When a screen's focus order departs from its visual order, the model is asked whether each departure harms meaning.
            exploration?.JudgeFocusWith(async (question, token) =>
            {
                var tag = Guid.NewGuid().ToString("N")[..8];
                if (!marker($"Recorder model focus order question {tag}: started; {question.Place}."))
                {
                    return new("the recording no longer accepts annotations", null);
                }
                var used = new ModelUsageTally();
                try
                {
                    return await AndroidInteractionScan.JudgeFocusAsync(question, described, vision, progress, token, used).ConfigureAwait(false);
                }
                finally
                {
                    marker($"Recorder model focus order question {tag}: ended; {Spent("focus order", used)}.");
                }
            });
            // When a tap opens a window the tree does not show to be a picker, the model is asked whether it is one (stage 3a).
            exploration?.JudgePickerWith(async (question, token) =>
            {
                var tag = Guid.NewGuid().ToString("N")[..8];
                if (!marker($"Recorder model picker question {tag}: started; {question.Place}."))
                {
                    return new("the recording no longer accepts annotations", null);
                }
                var used = new ModelUsageTally();
                try
                {
                    return await AndroidInteractionScan.JudgePickerAsync(question, described, vision, progress, token, used).ConfigureAwait(false);
                }
                finally
                {
                    marker($"Recorder model picker question {tag}: ended; {Spent("picker", used)}.");
                }
            });
            // While a screen is mapped, the model is asked whether its list keeps loading more (stage 3, step 3).
            exploration?.AskAboutListsWith(async (question, token) =>
            {
                var tag = Guid.NewGuid().ToString("N")[..8];
                if (!marker($"Recorder model list question {tag}: started; {question.Views} segment pictures."))
                {
                    return new("the recording no longer accepts annotations", null);
                }
                var used = new ModelUsageTally();
                try
                {
                    return await AndroidInteractionScan.AskListAsync(question, vision, progress, token, used).ConfigureAwait(false);
                }
                finally
                {
                    marker($"Recorder model list question {tag}: ended; {Spent("list", used)}.");
                }
            });
            var task = exploration is null
                ? Task.FromResult(new AndroidAppExplorationReport("No live app viewport was available. No input was sent.", null, [], null))
                : exploration.ExploreAppAsync(start, (snapshot, token) => DiscoverAsync(snapshot, progress, token), RematchAsync, AskTesterAsync, marker, progress, _closed.Token,
                    continuing, saveIn, AskPermissionAsync);
            track(task.ContinueWith(_ => { }, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default));
            try
            {
                var result = await task;
                if (!_isClosed)
                {
                    var created = DateTimeOffset.Now;
                    var composed = AndroidInteractionReportDocument.ComposeExploration(result, created, described, lookup, spent.RunWords());
                    Report.Document = AndroidInteractionReportDocument.Render(composed);
                    _saved = composed;
                    _savedTitle = AndroidInteractionReportDocument.ExplorationTitle;
                    _savedName = $"app-exploration-{created:yyyyMMdd-HHmmss}.docx";
                    SaveReport.IsEnabled = true;
                    ShowStatus(result.Status);
                }
            }
            catch (OperationCanceledException) when (_closed.IsCancellationRequested)
            {
                if (!_isClosed)
                {
                    ShowStatus("App exploration was cancelled.");
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("Android app exploration stopped: {0}", ex.GetType().Name);
                // The recording says what the error was, so a report that could not be made can be diagnosed from it.
                marker($"Recorder app exploration report: could not be completed: {AndroidInteractionExploration.FailureWords(ex)}");
                if (!_isClosed)
                {
                    ShowStatus("The app exploration report could not be completed.");
                }
            }
            finally
            {
                marker($"Recorder model use in this exploration: {spent.RunWords()}");
                _running = false;
                if (!_isClosed)
                {
                    HideTesterPrompt();
                    CloseReport.Content = "_Close report";
                    CloseReport.IsEnabled = true;
                }
            }
        }

        // One model read per screen, on the screen's own frame, then the same tree matching as a single investigation.
        async Task<AndroidScreenDiscovery> DiscoverAsync(AndroidInteractionSnapshot snapshot, IProgress<string> progress, CancellationToken token)
        {
            if (snapshot.Frame is not { } shown)
            {
                return new(null, null, "Visual discovery not assessed. No recorded phone screenshot was available.");
            }
            var tag = Guid.NewGuid().ToString("N")[..8];
            if (!marker($"Recorder model discovery {tag}: started; frame {shown.Sequence}."))
            {
                return new(null, null, "Visual discovery not assessed. The recording no longer accepts annotations.");
            }
            AndroidModelDiscoveryReport discovered;
            var used = new ModelUsageTally();
            try
            {
                discovered = await AndroidInteractionScan.ReadAsync(shown, vision, progress, token, used).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (discovered.Proposals is { } modelProposals)
                {
                    var matching = await Task.Run(() => AndroidProposalTreeMatching.Compare(shown, snapshot.Tree, display, modelProposals, token), token)
                        .ConfigureAwait(false);
                    discovered = discovered with { ScreenSize = (shown.Width, shown.Height), Tree = matching };
                }
            }
            finally
            {
                marker($"Recorder model discovery {tag}: ended; frame {shown.Sequence}; {Spent("discovery", used)}.");
            }
            return new(discovered.Proposals, discovered.Tree, discovered.Proposals is null ? discovered.Status : null)
            {
                Detail = discovered
            };
        }

        // A later visit matches the first visit's proposals against the fresh tree; the model is not asked again.
        Task<AndroidProposalTreeReport?> RematchAsync(AndroidInteractionSnapshot snapshot,
            IReadOnlyList<AndroidVisionProposal> proposals, CancellationToken token) =>
            snapshot.Frame is not { } shown
                ? Task.FromResult<AndroidProposalTreeReport?>(null)
                : Task.Run<AndroidProposalTreeReport?>(() => AndroidProposalTreeMatching.Compare(shown, snapshot.Tree, display, proposals, token), token);

        async Task<AndroidModelDiscoveryReport> RunAsync(IProgress<string> progress)
        {
            if (frame is null)
            {
                return new("Visual discovery not assessed. No recorded phone screenshot was available.");
            }
            var tag = Guid.NewGuid().ToString("N")[..8];
            if (!marker($"Recorder model discovery {tag}: started; frame {frame.Sequence}."))
            {
                return new("Visual discovery not assessed. The recording no longer accepts annotations.");
            }
            var token = _closed.Token;
            AndroidModelDiscoveryReport discovered;
            var used = new ModelUsageTally();
            try
            {
                discovered = await AndroidInteractionScan.ReadAsync(frame, vision, progress, token, used).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (discovered.Proposals is { } modelProposals)
                {
                    progress.Report("Comparing the model's proposals with the starting Android accessibility tree.");
                    var matching = await Task.Run(() => AndroidProposalTreeMatching.Compare(frame, tree, display, modelProposals, token), token)
                        .ConfigureAwait(false);
                    discovered = discovered with { ScreenSize = (frame.Width, frame.Height), Tree = matching };
                }
            }
            finally
            {
                marker($"Recorder model discovery {tag}: ended; frame {frame.Sequence}; {Spent("discovery", used)}.");
            }
            if (discovered.Proposals is not { Count: > 0 } proposals)
            {
                return discovered with { InputUnavailable = "No model proposals were available. No phone input was sent." };
            }
            if (exploration is null || start is null || discovered.Tree is not { } match)
            {
                return discovered with { InputUnavailable = "The starting app viewport was not available for input testing. No phone input was sent." };
            }
            var plan = AndroidProposalInputPlan.Build(start, proposals, match);
            if (plan.Candidates.Count == 0)
            {
                return discovered with { InputUnavailable = plan.Coverage + " No phone input was sent." };
            }
            var input = await exploration.InvestigateProposalsAsync(start, plan, marker, progress, token).ConfigureAwait(false);
            return discovered with { Status = input.Status, Input = input };
        }
    }

    internal void Stop()
    {
        _closed.Cancel();
        _tester?.TrySetResult(false);
        _permission?.TrySetResult(null);
    }

    // Shows the request on the window and waits for Continue. Stop exploration or closing the window ends it.
    private Task<bool> AskTesterAsync(string message, CancellationToken token)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = token.Register(() => answer.TrySetResult(false));
        _ = answer.Task.ContinueWith(_ => registration.Dispose(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_isClosed || token.IsCancellationRequested)
            {
                answer.TrySetResult(false);
                return;
            }
            _tester = answer;
            TesterMessage.Text = message;
            AutomationProperties.SetHelpText(TesterContinue, ReturnHelp);
            TesterPrompt.Visibility = Visibility.Visible;
            TesterContinue.IsEnabled = true;
            TesterContinue.Focus();
            var peer = UIElementAutomationPeer.FromElement(TesterMessage) ?? UIElementAutomationPeer.CreatePeerForElement(TesterMessage);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }));
        return answer.Task;
    }

    // Shows the request with one check box for each control listed, all unchecked, and waits for Continue, which gives
    // the boxes checked. Stop exploration or closing the window gives null, which ends the exploration.
    private Task<IReadOnlyList<bool>?> AskPermissionAsync(string message, IReadOnlyList<string> items, CancellationToken token)
    {
        var answer = new TaskCompletionSource<IReadOnlyList<bool>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = token.Register(() => answer.TrySetResult(null));
        _ = answer.Task.ContinueWith(_ => registration.Dispose(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_isClosed || token.IsCancellationRequested)
            {
                answer.TrySetResult(null);
                return;
            }
            _permission = answer;
            TesterMessage.Text = message;
            TesterChoices.Children.Clear();
            foreach (var item in items)
            {
                TesterChoices.Children.Add(new CheckBox
                {
                    Content = new TextBlock { Text = item, TextWrapping = TextWrapping.Wrap },
                    MinHeight = 32, Margin = new Thickness(0, 2, 0, 2), VerticalContentAlignment = VerticalAlignment.Center,
                    IsChecked = false
                });
            }
            TesterChoices.Visibility = Visibility.Visible;
            AutomationProperties.SetHelpText(TesterContinue,
                "Select to let the recorder tap the controls checked. A control left unchecked is not tapped.");
            TesterPrompt.Visibility = Visibility.Visible;
            TesterContinue.IsEnabled = true;
            TesterChoices.Children.OfType<CheckBox>().FirstOrDefault()?.Focus();
            var peer = UIElementAutomationPeer.FromElement(TesterMessage) ?? UIElementAutomationPeer.CreatePeerForElement(TesterMessage);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }));
        return answer.Task;
    }

    private void TesterContinue_Click(object sender, RoutedEventArgs e)
    {
        var answer = _tester;
        var permission = _permission;
        var checks = TesterChoices.Children.OfType<CheckBox>().Select(box => box.IsChecked == true).ToArray();
        HideTesterPrompt();
        RunStatus.Focus();
        answer?.TrySetResult(true);
        permission?.TrySetResult(checks);
    }

    private void HideTesterPrompt()
    {
        _tester = null;
        _permission = null;
        TesterChoices.Children.Clear();
        TesterChoices.Visibility = Visibility.Collapsed;
        TesterPrompt.Visibility = Visibility.Collapsed;
        TesterMessage.Text = "";
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            Stop();
            CloseReport.IsEnabled = false;
            ShowStatus(_exploreApp ? "Stopping app exploration. The report will cover what was tested so far." :
                "Stopping screen investigation. The report will cover what was tested so far.");
        }
        else
        {
            Close();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saved is not { } report)
        {
            return;
        }
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var folder = Path.Combine(documents, "Windows A11y Recorder");
        var dialog = new SaveFileDialog
        {
            Title = _exploreApp ? "Save the app exploration report" : "Save the screen investigation report",
            Filter = "Word document (*.docx)|*.docx",
            DefaultExt = ".docx",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = _savedName,
            InitialDirectory = Directory.Exists(folder) ? folder : documents
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        try
        {
            File.WriteAllBytes(dialog.FileName, AndroidInteractionReportDocument.Word(report, _savedTitle));
            ShowStatus($"Report saved to {dialog.FileName}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("The Android investigation report could not be saved: {0}", ex.GetType().Name);
            ShowStatus($"The report could not be saved. {ex.Message}");
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (SaveReport.IsEnabled)
            {
                Save_Click(sender, e);
            }
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close_Click(sender, e);
        }
    }

    private void Report_PreviewExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command != ApplicationCommands.Copy)
        {
            return;
        }
        // Copy selected text and captions without adding screenshots to the clipboard.
        e.Handled = true;
        var text = Report.Selection.Text;
        if (!string.IsNullOrEmpty(text))
        {
            try
            {
                Clipboard.SetText(text);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Trace.TraceWarning("The clipboard was unavailable when copying the Android investigation report.");
            }
        }
    }

    private void ShowStatus(string text)
    {
        RunStatus.Text = text;
        var peer = UIElementAutomationPeer.FromElement(RunStatus) ?? UIElementAutomationPeer.CreatePeerForElement(RunStatus);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
