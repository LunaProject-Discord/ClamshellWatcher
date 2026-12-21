using System.Diagnostics;
using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Resources;
using ClamshellWatcher.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ClamshellWatcher.SettingsApp.Pages;

/// <summary>
/// 全般。状態のまとめ、一時停止、各機能のページへの入口、
/// 動作設定（起動時に実行・言語・常駐の終了）と、すべての設定のリセット（ModernFlyouts の「一般」と同じ並び）。
/// </summary>
public sealed partial class GeneralPage : Page
{
    private SettingsModel? _model;

    /// <summary>コードから値を入れている間は、変更のイベントを無視する。</summary>
    private bool _updating;

    /// <summary>このウィンドウを開いたときの言語の設定。変えたら「開き直す」を出す。</summary>
    private static readonly string LanguageAtLaunch = AppSettings.Load().Language;

    public GeneralPage()
    {
        InitializeComponent();

        _updating = true;
        foreach (var (name, display) in Localization.GetChoices())
        {
            LanguageBox.Items.Add(new ComboBoxItem { Content = display, Tag = name });
        }
        _updating = false;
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
        var settings = _model.Settings;

        _updating = true;

        // 状態
        ExternalText.Text = monitors.Count == 0
            ? Strings.Common_No
            : string.Format(Strings.Status_ExternalCount, monitors.Count);
        ExternalCard.Description = monitors.Count == 0
            ? Card.NoDescription
            : string.Join(" / ", monitors.Select(StatusText.Monitor));

        PowerLidText.Text = status is null
            ? "—"
            : string.Format(Strings.Status_PowerLidValue, StatusText.Power(status.Power), StatusText.Lid(status.Lid));

        // 一時停止
        var paused = status?.Paused ?? false;
        PauseButton.IsEnabled = _model.Running;
        PauseButton.Content = paused ? Strings.General_ResumeButton : Strings.General_PauseButton;
        PauseIcon.Glyph = paused ? "\uE768" : "\uE769"; // Play / Pause
        PauseCard.Header = paused ? Strings.General_PausedHeader : Strings.General_PauseHeader;
        PauseCard.Description = paused ? Strings.General_PausedDescription : Strings.General_PauseDescription;

        // 各機能
        LidSwitch.IsOn = settings.LidControlEnabled;
        LidCard.Description = status is null
            ? Strings.Lid_Description
            : string.Format(Strings.General_LidSummary, LidAction.Name(status.CurrentAction), LidAction.Name(status.Baseline));

        NumLockSwitch.IsOn = settings.NumLockEnabled;
        NumLockCard.Description = status?.NumLockSource is not { } source
            ? Strings.NumLock_Description
            : string.Format(Strings.General_NumLockSummary, StatusText.OnOff(status.NumLockOn), source, NumLockResolver.Name(status.NumLockAction));

        // 起動時に実行（タスクの状態は常駐が読んで status.json に書く）
        AutoStartSwitch.IsOn = status?.AutoStartEnabled ?? false;
        AutoStartSwitch.IsEnabled = status?.AutoStartEnabled is not null;
        AutoStartCard.Description = status switch
        {
            null => Strings.General_AutoStartNotRunning,
            { AutoStartEnabled: null } => Strings.General_AutoStartUnavailable,
            _ => Strings.General_AutoStartDescription,
        };

        // 言語
        LanguageBox.SelectedItem = LanguageBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == settings.Language)
                                   ?? LanguageBox.Items[0];
        ShowLanguageRestart(settings.Language != LanguageAtLaunch);

        ExitButton.IsEnabled = _model.Running;

        _updating = false;
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_model is null) return;

        // 押したときの状態の逆にする。結果は status.json の更新で表示に返ってくる。
        _model.SetPaused(!(_model.Status?.Paused ?? false));
    }

    private void LidCard_Click(object sender, RoutedEventArgs e) => _model?.Navigate?.Invoke("lid");

    private void NumLockCard_Click(object sender, RoutedEventArgs e) => _model?.Navigate?.Invoke("numlock");

    private void LidSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating || _model is null) return;

        _model.Settings.LidControlEnabled = LidSwitch.IsOn;
        _model.SaveAndApply();
    }

    private void NumLockSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating || _model is null) return;

        _model.Settings.NumLockEnabled = NumLockSwitch.IsOn;
        _model.SaveAndApply();
    }

    private void AutoStartSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        _model?.SetAutoStart(AutoStartSwitch.IsOn);
    }

    private void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || _model is null || LanguageBox.SelectedItem is not ComboBoxItem { Tag: string language }) return;
        if (language == _model.Settings.Language) return;

        _model.SetLanguage(language);
        ShowLanguageRestart(language != LanguageAtLaunch);
    }

    /// <summary>「開き直す」の知らせを出し入れする。閉じているときは場所も取らない（余白がずれないように）。</summary>
    private void ShowLanguageRestart(bool show)
    {
        LanguageRestartBar.IsOpen = show;
        LanguageRestartBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>言語を反映するため、設定ウィンドウを開き直す。</summary>
    private void RestartWindow_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // 先に多重起動の Mutex を手放す。持ったままだと、新しい方は「すでに開いている」として終わってしまう。
            (Application.Current as App)?.ReleaseSingleInstance();

            if (Environment.ProcessPath is { } exe)
            {
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })?.Dispose();
            }

            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            Logger.Error($"設定ウィンドウを開き直せませんでした: {ex.Message}");
        }
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => _model?.ExitResident();

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_model is null) return;

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Strings.General_ResetConfirmTitle,
            Content = Strings.General_ResetConfirmMessage,
            PrimaryButtonText = Strings.General_ResetButton,
            CloseButtonText = Strings.Common_Cancel,
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            _model.ResetAll();
        }
    }
}
