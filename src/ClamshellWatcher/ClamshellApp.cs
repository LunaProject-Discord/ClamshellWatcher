using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using ClamshellWatcher.Resources;
using ClamshellWatcher.Settings;
using Windows.System;
using static ClamshellWatcher.Interop.PowrProf;

namespace ClamshellWatcher;

/// <summary>
/// 常駐の本体。ウィンドウもトレイアイコンも、UI フレームワークも持たない。
///
/// UI スレッドで Win32 のメッセージループを回し、タイマーと UI スレッドへの受け渡しには
/// Windows 標準の <see cref="DispatcherQueue"/>（Windows.System）を使う。
/// 利用者への知らせはトースト通知（<see cref="Notifier"/>）で出し、
/// 操作はコマンド引数（--pause / --resume / --toggle / --status / --exit）で受ける。
/// </summary>
internal sealed class ClamshellApp
{
    /// <summary>後片付けを待つ上限。これを過ぎたら落とす。</summary>
    private const int TerminateTimeoutMs = 3000;

    // 二重起動で即終了する経路があるため、生成されないまま Teardown に入りうる。
    private SingleInstance? _instance;
    private BaselineStore? _store;
    private AppSettings _settings = new();
    private SystemWatcher? _watcher;
    private ClamshellController? _controller;
    private NumLockController? _numLock;

    /// <summary>
    /// 次の判定で、接続先が同じでも NumLock を合わせ直す理由。null なら合わせ直さない。
    /// 起動・復帰・ロック解除・設定の変更・再開のときに入れる。
    /// </summary>
    private string? _numLockForceReason;

    /// <summary>サインイン時に起動するタスクが有効か（status.json に書いて設定ウィンドウに見せる）。</summary>
    private bool? _autoStartEnabled;

    /// <summary>このスレッドの DispatcherQueue。参照を持っていないと回収されて止まる。</summary>
    private DispatcherQueueController? _dispatcherController;

    /// <summary>後片付けを二重に走らせないためのフラグ。別スレッド（ProcessExit）からも来る。</summary>
    private int _tornDown;

    /// <summary>常駐する。終了するまで戻らない（終了はプロセスごと落とす）。</summary>
    /// <returns>プロセスの終了コード。</returns>
    public int Run()
    {
        _instance = SingleInstance.Acquire();
        if (!_instance.IsFirst)
        {
            // スタートメニューから起動し直したときなど。動いている方に状態を知らせてもらう。
            Logger.Info("既に起動しているため、状態の通知を頼んで終了します");
            AppCommands.Send(AppCommand.Status);

            _instance.Dispose();
            _instance = null;
            return 0;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Logger.Error($"未処理の例外: {e.ExceptionObject}");
            Teardown();
        };

        // どの経路で終わっても、蓋の設定を利用者のものに戻す。
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Teardown();

        Logger.Info(
            $"起動 v{typeof(ClamshellApp).Assembly.GetName().Version} {RuntimeInformation.ProcessArchitecture} " +
            $"管理者として実行={IsElevated()}");

        _dispatcherController = DispatcherQueueInterop.CreateOnCurrentThread();
        var dispatcher = _dispatcherController.DispatcherQueue;

        _store = BaselineStore.Load();
        _settings = AppSettings.Load();

        // タスクバーのジャンプリスト（一時停止・状態を通知・設定を開く）。常駐は必ず動いているので、ここで登録し直す。
        RegisterJumpList();
        _watcher = new SystemWatcher(dispatcher);
        _controller = new ClamshellController(dispatcher, _store, _watcher.Handle, () => _settings.LidControlEnabled);
        _numLock = new NumLockController(dispatcher);

        _controller.Notify += (_, n) => Notifier.Show(n.Title, n.Message);
        _controller.StatusChanged += (_, _) => WriteStatus();
        _controller.Evaluated += (_, snapshot) => UpdateNumLock(snapshot);
        _numLock.Changed += (_, _) => WriteStatus();
        _watcher.ThemeChanged += (_, _) => RegisterJumpList();

        _watcher.PowerSourceChanged += (_, value) => _controller.OnPowerSource(value);
        _watcher.LidStateChanged += (_, value) => _controller.OnLidState(value);
        _watcher.ActiveSchemeChanged += (_, scheme) => _controller.OnActiveScheme(scheme);
        _watcher.DisplayMayHaveChanged += (_, _) => _controller.RequestEvaluate();

        // 復帰時やロック解除時は、BIOS や Windows が NumLock を戻していることがある。合わせ直す。
        _watcher.Resumed += (_, _) => RequestNumLockForce("スリープからの復帰");
        _watcher.SessionUnlocked += (_, _) => RequestNumLockForce("ロック解除・サインイン");

        // サインアウト・シャットダウン。プロセスは OS が止めるので、設定を戻すだけでよい。
        _watcher.SessionEnding += (_, _) => Teardown();

        // uninstall.ps1 からの終了要求。
        _watcher.CloseRequested += (_, _) => dispatcher.TryEnqueue(Terminate);

        // 別のプロセスから SendMessage で届く。その処理中は外へ COM 呼び出し（トーストの表示）が
        // できないので、受け取った旨だけ返して、中身は後で行う。
        _watcher.CommandReceived += command => dispatcher.TryEnqueue(() => HandleCommand(command));

        _autoStartEnabled = AutoStart.IsEnabled();

        _watcher.Start();
        _numLockForceReason = "起動";
        _controller.EvaluateNow();

        RunMessageLoop();

        // WM_QUIT は誰も送らないので、通常はここに来ない。
        Teardown();
        return 0;
    }

    private static void RunMessageLoop()
    {
        while (true)
        {
            var result = Win32Window.GetMessageW(out var msg, 0, 0, 0);

            if (result == 0) return;

            if (result == -1)
            {
                Logger.ApiError("GetMessageW", Marshal.GetLastWin32Error());
                return;
            }

            Win32Window.TranslateMessage(ref msg);
            Win32Window.DispatchMessageW(ref msg);
        }
    }

    private void HandleCommand(AppCommand command)
    {
        if (_controller is null) return;

        Logger.Info($"コマンドを受け取りました: {command}");

        switch (command)
        {
            case AppCommand.Pause:
                SetPaused(true);
                break;

            case AppCommand.Resume:
                SetPaused(false);
                break;

            case AppCommand.Toggle:
                SetPaused(!_controller.Paused);
                break;

            case AppCommand.Status:
                ShowStatus(_controller.Paused ? Strings.Status_TitlePaused : Strings.Status_TitleRunning);
                break;

            case AppCommand.Exit:
                Terminate();
                break;

            case AppCommand.ReloadSettings:
                ReloadSettings();
                break;

            case AppCommand.EnableAutoStart:
            case AppCommand.DisableAutoStart:
                SetAutoStart(command == AppCommand.EnableAutoStart);
                break;
        }
    }

    /// <summary>設定ウィンドウの「起動時に実行」。タスクを変えられるのは、管理者として動く常駐だけ。</summary>
    private void SetAutoStart(bool enabled)
    {
        if (!AutoStart.SetEnabled(enabled))
        {
            Notifier.Show(Strings.Notify_AutoStartFailedTitle, Strings.Notify_AutoStartFailed);
        }

        _autoStartEnabled = AutoStart.IsEnabled();
        WriteStatus();
    }

    private void SetPaused(bool paused)
    {
        if (!paused) _numLockForceReason = "再開";

        _controller?.SetPaused(paused);
        WriteStatus();
        RegisterJumpList();
        ShowStatus(paused ? Strings.Status_TitlePausedNow : Strings.Status_TitleResumedNow);
    }

    /// <summary>設定ウィンドウが settings.json を保存した。読み直して、すぐに反映する。</summary>
    private void ReloadSettings()
    {
        if (_controller is null) return;

        var previous = _settings;
        _settings = AppSettings.Load();

        Logger.Info(
            $"設定を読み直しました 蓋={_settings.LidControlEnabled} NumLock={_settings.NumLockEnabled} " +
            $"接続時の既定={NumLockResolver.Name(_settings.NumLock.ConnectedDefault)} " +
            $"未接続時={NumLockResolver.Name(_settings.NumLock.Disconnected)} " +
            $"モニター {_settings.NumLock.Monitors.Count} 件 / 組み合わせ {_settings.NumLock.Combinations.Count} 件");

        // 言語が変わったら、通知とジャンプリストの言語もすぐに変える。
        if (previous.Language != _settings.Language)
        {
            Localization.Apply(_settings.Language);
            RegisterJumpList();
            Logger.Info($"表示の言語を変えました: {Localization.Current.Name}");
        }

        _numLockForceReason = "設定の変更";

        if (previous.LidControlEnabled != _settings.LidControlEnabled)
        {
            _controller.OnLidControlSettingChanged();
        }
        else
        {
            _controller.EvaluateNow();
        }
    }

    /// <summary>
    /// タスクバーのジャンプリストを、今の状態（一時停止中か）と言語で登録し直す。
    /// 一時停止中なら「再開」、動作中なら「一時停止」を出す。
    /// </summary>
    private void RegisterJumpList()
    {
        if (Environment.ProcessPath is { } exe) JumpList.Register(exe, _store?.Paused ?? false);
    }

    private void RequestNumLockForce(string reason)
    {
        _numLockForceReason = reason;
        _controller?.RequestEvaluate();
    }

    private void UpdateNumLock(DisplaySnapshot? snapshot)
    {
        if (_numLock is null || _controller is null) return;

        var reason = _numLockForceReason;
        _numLockForceReason = null;

        _numLock.Update(snapshot, _settings, _controller.Paused, force: reason is not null, reason ?? "接続先の変化");
        WriteStatus();
    }

    /// <summary>設定ウィンドウが読む status.json を書く。</summary>
    private void WriteStatus()
    {
        if (_controller is null) return;

        var status = _controller.Status;

        new StatusSnapshot
        {
            UpdatedAt = DateTime.Now,
            ProcessId = Environment.ProcessId,
            Paused = status.Paused,
            ExternalDisplay = status.ExternalDisplay,
            Power = status.Power,
            Lid = status.Lid,
            CurrentAction = status.CurrentAction,
            Baseline = status.Baseline,
            AccessDenied = status.AccessDenied,
            ExternalMonitors = _controller.LastSnapshot?.ExternalMonitors.ToList() ?? [],
            NumLockSourceKind = _numLock?.LastDecision?.Kind,
            NumLockSourceName = _numLock?.LastDecision?.Name ?? string.Empty,
            NumLockAction = _numLock?.LastDecision?.Action ?? NumLockAction.Keep,
            NumLockOn = _numLock?.LastKnownState,
            AutoStartEnabled = _autoStartEnabled,
        }.Write();
    }

    /// <summary>状態をトーストで知らせる。トーストは 3 行までなので、2 行にまとめる。</summary>
    private void ShowStatus(string title)
    {
        if (_controller is null) return;

        var status = _controller.Status;

        var line1 = string.Format(
            Strings.Status_Line1,
            StatusText.External(status.ExternalDisplay),
            StatusText.Power(status.Power),
            StatusText.Lid(status.Lid));

        var line2 = string.Format(
            Strings.Status_Line2,
            LidAction.Name(status.CurrentAction),
            LidAction.Name(status.Baseline)) +
            (status.AccessDenied ? Strings.Status_AccessDeniedSuffix : string.Empty);

        Notifier.Show(title, line1, line2);
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>
    /// 蓋の設定を利用者のものに戻し、通知の登録を片付ける。
    ///
    /// ProcessExit などの別スレッドからも呼ばれる。タイマーには触れず、
    /// スレッドを問わない処理（powrprof と state.json）だけで戻す。
    /// </summary>
    private void Teardown()
    {
        if (Interlocked.Exchange(ref _tornDown, 1) != 0) return;

        try
        {
            if (_store is not null && _instance is not null)
            {
                BaselineRestorer.RestoreAll(_store);
                Logger.Info("終了します");
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"終了時に既存の設定へ戻せませんでした: {ex}");
        }

        try
        {
            _watcher?.Dispose();
        }
        catch (Exception)
        {
            // 終了時なので無視してよい。
        }

        _instance?.Dispose();
    }

    /// <summary>
    /// 後片付けをしてプロセスを落とす（TouchKeyboard と同じく、ウォッチドッグ付き）。
    /// 素直な終了では返ってこない場合があり、残ると Mutex も解放済みのため二重起動の抑止が効かなくなる。
    /// </summary>
    private void Terminate()
    {
        var watchdog = new Thread(() =>
        {
            Thread.Sleep(TerminateTimeoutMs);
            Kill();
        })
        {
            IsBackground = true,
        };

        watchdog.Start();

        Teardown();
        Kill();
    }

    private static void Kill()
    {
        try
        {
            Process.GetCurrentProcess().Kill();
        }
        catch (Exception)
        {
            Environment.Exit(0);
        }
    }
}
