using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Recorder.Analysis;
using Recorder.Collectors.Android;

namespace Recorder.App;

internal sealed record AndroidModelDiscoveryReport(string Status, string? Model = null, ulong? Frame = null,
    byte[]? InputPng = null, IReadOnlyList<AndroidVisionProposal>? Proposals = null)
{
    public (int Width, int Height) ScreenSize { get; init; }
    public AndroidProposalTreeReport? Tree { get; init; }
    public AndroidInvestigationReport? Input { get; init; }
    public string? InputUnavailable { get; init; }
}

internal static class AndroidInteractionScan
{
    private static readonly TimeSpan VisionBudget = TimeSpan.FromSeconds(55);

    public static async Task<AndroidModelDiscoveryReport> ReadAsync(AndroidLivePreviewFrame source,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string> progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        if (source.Width <= 0 || source.Height <= 0 ||
            source.Rgb.Length % 3 != 0 || (long)source.Width * source.Height != source.Rgb.Length / 3)
        {
            return new("Visual discovery not assessed. The recorded screenshot could not be read.");
        }

        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(VisionBudget);
        try
        {
            var (profile, server, problem, targetCap, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return Unavailable(problem ?? "No model is selected for complex vision-based checks.");
            }
            model = profile.Name;
            progress.Report($"Reading one Android app screenshot with the complex vision model, {model}.");
            // Each ask, the first and any asked again after an answer out of form, has the whole budget (L50).
            return await Task.Run(() => ProposeAsync(source, profile, server, targetCap, answerCap, () => timeout.CancelAfter(VisionBudget),
                    timeout.Token, usage), timeout.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return Unavailable($"The image model did not finish within {VisionBudget.TotalSeconds:0} seconds.");
        }
        catch (ModelServerBusyException)
        {
            return Unavailable("The recorder's local model server is in use by analysis. It was not interrupted.");
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return Unavailable("The selected image model could not be used. Check the project's vision model settings and availability.");
        }

        AndroidModelDiscoveryReport Unavailable(string reason) =>
            new($"Visual discovery not assessed. {reason}", model, source.Sequence);
    }

    private static async Task<AndroidModelDiscoveryReport> ProposeAsync(
        AndroidLivePreviewFrame source, ModelProfile profile, LocalServerSettings? server, int targetCap, int answerCap, Action restart,
        CancellationToken token, ModelUsageTally? usage = null)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
        // Use the same managed server lifetime as analysis. Never take over its
        // server or evict its loaded model to run a live scan.
        await using var host = profile.Local is null ? null :
            new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
        if (host is not null)
        {
            await host.EnsureStartedAsync(token).ConfigureAwait(false);
            await endpoint.LoadAsync(profile, token).ConfigureAwait(false);
        }
        var picture = Encode(source);
        var asks = 0;
        var rejected = new List<string>();
        var reply = await AndroidAnswerForm.AskAsync(async (question, ct) =>
        {
            if (asks++ > 0)
            {
                restart();
            }
            var body = AndroidInteractionVision.Build(profile, picture, targetCap, question.Correction?.Content, question.Correction?.Problem,
                cached: true);
            var answer = await endpoint.CompleteAsync(profile, body,
                content => content.Length > answerCap ? $"The control list was longer than the project's answer cap of {answerCap:N0} characters." : null,
                ct).ConfigureAwait(false);
            usage?.Add(answer, profile);
            ct.ThrowIfCancellationRequested();
            var tooLong = (answer.Content is { } text && text.Length > answerCap) || answer.StoppedBecause is not null;
            if (!AndroidInteractionVision.Usable(answer, answerCap))
            {
                return new AndroidProposalReply("its answer was empty, cut off, refused, or longer than the project's answer cap") { TooLong = tooLong };
            }
            var (proposals, problem) = AndroidVisionProposals.Read(answer.Content!, targetCap);
            return new AndroidProposalReply(problem) { Proposals = proposals, Content = answer.Content, Malformed = proposals is null };
        }, new AndroidProposalQuestion(), (_, problem) => rejected.Add(problem), token).ConfigureAwait(false);
        var proposals = reply.Proposals;
        var askedAgain = string.Concat(rejected.Select(problem =>
            $" An answer from the model was not used because {problem}, so it was asked again with that answer and the fault named."));
        var status = proposals is null ? "Visual discovery not assessed. The model did not return a usable proposal list" +
                (reply.Malformed ? $": {reply.Problem}." : ".") + askedAgain +
                (reply.TooLong ? $" Its answer was longer than the project's answer cap of {answerCap:N0} characters, " +
                    "set in the project's settings." : "") :
            $"The model returned {proposals.Count} screenshot {(proposals.Count == 1 ? "proposal" : "proposals")}." + askedAgain +
            (proposals.Count == targetCap ? $" That is the project's target cap of {targetCap}, set in the project's settings, so the " +
                "screen may have more targets than were tested." : "");
        return new(status, profile.Name, source.Sequence, picture, proposals);
    }

    /// <summary>
    /// Asks the complex vision model whether a list keeps loading more, shown its segment pictures (stage 3, step 3). Any
    /// failure is an answer with a problem, so mapping goes on without the model's view.
    /// </summary>
    public static async Task<AndroidListAnswer> AskListAsync(AndroidListQuestion question,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string>? progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(VisionBudget);
        try
        {
            var (profile, server, problem, _, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return new((problem ?? "No model is selected for complex vision-based checks.").TrimEnd('.'), null);
            }
            model = profile.Name;
            progress?.Report($"Asking the complex vision model, {model}, whether the list keeps loading more, from {question.Views} segment pictures.");
            return await Task.Run(async () =>
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
                await using var host = profile.Local is null ? null :
                    new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
                if (host is not null)
                {
                    await host.EnsureStartedAsync(timeout.Token).ConfigureAwait(false);
                    await endpoint.LoadAsync(profile, timeout.Token).ConfigureAwait(false);
                }
                var body = AndroidListVision.Build(profile, Encode(question.Sheet), question.Views, question.Columns,
                    AndroidListAnswer.KindLimit, AndroidListAnswer.WordsLimit, question.Correction?.Content, question.Correction?.Problem, cached: true);
                var answer = await endpoint.CompleteAsync(profile, body,
                    content => content.Length > answerCap ? $"The answer was longer than the project's answer cap of {answerCap:N0} characters." : null,
                    timeout.Token).ConfigureAwait(false);
                usage?.Add(answer, profile);
                timeout.Token.ThrowIfCancellationRequested();
                return AndroidInteractionVision.Usable(answer, answerCap) ? AndroidListAnswer.Parse(answer.Content!, profile.Name) :
                    new AndroidListAnswer("its answer was empty, cut off, refused, or longer than the project's answer cap", profile.Name);
            }, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new($"the model did not finish within {VisionBudget.TotalSeconds:0} seconds", model);
        }
        catch (ModelServerBusyException)
        {
            return new("the recorder's local model server was in use by analysis, and was not interrupted", model);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return new("the selected image model could not be used; check the project's vision model settings and availability", model);
        }
    }

    /// <summary>
    /// Asks the complex vision model to understand and name a new screen or overlay (stage 3b, changes 2 and 3), with the
    /// project's description. Any failure is an answer with a problem, so the place keeps its number alone and exploration
    /// goes on.
    /// </summary>
    public static async Task<AndroidUnderstandingAnswer> UnderstandAsync(AndroidUnderstandingQuestion question, ProjectDescription? description,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string>? progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        // No time limit of its own: the answer is long, and the model reads several pictures; Stop ends the question.
        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var (profile, server, problem, _, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return new((problem ?? "No model is selected for complex vision-based checks.").TrimEnd('.'), null);
            }
            model = profile.Name;
            progress?.Report($"Asking the complex vision model, {model}, to understand and name {question.Place}.");
            return await Task.Run(async () =>
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
                await using var host = profile.Local is null ? null :
                    new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
                if (host is not null)
                {
                    await host.EnsureStartedAsync(timeout.Token).ConfigureAwait(false);
                    await endpoint.LoadAsync(profile, timeout.Token).ConfigureAwait(false);
                }
                var limits = new AndroidScreenUnderstandingVision.Limits(AndroidScreenUnderstanding.NameLimit, AndroidScreenUnderstanding.OverLimit,
                    AndroidScreenUnderstanding.PurposeLimit, AndroidScreenUnderstanding.PartLimit, AndroidScreenUnderstanding.PartWordsLimit,
                    AndroidScreenUnderstanding.RoleLimit, AndroidScreenUnderstanding.StateLimit, AndroidScreenUnderstanding.FactLimit,
                    AndroidScreenUnderstanding.ValueLimit, AndroidScreenUnderstanding.SeenLimit, AndroidScreenUnderstanding.OpensLimit,
                    AndroidScreenUnderstanding.OpensWordsLimit, AndroidScreenUnderstanding.UnexposedLimit, AndroidScreenUnderstanding.UnexposedWordsLimit);
                var repeated = question.Repeated is var (name, place, theirs) ? (name, place, theirs.ToJson()) : ((string, string, string)?)null;
                var body = AndroidScreenUnderstandingVision.Build(profile, description, question.Place, question.Tree, AndroidScreenBrief.FlagKey,
                    question.Titles, question.Reached, question.NamesUsed, [.. question.Pictures.Select(Encode)], AndroidScreenUnderstanding.Kinds,
                    limits, repeated, question.Correction?.Content, question.Correction?.Problem, cached: true);
                var sent = ChatRequest.Sha256(body);
                var answer = await endpoint.CompleteAsync(profile, body,
                    content => content.Length > answerCap ? $"The answer was longer than the project's answer cap of {answerCap:N0} characters." : null,
                    timeout.Token).ConfigureAwait(false);
                usage?.Add(answer, profile);
                timeout.Token.ThrowIfCancellationRequested();
                if (!AndroidInteractionVision.Usable(answer, answerCap))
                {
                    return new AndroidUnderstandingAnswer("its answer was empty, cut off, refused, or longer than the project's answer cap", profile.Name)
                        { Content = answer.Content, Request = sent };
                }
                var (understanding, why) = AndroidScreenUnderstanding.Parse(answer.Content!, question.Pictures.Count);
                return new AndroidUnderstandingAnswer(why, profile.Name)
                    { Understanding = understanding, Content = answer.Content, Request = sent, Malformed = understanding is null };
            }, timeout.Token).ConfigureAwait(false);
        }
        catch (ModelServerBusyException)
        {
            return new("the recorder's local model server was in use by analysis, and was not interrupted", model);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return new("the selected image model could not be used; check the project's vision model settings and availability", model);
        }
    }

    private static readonly AndroidPlacementVision.Limits PlacementLimits = new(AndroidPlacementModelAnswer.OverlayLimit,
        AndroidPlacementModelAnswer.OverlayWordsLimit, AndroidPlacementModelAnswer.StateLimit, AndroidPlacementModelAnswer.FactLimit,
        AndroidPlacementModelAnswer.ValueLimit, AndroidPlacementModelAnswer.DiffersLimit, AndroidPlacementModelAnswer.EvidenceLimit,
        AndroidPlacementModelAnswer.IndicatorLimit, AndroidPlacementModelAnswer.LayerLimit, AndroidPlacementModelAnswer.LayerWordsLimit,
        AndroidPlacementModelAnswer.DrawingAreaLimit, AndroidPlacementModelAnswer.DrawingAreaWordsLimit);

    /// <summary>
    /// Asks the complex vision model where the phone is (step 3 part 4c): the app's part of the screen now, its tree, the
    /// windows and titles, and every known place with its name, description and reference picture, with the project's
    /// description. Any failure is a reply with a problem, so the tree channel decides and exploration goes on.
    /// </summary>
    public static async Task<AndroidPlacementModelReply> PlaceAsync(AndroidPlacementQuestion question, ProjectDescription? description,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string>? progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        // No time limit of its own: the model reads several pictures; Stop ends the question.
        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var (profile, server, problem, _, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return new((problem ?? "No model is selected for complex vision-based checks.").TrimEnd('.'), null);
            }
            model = profile.Name;
            progress?.Report($"Asking the complex vision model, {model}, where the phone is.");
            return await Task.Run(async () =>
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
                await using var host = profile.Local is null ? null :
                    new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
                if (host is not null)
                {
                    await host.EnsureStartedAsync(timeout.Token).ConfigureAwait(false);
                    await endpoint.LoadAsync(profile, timeout.Token).ConfigureAwait(false);
                }
                var request = AndroidPlacementVision.Request(description, Encode(question.Picture), question.Tree, AndroidScreenBrief.FlagKey,
                    question.Windows, question.Titles,
                    [.. question.Candidates.Select(candidate => new AndroidPlacementVision.Place(candidate.Number, candidate.Held, candidate.Name,
                        candidate.Understanding?.DescriptionJson(), candidate.Picture is null ? null : Encode(candidate.Picture), candidate.PictureFacts))],
                    AndroidPlacementModelAnswer.Answers, AndroidPlacementModelAnswer.NewKinds, AndroidPlacementModelAnswer.Confidences,
                    AndroidPlacementModelAnswer.Waits, PlacementLimits, question.Correction?.Content, question.Correction?.Problem, cached: true);
                var body = AndroidPlacementVision.Build(profile, request, AndroidPlacementModelAnswer.Answers, AndroidPlacementModelAnswer.NewKinds,
                    AndroidPlacementModelAnswer.Confidences, AndroidPlacementModelAnswer.Waits);
                var sent = ChatRequest.Sha256(body);
                var asked = AndroidPlacementVision.QuestionSha256(request);
                var answer = await endpoint.CompleteAsync(profile, body,
                    content => content.Length > answerCap ? $"The answer was longer than the project's answer cap of {answerCap:N0} characters." : null,
                    timeout.Token).ConfigureAwait(false);
                usage?.Add(answer, profile);
                timeout.Token.ThrowIfCancellationRequested();
                if (!AndroidInteractionVision.Usable(answer, answerCap))
                {
                    return new AndroidPlacementModelReply("its answer was empty, cut off, refused, or longer than the project's answer cap", profile.Name)
                        { Content = answer.Content, Request = sent, Question = asked };
                }
                // Asked in the caching order, so the answer also carries the model's reading of the place.
                var (placed, why) = AndroidPlacementModelAnswer.Parse(answer.Content!, question.Numbers, layers: true);
                return new AndroidPlacementModelReply(why, profile.Name)
                    { Answer = placed, Content = answer.Content, Request = sent, Question = asked, Malformed = placed is null };
            }, timeout.Token).ConfigureAwait(false);
        }
        catch (ModelServerBusyException)
        {
            return new("the recorder's local model server was in use by analysis, and was not interrupted", model);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return new("the selected image model could not be used; check the project's vision model settings and availability", model);
        }
    }

    /// <summary>
    /// Asks the complex vision model where a route's control is when the tree of its screen does not hold it: the app's part
    /// of the screen now with its tree, the place's description and reference picture with the control outlined, and the
    /// control as recorded, with the project's description. Any failure is a reply with a problem, so the control is counted
    /// as not found and exploration goes on.
    /// </summary>
    public static async Task<AndroidControlReply> FindControlAsync(AndroidControlQuestion question, ProjectDescription? description,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string>? progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        // No time limit of its own: Stop ends the question.
        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var (profile, server, problem, _, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return new((problem ?? "No model is selected for complex vision-based checks.").TrimEnd('.'), null);
            }
            model = profile.Name;
            progress?.Report($"Asking the complex vision model, {model}, where a control is.");
            return await Task.Run(async () =>
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
                await using var host = profile.Local is null ? null :
                    new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
                if (host is not null)
                {
                    await host.EnsureStartedAsync(timeout.Token).ConfigureAwait(false);
                    await endpoint.LoadAsync(profile, timeout.Token).ConfigureAwait(false);
                }
                var request = AndroidControlVision.Request(description, Encode(question.Picture),
                    question.Reference is null ? null : Encode(question.Reference), question.Tree, AndroidScreenBrief.FlagKey,
                    question.Rows.Top, question.Rows.Bottom, question.Rows.Width, question.Place, question.Description, question.Control,
                    AndroidControlAnswer.Answers, AndroidControlAnswer.Hiders, AndroidControlAnswer.Confidences, AndroidControlAnswer.EvidenceLimit,
                    cached: true);
                request = AndroidAnswerCorrection.Appended(request, question.Correction?.Content, question.Correction?.Problem);
                var body = AndroidControlVision.Build(profile, request, AndroidControlAnswer.Answers, AndroidControlAnswer.Hiders,
                    AndroidControlAnswer.Confidences);
                var sent = ChatRequest.Sha256(body);
                var asked = AndroidPlacementVision.QuestionSha256(request);
                var answer = await endpoint.CompleteAsync(profile, body,
                    content => content.Length > answerCap ? $"The answer was longer than the project's answer cap of {answerCap:N0} characters." : null,
                    timeout.Token).ConfigureAwait(false);
                usage?.Add(answer, profile);
                timeout.Token.ThrowIfCancellationRequested();
                if (!AndroidInteractionVision.Usable(answer, answerCap))
                {
                    return new AndroidControlReply("its answer was empty, cut off, refused, or longer than the project's answer cap", profile.Name)
                        { Content = answer.Content, Request = sent, Question = asked };
                }
                var (found, why) = AndroidControlAnswer.Parse(answer.Content!, question.Window);
                return new AndroidControlReply(why, profile.Name)
                    { Answer = found, Content = answer.Content, Request = sent, Question = asked, Malformed = found is null };
            }, timeout.Token).ConfigureAwait(false);
        }
        catch (ModelServerBusyException)
        {
            return new("the recorder's local model server was in use by analysis, and was not interrupted", model);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return new("the selected image model could not be used; check the project's vision model settings and availability", model);
        }
    }

    /// <summary>
    /// Asks the complex vision model what an area that changed by itself is, before it is named a slide show: the screen
    /// with the area outlined, the pictures of the area kept while it was followed, the tree of the window then, and the
    /// place's and the project's descriptions. Any failure is a reply with a problem, so the tree's rules decide and
    /// exploration goes on.
    /// </summary>
    public static async Task<AndroidMovingReply> JudgeMovingAsync(AndroidMovingQuestion question, ProjectDescription? description,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string>? progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        // No time limit of its own: Stop ends the question.
        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var (profile, server, problem, _, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return new((problem ?? "No model is selected for complex vision-based checks.").TrimEnd('.'), null);
            }
            model = profile.Name;
            progress?.Report($"Asking the complex vision model, {model}, what an area that changed by itself is.");
            return await Task.Run(async () =>
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
                await using var host = profile.Local is null ? null :
                    new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
                if (host is not null)
                {
                    await host.EnsureStartedAsync(timeout.Token).ConfigureAwait(false);
                    await endpoint.LoadAsync(profile, timeout.Token).ConfigureAwait(false);
                }
                var area = question.Region;
                var request = AndroidMovingVision.Request(description, Encode(question.Picture), [.. question.Kept.Select(Encode)],
                    question.Tree, AndroidScreenBrief.FlagKey, question.Rows.Top, question.Rows.Bottom, question.Rows.Width, question.Place,
                    question.Description, $"[{area.Left},{area.Top},{area.Right},{area.Bottom}]", question.Facts, AndroidMovingAnswer.Kinds,
                    AndroidMovingAnswer.Confidences, AndroidMovingAnswer.EvidenceLimit, cached: true);
                request = AndroidAnswerCorrection.Appended(request, question.Correction?.Content, question.Correction?.Problem);
                var body = AndroidMovingVision.Build(profile, request, AndroidMovingAnswer.Kinds, AndroidMovingAnswer.Confidences);
                var sent = ChatRequest.Sha256(body);
                var asked = AndroidPlacementVision.QuestionSha256(request);
                var answer = await endpoint.CompleteAsync(profile, body,
                    content => content.Length > answerCap ? $"The answer was longer than the project's answer cap of {answerCap:N0} characters." : null,
                    timeout.Token).ConfigureAwait(false);
                usage?.Add(answer, profile);
                timeout.Token.ThrowIfCancellationRequested();
                if (!AndroidInteractionVision.Usable(answer, answerCap))
                {
                    return new AndroidMovingReply("its answer was empty, cut off, refused, or longer than the project's answer cap", profile.Name)
                        { Content = answer.Content, Request = sent, Question = asked };
                }
                var (judged, why) = AndroidMovingAnswer.Parse(answer.Content!);
                return new AndroidMovingReply(why, profile.Name)
                    { Answer = judged, Content = answer.Content, Request = sent, Question = asked, Malformed = judged is null };
            }, timeout.Token).ConfigureAwait(false);
        }
        catch (ModelServerBusyException)
        {
            return new("the recorder's local model server was in use by analysis, and was not interrupted", model);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return new("the selected image model could not be used; check the project's vision model settings and availability", model);
        }
    }

    /// <summary>
    /// Asks the complex vision model whether each focus order departure on a screen harms meaning: a picture of the screen
    /// as testing began for each pass with its stops numbered, the orders and departures, the tree of the window then, and
    /// the place's and the project's descriptions. Any failure is a reply with a problem, so each departure is reported
    /// with the measurement only; none is removed either way.
    /// </summary>
    public static async Task<AndroidFocusReply> JudgeFocusAsync(AndroidFocusQuestion question, ProjectDescription? description,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string>? progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        // No time limit of its own: Stop ends the question.
        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var (profile, server, problem, _, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return new((problem ?? "No model is selected for complex vision-based checks.").TrimEnd('.'), null);
            }
            model = profile.Name;
            progress?.Report($"Asking the complex vision model, {model}, whether the focus order harms meaning, whether focus reached hidden content, and what the swipes never reached.");
            return await Task.Run(async () =>
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
                await using var host = profile.Local is null ? null :
                    new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
                if (host is not null)
                {
                    await host.EnsureStartedAsync(timeout.Token).ConfigureAwait(false);
                    await endpoint.LoadAsync(profile, timeout.Token).ConfigureAwait(false);
                }
                var passes = question.PassNames;
                var request = AndroidFocusVision.Request(description, [.. question.Pictures.Select(picture => Encode(picture.Picture))], question.Tree,
                    AndroidScreenBrief.FlagKey, question.Rows.Top, question.Rows.Bottom, question.Rows.Width, question.Place, question.Description,
                    question.Passes, passes, AndroidFocusAnswer.Judgements, AndroidFocusAnswer.Visibilities, AndroidFocusAnswer.Overlays,
                    AndroidFocusAnswer.Informations, AndroidFocusAnswer.Confidences, AndroidFocusAnswer.EvidenceLimit, AndroidFocusAnswer.HiddenByLimit,
                    cached: true);
                request = AndroidAnswerCorrection.Appended(request, question.Correction?.Content, question.Correction?.Problem);
                var body = AndroidFocusVision.Build(profile, request, passes, AndroidFocusAnswer.Judgements, AndroidFocusAnswer.Visibilities,
                    AndroidFocusAnswer.Overlays, AndroidFocusAnswer.Informations, AndroidFocusAnswer.Confidences);
                var sent = ChatRequest.Sha256(body);
                var asked = AndroidPlacementVision.QuestionSha256(request);
                var answer = await endpoint.CompleteAsync(profile, body,
                    content => content.Length > answerCap ? $"The answer was longer than the project's answer cap of {answerCap:N0} characters." : null,
                    timeout.Token).ConfigureAwait(false);
                usage?.Add(answer, profile);
                timeout.Token.ThrowIfCancellationRequested();
                if (!AndroidInteractionVision.Usable(answer, answerCap))
                {
                    return new AndroidFocusReply("its answer was empty, cut off, refused, or longer than the project's answer cap", profile.Name)
                        { Content = answer.Content, Request = sent, Question = asked };
                }
                var (judged, why) = AndroidFocusAnswer.Parse(answer.Content!, question.Asked, question.AskedHidden, question.AskedUnreached);
                return new AndroidFocusReply(why, profile.Name)
                    { Answer = judged, Content = answer.Content, Request = sent, Question = asked, Malformed = judged is null };
            }, timeout.Token).ConfigureAwait(false);
        }
        catch (ModelServerBusyException)
        {
            return new("the recorder's local model server was in use by analysis, and was not interrupted", model);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return new("the selected image model could not be used; check the project's vision model settings and availability", model);
        }
    }

    /// <summary>
    /// Asks the complex vision model whether a window a tap opened, which the tree does not show to be a picker, is one: the
    /// app's part of the screen with the window open, the window's tree, the control tapped, and the place's and the
    /// project's descriptions. Any failure is a reply with a problem, so the window is not taken as a picker and
    /// exploration goes on as before.
    /// </summary>
    public static async Task<AndroidPickerReply> JudgePickerAsync(AndroidPickerQuestion question, ProjectDescription? description,
        Func<CancellationToken, Task<(ModelProfile? Profile, LocalServerSettings? Server, string? Problem, int TargetCap, int AnswerCap)>> selection,
        IProgress<string>? progress, CancellationToken token, ModelUsageTally? usage = null)
    {
        // No time limit of its own: Stop ends the question.
        string? model = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var (profile, server, problem, _, answerCap) = await selection(timeout.Token).ConfigureAwait(false);
            if (profile is null)
            {
                return new((problem ?? "No model is selected for complex vision-based checks.").TrimEnd('.'), null);
            }
            model = profile.Name;
            progress?.Report($"Asking the complex vision model, {model}, whether what a tap opened is a picker.");
            return await Task.Run(async () =>
            {
                using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
                using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
                var endpoint = new HttpModelEndpoint(client, new CurrentUserApiKeyProtector());
                await using var host = profile.Local is null ? null :
                    new LocalServerHost(new AnalysisSettings([profile], server, 1), AnalysisLocation.Directory, client, waitForLease: false);
                if (host is not null)
                {
                    await host.EnsureStartedAsync(timeout.Token).ConfigureAwait(false);
                    await endpoint.LoadAsync(profile, timeout.Token).ConfigureAwait(false);
                }
                var request = AndroidPickerVision.Request(description, Encode(question.Picture), question.Tree, AndroidScreenBrief.FlagKey,
                    question.Rows.Top, question.Rows.Bottom, question.Rows.Width, question.Control, question.Place, question.Description,
                    AndroidPickerAnswer.Kinds, AndroidPickerAnswer.Confidences, AndroidPickerAnswer.EvidenceLimit, question.Panel, cached: true);
                request = AndroidAnswerCorrection.Appended(request, question.Correction?.Content, question.Correction?.Problem);
                var body = AndroidPickerVision.Build(profile, request, AndroidPickerAnswer.Kinds, AndroidPickerAnswer.Confidences);
                var sent = ChatRequest.Sha256(body);
                var asked = AndroidPlacementVision.QuestionSha256(request);
                var answer = await endpoint.CompleteAsync(profile, body,
                    content => content.Length > answerCap ? $"The answer was longer than the project's answer cap of {answerCap:N0} characters." : null,
                    timeout.Token).ConfigureAwait(false);
                usage?.Add(answer, profile);
                timeout.Token.ThrowIfCancellationRequested();
                if (!AndroidInteractionVision.Usable(answer, answerCap))
                {
                    return new AndroidPickerReply("its answer was empty, cut off, refused, or longer than the project's answer cap", profile.Name)
                        { Content = answer.Content, Request = sent, Question = asked };
                }
                var (judged, why) = AndroidPickerAnswer.Parse(answer.Content!);
                return new AndroidPickerReply(why, profile.Name)
                    { Answer = judged, Content = answer.Content, Request = sent, Question = asked, Malformed = judged is null };
            }, timeout.Token).ConfigureAwait(false);
        }
        catch (ModelServerBusyException)
        {
            return new("the recorder's local model server was in use by analysis, and was not interrupted", model);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is (ModelEndpointException or
            IOException or HttpRequestException or JsonException or InvalidOperationException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or Npgsql.NpgsqlException))
        {
            // Do not expose endpoint errors that may quote the image or credentials.
            return new("the selected image model could not be used; check the project's vision model settings and availability", model);
        }
    }

    private static byte[] Encode(AndroidLivePreviewFrame source)
    {
        BitmapSource picture = BitmapSource.Create(source.Width, source.Height, 96, 96, PixelFormats.Rgb24, null,
            source.Rgb.ToArray(), checked(source.Width * 3));
        var ratio = 1280d / Math.Max(source.Width, source.Height);
        if (ratio < 1)
        {
            picture = new TransformedBitmap(picture, new ScaleTransform(ratio, ratio));
        }
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var png = new MemoryStream();
        encoder.Save(png);
        return png.ToArray();
    }
}
