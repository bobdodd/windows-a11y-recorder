using System.Windows;
using Recorder.Analysis;
using Recorder.Collectors.Android;
using Recorder.Coordinator;

namespace Recorder.App;

public partial class MainWindow
{
    private AndroidLivePreview? _androidLivePreview;
    private AndroidLiveTree? _androidLiveTree;
    private IPhoneDisplay? _androidLiveDisplay;
    private AndroidInteractionExploration? _androidInteractionExploration;
    private Guid? _androidInvestigationProject;
    private AndroidLivePreviewWindow? _androidLivePreviewWindow;
    private Task _androidExplorationCompletion = Task.CompletedTask;

    private void EnableAndroidLivePreview()
    {
        var available = _androidLivePreview is not null;
        AndroidLivePreviewMenuItem.IsEnabled = available;
        AndroidLivePreviewButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task CloseAndroidLivePreviewAsync()
    {
        _androidLivePreview = null;
        _androidLiveTree = null;
        _androidLiveDisplay = null;
        _androidInteractionExploration = null;
        _androidInvestigationProject = null;
        AndroidLivePreviewMenuItem.IsEnabled = false;
        AndroidLivePreviewButton.Visibility = Visibility.Collapsed;
        _androidLivePreviewWindow?.StopExploration();
        _androidLivePreviewWindow?.Close();
        var completion = _androidExplorationCompletion;
        _androidExplorationCompletion = Task.CompletedTask;
        if (!await AndroidExplorationEnd.EndedWithinAsync(completion, AndroidExplorationEnd.Grace))
        {
            // Stop is heeded at the exploration's next check; one held up there must not hold up stopping the recording.
            _coordinator?.AddExplorerNote(
                $"Exploration had not ended {AndroidExplorationEnd.Grace.TotalSeconds:0} s after Stop; the recording stopped without waiting for it.");
        }
    }

    private void AndroidLivePreview_Click(object sender, RoutedEventArgs e)
    {
        if (_transitioning || _coordinator?.State != RecordingSessionState.Recording ||
            _androidLivePreview is not { } preview || _androidLiveTree is not { } tree)
        {
            return;
        }

        if (_androidLivePreviewWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }
            open.Activate();
            return;
        }

        var coordinator = _coordinator;
        var window = new AndroidLivePreviewWindow(preview, tree, _androidLiveDisplay, _androidInteractionExploration,
            InvestigationVisionProfileAsync, InvestigationDescriptionAsync,
            // The explorer's notes go on its own channel, so the Markers lane keeps the tester's markers only.
            coordinator.AddExplorerNote, () => coordinator.GetStatus().SessionDirectory,
            cancellation => InvestigationRecordingsAsync(coordinator.GetStatus().SessionDirectory, cancellation), task =>
        {
            // If the preview was just reopened, keep waiting for any previous
            // scan's cancellation and end marker as well.
            _androidExplorationCompletion = _androidExplorationCompletion.IsCompleted
                ? task : Task.WhenAll(_androidExplorationCompletion, task);
        }) { Owner = this };
        _androidLivePreviewWindow = window;
        window.Closed += (_, _) =>
        {
            _androidLivePreviewWindow = null;
            if (_androidLivePreview is not null && !_transitioning && IsVisible)
            {
                Activate();
                if (AndroidLivePreviewButton.IsVisible)
                {
                    AndroidLivePreviewButton.Focus();
                }
                else
                {
                    SettingsToggle.Focus();
                }
            }
        };
        window.Show();
    }

    /// <summary>
    /// The project's longest toast wait before a direct tap; with no project, or when the project's settings cannot be
    /// read, the default.
    /// </summary>
    private async Task<TimeSpan?> ToastWaitCapAsync(CancellationToken cancellation)
    {
        var project = _androidInvestigationProject;
        var catalog = AnalysisCatalogOrNull;
        try
        {
            var models = project is { } id && catalog is not null
                ? await catalog.ProjectModelsAsync(id, cancellation).ConfigureAwait(false) : null;
            return TimeSpan.FromSeconds(models?.LiveToastWaitCap ?? ProjectModels.DefaultLiveToastWaitCap);
        }
        catch (Exception ex) when (!cancellation.IsCancellationRequested &&
            ex is Npgsql.NpgsqlException or System.IO.IOException or InvalidOperationException or TimeoutException)
        {
            return TimeSpan.FromSeconds(ProjectModels.DefaultLiveToastWaitCap);
        }
    }

    /// <summary>
    /// The folders of the investigation project's recordings, in the order they were made, for Explore app to carry the
    /// project's exploration on from the newest that saved one. Each recording's folder is named by its session key in the
    /// recordings' folder, which holds the recording in progress. A recording outside a project, or a catalog that cannot
    /// be read, gives the reason instead, so nothing is carried on by guess.
    /// </summary>
    private async Task<(IReadOnlyList<string> Recordings, string? Problem, string? Project)> InvestigationRecordingsAsync(string? recording,
        CancellationToken cancellation)
    {
        var project = _androidInvestigationProject;
        var catalog = AnalysisCatalogOrNull;
        if (project is not { } id)
        {
            return ([], "this recording is not in a project, so there is no project exploration to carry on", null);
        }
        if (catalog is null)
        {
            return ([], "the recordings catalog is not available", null);
        }
        if (recording is null || System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(recording)))
            is not { } folder)
        {
            return ([], "no recording is in progress", null);
        }
        try
        {
            return await catalog.ProjectAsync(id, cancellation).ConfigureAwait(false) is { } found
                ? (found.Recordings.Select(entry => System.IO.Path.Combine(folder, entry.SessionKey)).ToArray(), null, found.Name)
                : ([], "the project is not in the catalog", null);
        }
        catch (Exception ex) when (!cancellation.IsCancellationRequested &&
            ex is Npgsql.NpgsqlException or System.IO.IOException or InvalidOperationException or TimeoutException)
        {
            return ([], $"the catalog could not be read ({ex.GetType().Name})", null);
        }
    }

    /// <summary>
    /// The project's description, which the model reads to understand and name each place an exploration finds (stage 3b);
    /// null with no project, or when the project's settings cannot be read.
    /// </summary>
    private async Task<ProjectDescription?> InvestigationDescriptionAsync(CancellationToken cancellation)
    {
        var project = _androidInvestigationProject;
        var catalog = AnalysisCatalogOrNull;
        try
        {
            return project is { } id && catalog is not null
                ? await catalog.ProjectDescriptionAsync(id, cancellation).ConfigureAwait(false) : null;
        }
        catch (Exception ex) when (!cancellation.IsCancellationRequested &&
            ex is Npgsql.NpgsqlException or System.IO.IOException or InvalidOperationException or TimeoutException)
        {
            return null;
        }
    }

    private Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)> InvestigationVisionProfileAsync(
        CancellationToken cancellation)
    {
        var settings = _analysisSettings;
        var project = _androidInvestigationProject;
        var catalog = AnalysisCatalogOrNull;
        return ReadProfileAsync();

        async Task<(ModelProfile?, LocalServerSettings?, string?, int, int)> ReadProfileAsync()
        {
            var models = project is { } id && catalog is not null
                ? await catalog.ProjectModelsAsync(id, cancellation).ConfigureAwait(false) : null;
            var (profile, problem) = AndroidInteractionVision.SelectProfile(models, settings);
            // The caps come from the project's settings, as the model does; with no project, the defaults.
            return (profile, settings.LocalServer, problem, models?.LiveTargetCap ?? ProjectModels.DefaultLiveTargetCap,
                models?.LiveAnswerCap ?? ProjectModels.DefaultLiveAnswerCap);
        }
    }
}
