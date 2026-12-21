using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using ClamshellWatcher.Settings;
using Microsoft.UI.Xaml;

namespace ClamshellWatcher.SettingsApp;

public partial class App : Application
{
    private SettingsWindow? _window;
    private SingleWindowInstance? _instance;

    public App()
    {
        // ウィンドウを作る前に、アプリの ID を付ける。タスクバーのボタンが、スタートメニューのショートカットと
        // 同じアイコン・同じジャンプリスト（一時停止・状態を通知など）になる。
        // ジャンプリストそのものは、状態（一時停止中か）を知っている常駐が登録する。
        JumpList.UseForCurrentProcess();

        ApplyLanguage();

        InitializeComponent();

        UnhandledException += (_, e) => Logger.Error($"設定ウィンドウで未処理の例外: {e.Exception}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 2 つ目は、開いている方を前に出してもらって終わる。
        _instance = SingleWindowInstance.Acquire();
        if (!_instance.IsFirst)
        {
            _instance.Dispose();
            Exit();
            return;
        }

        _window = new SettingsWindow();
        _instance.ActivateRequested += (_, _) => _window.DispatcherQueue.TryEnqueue(_window.BringToFront);

        // 最後のウィンドウが閉じたら終わる（WinUI の既定）。その前に Mutex を手放す。
        _window.Closed += (_, _) => _instance.Dispose();

        _window.Activate();

#if DEBUG
        // 動作確認用（ModernFlyouts の --settings-page と同じ）。--page lid のように、最初に開くページを選ぶ。
        var commandLine = Environment.GetCommandLineArgs();
        var index = Array.IndexOf(commandLine, "--page");
        if (index >= 0 && index + 1 < commandLine.Length) _window.ShowPage(commandLine[index + 1]);
#endif
    }

    /// <summary>設定ウィンドウを開き直す前に、多重起動の Mutex を手放す（言語の反映のため）。</summary>
    internal void ReleaseSingleInstance() => _instance?.Dispose();

    /// <summary>
    /// 表示の言語を決める（ModernFlyouts の Localization.Apply と同じ）。
    /// 文言（Strings）に加えて、WinUI の部品の文言（スイッチの「オン／オフ」など）も同じ言語にする。
    /// 言語を変えたときは、設定ウィンドウを開き直すと反映される。
    /// </summary>
    private static void ApplyLanguage()
    {
        Localization.Apply(AppSettings.Load().Language);

        try
        {
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = Localization.Current.Name;
        }
        catch (Exception ex)
        {
            Logger.Warn($"WinUI の言語を変えられませんでした: {ex.Message}");
        }
    }
}
