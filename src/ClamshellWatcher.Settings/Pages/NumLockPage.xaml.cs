using ClamshellWatcher.Core;
using ClamshellWatcher.Resources;
using ClamshellWatcher.Settings;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ClamshellWatcher.SettingsApp.Pages;

/// <summary>NumLock。機能の有効・無効、既定値、今つながっているモニターの設定、登録済みの設定。</summary>
public sealed partial class NumLockPage : Page
{
    // 「設定しない」も選べる ComboBox の並び（モニター単体・組み合わせ）。先頭は設定を消す。
    private static string[] RuleLabels => [Strings.NumLock_RuleUnset, Strings.Common_On, Strings.Common_Off, Strings.NumLock_Keep];
    private static readonly NumLockAction?[] RuleValues = [null, NumLockAction.On, NumLockAction.Off, NumLockAction.Keep];

    // 接続時の既定値と、登録済みの設定の並び。
    private static string[] ConnectedLabels => [Strings.Common_On, Strings.Common_Off, Strings.NumLock_Keep];
    private static readonly NumLockAction[] ConnectedValues = [NumLockAction.On, NumLockAction.Off, NumLockAction.Keep];

    // 未接続時の並び。
    private static string[] DisconnectedLabels => [Strings.Common_On, Strings.Common_Off, Strings.NumLock_Keep, Strings.NumLock_Restore];
    private static readonly NumLockAction[] DisconnectedValues =
        [NumLockAction.On, NumLockAction.Off, NumLockAction.Keep, NumLockAction.Restore];

    private SettingsModel? _model;

    /// <summary>コードから値を入れている間は、変更のイベントを無視する。</summary>
    private bool _updating;

    public NumLockPage()
    {
        InitializeComponent();

        foreach (var label in ConnectedLabels) ConnectedDefaultBox.Items.Add(label);
        foreach (var label in DisconnectedLabels) DisconnectedBox.Items.Add(label);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _model = e.Parameter as SettingsModel;
        if (_model is null) return;

        _model.Changed += OnModelChanged;
        Update();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        if (_model is not null) _model.Changed -= OnModelChanged;
    }

    private void OnModelChanged(object? sender, EventArgs e) => Update();

    private void Update()
    {
        if (_model is null) return;

        var settings = _model.Settings;
        var status = _model.Status;

        _updating = true;

        NumLockSwitch.IsOn = settings.NumLockEnabled;
        ConnectedDefaultBox.SelectedIndex = Math.Max(0, Array.IndexOf(ConnectedValues, settings.NumLock.ConnectedDefault));
        DisconnectedBox.SelectedIndex = Math.Max(0, Array.IndexOf(DisconnectedValues, settings.NumLock.Disconnected));

        StateText.Text = status is null ? "—" : StatusText.OnOff(status.NumLockOn);
        StateCard.Description = status switch
        {
            null when !_model.Running => Strings.Status_NotRunning,
            null => Strings.Status_ReadFailed,
            { Paused: true } => Strings.NumLock_Paused,
            _ when !settings.NumLockEnabled => Strings.NumLock_Disabled,
            { NumLockSource: null } => Card.NoDescription,
            _ => string.Format(Strings.NumLock_SourceValue, status.NumLockSource, NumLockResolver.Name(status.NumLockAction)),
        };

        _updating = false;

        BuildCurrentMonitors();
        BuildRules();
    }

    // ------------------------------------------------------------------
    // 今つながっているモニター
    // ------------------------------------------------------------------

    private void BuildCurrentMonitors()
    {
        if (_model is null) return;

        var monitors = _model.Monitors;
        var settings = _model.Settings;

        CurrentPanel.Children.Clear();

        if (monitors.Count == 0)
        {
            CurrentPanel.Children.Add(new SettingsCard
            {
                Header = Strings.NumLock_NoMonitors,
                Description = string.Format(Strings.NumLock_NoMonitorsDescription, NumLockResolver.Name(settings.NumLock.Disconnected)),
            });
            return;
        }

        var decision = NumLockResolver.Resolve(settings.NumLock, monitors);
        CurrentPanel.Children.Add(new SettingsCard
        {
            Header = Strings.NumLock_InUse,
            Description = decision.Source,
            HeaderIcon = new FontIcon { Glyph = "\uE946" },
            Content = new TextBlock { Text = NumLockResolver.Name(decision.Action) },
        });

        if (monitors.Count >= 2)
        {
            var combination = _model.FindCombination(monitors);
            CurrentPanel.Children.Add(new SettingsCard
            {
                Header = Strings.NumLock_ThisCombination,
                Description = string.Join(" + ", monitors.Select(m => m.Name)),
                HeaderIcon = new FontIcon { Glyph = "\uE7F4" },
                Content = RuleBox(combination?.Action, action => _model.SetCombination(monitors, action)),
            });
        }

        foreach (var monitor in monitors)
        {
            var rule = _model.FindMonitorRule(monitor);
            CurrentPanel.Children.Add(new SettingsCard
            {
                Header = StatusText.Monitor(monitor),
                Description = string.Format(Strings.NumLock_Model, monitor.ModelKey),
                HeaderIcon = new FontIcon { Glyph = "\uE7F4" },
                Content = RuleBox(rule?.Action, action => _model.SetMonitor(monitor, action)),
            });
        }
    }

    private ComboBox RuleBox(NumLockAction? current, Action<NumLockAction?> changed)
    {
        var box = new ComboBox { MinWidth = 200 };
        foreach (var label in RuleLabels) box.Items.Add(label);
        box.SelectedIndex = Math.Max(0, Array.IndexOf(RuleValues, current));

        box.SelectionChanged += (_, _) =>
        {
            if (_updating || box.SelectedIndex < 0) return;
            changed(RuleValues[box.SelectedIndex]);
        };

        return box;
    }

    // ------------------------------------------------------------------
    // 登録済みの設定
    // ------------------------------------------------------------------

    private void BuildRules()
    {
        if (_model is null) return;

        var numLock = _model.Settings.NumLock;
        var connected = _model.Monitors;

        RulesPanel.Children.Clear();

        // 今つながっているものは「今つながっているモニター」で変えられるので、ここには出さない。
        // 上と同じ探し方（ID、見つからなければ型番）で当たった設定を除く。
        var current = connected.Count >= 2 ? _model.FindCombination(connected) : null;
        var currentMonitors = connected
            .Select(_model.FindMonitorRule)
            .OfType<MonitorRule>()
            .ToHashSet();

        var combinations = numLock.Combinations.Where(c => c != current).ToList();
        var monitors = numLock.Monitors.Where(m => !currentMonitors.Contains(m)).ToList();

        if (combinations.Count == 0 && monitors.Count == 0)
        {
            RulesPanel.Children.Add(new SettingsCard
            {
                Header = Strings.NumLock_NoRules,
                Description = Strings.NumLock_NoRulesDescription,
            });
            return;
        }

        foreach (var combination in combinations)
        {
            RulesPanel.Children.Add(RuleCard(
                string.Format(Strings.NumLock_CombinationRule, combination.DisplayName),
                string.Format(Strings.NumLock_MonitorCount, combination.Monitors.Count),
                combination.Action,
                value => combination.Action = value,
                () => numLock.Combinations.Remove(combination)));
        }

        foreach (var monitor in monitors)
        {
            RulesPanel.Children.Add(RuleCard(
                monitor.Name,
                string.Format(Strings.NumLock_Model, monitor.ModelKey),
                monitor.Action,
                value => monitor.Action = value,
                () => numLock.Monitors.Remove(monitor)));
        }
    }

    private SettingsCard RuleCard(
        string header, string description, NumLockAction action, Action<NumLockAction> change, Func<bool> remove)
    {
        var box = new ComboBox { MinWidth = 160 };
        foreach (var label in ConnectedLabels) box.Items.Add(label);
        box.SelectedIndex = Math.Max(0, Array.IndexOf(ConnectedValues, action));

        box.SelectionChanged += (_, _) =>
        {
            if (_updating || box.SelectedIndex < 0) return;
            change(ConnectedValues[box.SelectedIndex]);
            _model?.SaveAndApply();
        };

        var delete = new Button
        {
            Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 },
            Padding = new Thickness(10, 8, 10, 8),
        };
        ToolTipService.SetToolTip(delete, Strings.NumLock_DeleteRule);

        delete.Click += (_, _) =>
        {
            remove();
            _model?.SaveAndApply();
        };

        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(box);
        content.Children.Add(delete);

        return new SettingsCard
        {
            Header = header,
            Description = description,
            HeaderIcon = new FontIcon { Glyph = "\uE7F4" },
            Content = content,
        };
    }

    // ------------------------------------------------------------------
    // 機能と既定値
    // ------------------------------------------------------------------

    private void NumLockSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating || _model is null) return;

        _model.Settings.NumLockEnabled = NumLockSwitch.IsOn;
        _model.SaveAndApply();
    }

    private void ConnectedDefaultBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || _model is null || ConnectedDefaultBox.SelectedIndex < 0) return;

        _model.Settings.NumLock.ConnectedDefault = ConnectedValues[ConnectedDefaultBox.SelectedIndex];
        _model.SaveAndApply();
    }

    private void DisconnectedBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || _model is null || DisconnectedBox.SelectedIndex < 0) return;

        _model.Settings.NumLock.Disconnected = DisconnectedValues[DisconnectedBox.SelectedIndex];
        _model.SaveAndApply();
    }
}
