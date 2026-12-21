using ClamshellWatcher.Core;
using ClamshellWatcher.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ClamshellWatcher.SettingsApp.Pages;

/// <summary>蓋の設定。機能の有効・無効と、今の値・既存の設定。</summary>
public sealed partial class LidPage : Page
{
    private SettingsModel? _model;

    /// <summary>コードから値を入れている間は、変更のイベントを無視する。</summary>
    private bool _updating;

    public LidPage()
    {
        InitializeComponent();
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

        var status = _model.Status;
        var monitors = _model.Monitors;

        _updating = true;

        LidSwitch.IsOn = _model.Settings.LidControlEnabled;

        CurrentText.Text = status is null ? "—" : LidAction.Name(status.CurrentAction);
        CurrentCard.Description = status switch
        {
            null when !_model.Running => Strings.Status_NotRunning,
            null => Strings.Status_ReadFailed,
            { AccessDenied: true } => Strings.Lid_AccessDenied,
            { Paused: true } => Strings.Lid_Paused,
            _ when !_model.Settings.LidControlEnabled => Strings.Lid_Disabled,
            _ => Card.NoDescription,
        };

        BaselineText.Text = status is null ? "—" : LidAction.Name(status.Baseline);

        ExternalText.Text = monitors.Count == 0
            ? Strings.Common_No
            : string.Join(" / ", monitors.Select(StatusText.Monitor));

        PowerLidText.Text = status is null ? "—" : string.Format(Strings.Status_PowerLidValue, StatusText.Power(status.Power), StatusText.Lid(status.Lid));

        _updating = false;
    }

    private void LidSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating || _model is null) return;

        _model.Settings.LidControlEnabled = LidSwitch.IsOn;
        _model.SaveAndApply();
    }
}
