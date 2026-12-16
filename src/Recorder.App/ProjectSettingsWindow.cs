using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Npgsql;
using Recorder.Analysis;

namespace Recorder.App;

/// <summary>
/// A project's settings (projects.md, "The project's models"; owner,
/// 2026-11-15): the model, or no model, for report analysis, for
/// text-based checks and for vision-based checks, each kind of check with
/// a model for its simple questions and one for its complex questions,
/// the same model by default (projects.md, "Simple and complex
/// questions"), and the project's Anthropic API key. It also has the
/// project's description (projects.md, "The project's description"):
/// the app's purpose, the example content to type and the instructions for
/// the recorder, in wrapped boxes whose text can be selected and copied,
/// and the test account's password, protected for this Windows user
/// before it is saved, and never shown again. Each list offers no model, the Claude models, each
/// the project's own with its defaults, and the models set up on this PC
/// that can do what the use needs. The key is protected for this Windows
/// user before it is saved, and never shown again. The two caps on a live
/// screen's model read, the most targets asked for and the longest answer
/// used, are whole numbers of 1 or more, as is the longest toast wait
/// before a direct tap, in seconds. Every target is at
/// least 44 pixels high, and the text wraps rather than scrolling
/// sideways.
/// </summary>
internal sealed class ProjectSettingsWindow : Window
{
    private readonly AnalysisCatalog _catalog;
    private readonly AnalysisSettings _settings;
    private readonly Guid _projectId;
    private readonly Dictionary<string, ComboBox> _choices = [];
    private readonly SelectableText _status;
    private readonly Button _save;
    private readonly PasswordBox _key;
    private readonly SelectableText _keyState;
    private readonly TextBox _targetCap;
    private readonly TextBox _answerCap;
    private readonly TextBox _toastWaitCap;
    private readonly TextBox _purpose;
    private readonly TextBox _examples;
    private readonly TextBox _instructions;
    private readonly PasswordBox _password;
    private readonly SelectableText _passwordState;
    private ProjectModels? _read;
    private ProjectDescription? _readDescription;
    private ProjectModels? _saved;

    public ProjectSettingsWindow(Window owner, AnalysisCatalog catalog, AnalysisSettings settings, Guid projectId, string projectName)
    {
        _catalog = catalog;
        _settings = settings;
        _projectId = projectId;
        Owner = owner;
        Title = $"Settings of the project {projectName}";
        Width = 640;
        SizeToContent = SizeToContent.Height;
        MinWidth = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var page = new StackPanel { Margin = new Thickness(12) };
        page.Children.Add(new SelectableText
        {
            Text = $"The description of the project {projectName}: what the app or website does, for the recorder's models to understand its screens. " +
                "It is saved with the project. It is not yet given to any model or shown in any report.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });
        _purpose = Description("_Purpose: what the app or website is for and who uses it:", "Purpose");
        _examples = Description("E_xample content: the test data to type, such as names, addresses, search terms, dates and the test account's user name:", "Example content");
        _instructions = Description("_Instructions for the recorder: what it may do without asking:", "Instructions for the recorder");

        TextBox Description(string label, string name)
        {
            var box = new TextBox
            {
                MinHeight = 88, MaxHeight = 240, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 0, 0, 12), IsEnabled = false
            };
            AutomationProperties.SetName(box, name);
            page.Children.Add(new Label { Content = new AccessText { Text = label, TextWrapping = TextWrapping.Wrap }, Target = box, Padding = new Thickness(0, 0, 0, 4) });
            page.Children.Add(box);
            return box;
        }

        _password = new PasswordBox { MinHeight = 44, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4), IsEnabled = false };
        AutomationProperties.SetName(_password, "Test account password");
        page.Children.Add(new Label
        {
            Content = new AccessText { Text = "Test acco_unt password, for signing in on the phone:", TextWrapping = TextWrapping.Wrap },
            Target = _password,
            Padding = new Thickness(0, 0, 0, 4)
        });
        page.Children.Add(_password);
        _passwordState = new SelectableText { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) };
        AutomationProperties.SetName(_passwordState, "Test account password saved");
        page.Children.Add(_passwordState);

        page.Children.Add(new SelectableText
        {
            Text = $"The models the project {projectName} uses. No model means none is asked, cloud or local, and what needs one is not done: " +
                "a summary cannot be queued, and a check that needs one is listed as not run. " +
                "A task keeps the models it was queued with, but choosing no model stops a task already queued from asking one at its next step. " +
                "A Claude model sends the recording's facts and pictures to Anthropic with the project's API key; choosing one is the permission to send them. " +
                "Models on this PC are set up from the Analysis menu.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });

        page.Children.Add(new SelectableText
        {
            Text = "Each check's question is simple or complex. A simple question that the model for simple questions answers two ways, or cannot tell, " +
                "is asked again of the model for complex questions, where that is another model, and that model's answer decides the finding. " +
                "The same model as simple questions asks nothing more.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });

        foreach (var (use, label) in new[]
                 {
                     (ModelUses.Report, "Model for _report analysis, the summaries:"),
                     (ModelUses.TextChecks, "Model for _text-based checks, simple questions:"),
                     (ModelUses.ComplexTextChecks, "Model for text-based checks, co_mplex questions:"),
                     (ModelUses.VisionChecks, "Model for _vision-based checks, simple questions, which must take images:"),
                     (ModelUses.ComplexVisionChecks, "Model for vision-based checks, comp_lex questions, which must take images:")
                 })
        {
            var box = new ComboBox { MinHeight = 44, MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 12), IsEnabled = false };
            AutomationProperties.SetName(box, label.Replace("_", "", StringComparison.Ordinal).TrimEnd(':'));
            page.Children.Add(new Label { Content = new AccessText { Text = label, TextWrapping = TextWrapping.Wrap }, Target = box, Padding = new Thickness(0, 0, 0, 4) });
            page.Children.Add(box);
            _choices[use] = box;
        }

        page.Children.Add(new SelectableText
        {
            Text = "When Investigate this screen or Explore app reads a phone screen, the model for vision-based checks, complex questions, " +
                "is asked for the screen's likely touch targets. The target cap is the most it is asked for; an answer listing more is not used. " +
                "The answer cap is the longest answer used, in characters; a longer one is not used, which also ends a model that repeats itself. " +
                $"The defaults are {ProjectModels.DefaultLiveTargetCap} targets and {ProjectModels.DefaultLiveAnswerCap:N0} characters.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });
        _targetCap = Number("Live screen tar_get cap, the most targets asked of the model:", "Live screen target cap");
        _answerCap = Number("Live screen _answer cap, the longest answer used, in characters:", "Live screen answer cap");
        page.Children.Add(new SelectableText
        {
            Text = "Before each direct tap, Investigate this screen and Explore app wait, with no input, for the app's last Android toast " +
                "to have time to go, as Android shows an app's toasts one at a time. The time comes from the phone's Time to take action " +
                "setting, which can keep a toast on screen for up to 2 minutes. The longest toast wait is the most the recorder waits; past " +
                "it the tap is sent, and a toast after it is not tied to it. " +
                $"The default is {ProjectModels.DefaultLiveToastWaitCap} seconds, which covers Android's longest choice.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });
        _toastWaitCap = Number("Longest toast _wait before a direct tap, in seconds:", "Longest toast wait");

        TextBox Number(string label, string name)
        {
            var box = new TextBox
            {
                MinHeight = 44, MinWidth = 160, HorizontalAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12), IsEnabled = false, InputScope = new System.Windows.Input.InputScope
                {
                    Names = { new System.Windows.Input.InputScopeName(System.Windows.Input.InputScopeNameValue.Number) }
                }
            };
            AutomationProperties.SetName(box, name);
            page.Children.Add(new Label { Content = new AccessText { Text = label, TextWrapping = TextWrapping.Wrap }, Target = box, Padding = new Thickness(0, 0, 0, 4) });
            page.Children.Add(box);
            return box;
        }

        _key = new PasswordBox { MinHeight = 44, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 4), IsEnabled = false };
        AutomationProperties.SetName(_key, "Anthropic API key for the project");
        page.Children.Add(new Label
        {
            Content = new AccessText { Text = "Anthropic API _key, for the Claude models:", TextWrapping = TextWrapping.Wrap },
            Target = _key,
            Padding = new Thickness(0, 0, 0, 4)
        });
        page.Children.Add(_key);
        _keyState = new SelectableText { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetName(_keyState, "Anthropic API key saved");
        page.Children.Add(_keyState);

        _status = new SelectableText { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Text = "Reading the project's settings." };
        AutomationProperties.SetName(_status, "Status");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        page.Children.Add(_status);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        _save = new Button { Content = "_Save", MinWidth = 88, MinHeight = 44, Margin = new Thickness(0, 0, 8, 0), IsDefault = true, IsEnabled = false };
        _save.Click += async (_, _) => await SaveAsync();
        buttons.Children.Add(_save);
        buttons.Children.Add(new Button { Content = "Cancel", MinWidth = 88, MinHeight = 44, IsCancel = true });
        page.Children.Add(buttons);
        Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Loaded += async (_, _) => await ReadAsync();
    }

    /// <summary>A cap as typed: a whole number of 1 or more, with or without digit grouping, or null.</summary>
    private static int? Cap(TextBox box) => ProjectModels.ReadCap(box.Text, System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The project's models as saved, or null where they were not changed.</summary>
    public ProjectModels? Saved => _saved;

    private async Task ReadAsync()
    {
        ProjectModels models;
        ProjectDescription description;
        try
        {
            if (await _catalog.ProjectModelsAsync(_projectId, CancellationToken.None) is not { } found ||
                await _catalog.ProjectDescriptionAsync(_projectId, CancellationToken.None) is not { } described)
            {
                _status.Text = "The project is no longer in the catalog.";
                return;
            }

            models = found;
            description = described;
        }
        catch (NpgsqlException exception)
        {
            _status.Text = "The project's settings could not be read: " + exception.Message;
            return;
        }

        _read = models;
        _readDescription = description;
        _purpose.Text = description.Purpose ?? "";
        _examples.Text = description.ExampleContent ?? "";
        _instructions.Text = description.Instructions ?? "";
        _purpose.IsEnabled = true;
        _examples.IsEnabled = true;
        _instructions.IsEnabled = true;
        _password.IsEnabled = true;
        _passwordState.Text = description.ProtectedTestPassword is null
            ? "No test account password is saved for this project."
            : "A test account password is saved for this project, protected for this Windows user. Type another only to replace it.";
        var choices = models.Choices(_settings);
        foreach (var (use, box) in _choices)
        {
            box.Items.Clear();
            foreach (var (name, label) in AnalysisPlayer.ModelChoices(choices, use, models.Chosen(use)))
            {
                var item = new ComboBoxItem { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, Tag = name, MinHeight = 44, VerticalContentAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(item, label);
                box.Items.Add(item);
            }

            box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag as string == models.Chosen(use)) ?? box.Items[0];
            box.IsEnabled = true;
        }

        _targetCap.Text = models.LiveTargetCap.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _answerCap.Text = models.LiveAnswerCap.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _toastWaitCap.Text = models.LiveToastWaitCap.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _targetCap.IsEnabled = true;
        _answerCap.IsEnabled = true;
        _toastWaitCap.IsEnabled = true;
        _key.IsEnabled = true;
        _keyState.Text = models.ProtectedAnthropicKey is null
            ? "No key is saved for this project. Paste one to use a Claude model."
            : "A key is saved for this project, protected for this Windows user. Paste another only to replace it.";
        _save.IsEnabled = true;
        _status.Text = "";
        _purpose.Focus();
    }

    private async Task SaveAsync()
    {
        if (_read is null || _readDescription is null)
        {
            return;
        }

        if (Cap(_targetCap) is not { } targetCap)
        {
            _status.Text = "The live screen target cap must be a whole number of 1 or more, so nothing was saved.";
            _targetCap.Focus();
            return;
        }
        if (Cap(_answerCap) is not { } answerCap)
        {
            _status.Text = "The live screen answer cap must be a whole number of 1 or more, so nothing was saved.";
            _answerCap.Focus();
            return;
        }
        if (Cap(_toastWaitCap) is not { } toastWaitCap)
        {
            _status.Text = "The longest toast wait must be a whole number of seconds, 1 or more, so nothing was saved.";
            _toastWaitCap.Focus();
            return;
        }

        var models = ProjectModels.None with
        {
            ProtectedAnthropicKey = _read.ProtectedAnthropicKey, LiveTargetCap = targetCap, LiveAnswerCap = answerCap,
            LiveToastWaitCap = toastWaitCap
        };
        foreach (var (use, box) in _choices)
        {
            models = models.With(use, (box.SelectedItem as ComboBoxItem)?.Tag as string);
        }

        try
        {
            if (_key.Password.Trim().Length > 0)
            {
                models = models with { ProtectedAnthropicKey = new CurrentUserApiKeyProtector().Protect(_key.Password.Trim()) };
            }
        }
        catch (System.Security.Cryptography.CryptographicException exception)
        {
            _status.Text = "The key could not be protected for this Windows user, so nothing was saved: " + exception.Message;
            return;
        }

        var description = ProjectDescription.Typed(_purpose.Text, _examples.Text, _instructions.Text, _readDescription.ProtectedTestPassword);
        try
        {
            // A password is kept exactly as typed, spaces and all.
            if (_password.Password.Length > 0)
            {
                description = description with { ProtectedTestPassword = new CurrentUserTestPasswordProtector().Protect(_password.Password) };
            }
        }
        catch (System.Security.Cryptography.CryptographicException exception)
        {
            _status.Text = "The test account password could not be protected for this Windows user, so nothing was saved: " + exception.Message;
            return;
        }

        var choices = models.Choices(_settings);
        if (ModelUses.All.Select(use => models.For(use)).OfType<string>().FirstOrDefault(name => choices.Profile(name)?.SendsToAnthropic == true) is { } claude &&
            models.ProtectedAnthropicKey is null)
        {
            _status.Text = $"{claude} needs the project's Anthropic API key. Paste it into the key box, then choose Save.";
            _key.Focus();
            return;
        }

        try
        {
            if (!await _catalog.SaveProjectSettingsAsync(_projectId, models, description, CancellationToken.None))
            {
                _status.Text = "The project is no longer in the catalog, so its settings were not saved.";
                return;
            }
        }
        catch (NpgsqlException exception)
        {
            _status.Text = "The project's settings could not be saved: " + exception.Message;
            return;
        }

        _key.Clear();
        _password.Clear();
        _saved = models;
        DialogResult = true;
    }
}
