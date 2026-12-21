using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Resources;
using ClamshellWatcher.Settings;

namespace ClamshellWatcher.SettingsApp;

/// <summary>
/// 設定ウィンドウの各ページが共有する、設定と状態。
///
///   - 設定（settings.json）は、変えたらすぐに保存し、常駐に ReloadSettings を送って読み直させる
///   - 状態は、常駐が書く status.json を読む（蓋や電源の状態は、常駐が受け取った通知でしか分からない）
///   - 今つながっているモニターは、常駐と同じ DisplayDetector で自分でも調べる
///
/// 状態が変わったら <see cref="Changed"/> で知らせ、各ページは表示を作り直す。
/// すべて UI スレッドで使う。
/// </summary>
internal sealed class SettingsModel
{
    private readonly DisplayDetector _detector = new();

    /// <summary>少し待ってから <see cref="Refresh"/> する（ウィンドウのタイマー）。</summary>
    private readonly Action _scheduleRefresh;

    public SettingsModel(Action scheduleRefresh)
    {
        _scheduleRefresh = scheduleRefresh;
    }

    public AppSettings Settings { get; private set; } = AppSettings.Load();

    /// <summary>常駐が書いた状態。動いていないか、読めなければ null。</summary>
    public StatusSnapshot? Status { get; private set; }

    /// <summary>このセッションで常駐が動いているか。</summary>
    public bool Running { get; private set; }

    /// <summary>表示中の外部モニター。メインディスプレイが先頭。</summary>
    public IReadOnlyList<MonitorInfo> Monitors { get; private set; } = [];

    /// <summary>状態か設定が変わった。各ページは表示を作り直す。</summary>
    public event EventHandler? Changed;

    /// <summary>利用者に見せるエラー。</summary>
    public event EventHandler<string>? Error;

    /// <summary>ほかのページへ移る（全般ページの各機能のカードから使う）。引数はページのタグ。</summary>
    public Action<string>? Navigate { get; set; }

    public void Refresh()
    {
        Running = AppCommands.IsRunning();
        Status = Running ? StatusSnapshot.Read() : null;
        Monitors = _detector.Detect()?.ExternalMonitors ?? [];

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ScheduleRefresh() => _scheduleRefresh();

    /// <summary>
    /// 保存して、常駐に読み直させる。
    /// 表示は少し待ってから作り直す。選んだ ComboBox のイベントの途中で作り直すと落ちるため。
    /// </summary>
    public void SaveAndApply()
    {
        if (!Settings.Save())
        {
            Error?.Invoke(this, Strings.Error_SaveFailed);
            Settings = AppSettings.Load();
        }
        else
        {
            AppCommands.Send(AppCommand.ReloadSettings);
        }

        _scheduleRefresh();
    }

    public void SetPaused(bool paused)
    {
        if (!AppCommands.Send(paused ? AppCommand.Pause : AppCommand.Resume))
        {
            Error?.Invoke(this, Strings.Error_SendFailed);
        }

        _scheduleRefresh();
    }

    public void StartResident()
    {
        if (!ResidentProcess.Start())
        {
            Error?.Invoke(this, Strings.Error_StartFailed);
        }
    }

    public void ExitResident()
    {
        AppCommands.Send(AppCommand.Exit);
        _scheduleRefresh();
    }

    /// <summary>「起動時に実行」。タスクを変えられるのは常駐（管理者として動く）だけなので、頼む。</summary>
    public void SetAutoStart(bool enabled)
    {
        if (!AppCommands.Send(enabled ? AppCommand.EnableAutoStart : AppCommand.DisableAutoStart))
        {
            Error?.Invoke(this, Strings.Error_SendFailed);
        }

        _scheduleRefresh();
    }

    /// <summary>
    /// 表示の言語を変える。常駐（通知・ジャンプリスト）はすぐに変わり、設定ウィンドウは開き直すと変わる。
    /// </summary>
    /// <param name="language">言語名（ja / en など）。空ならシステムの既定値。</param>
    public void SetLanguage(string language)
    {
        Settings.Language = language;
        SaveAndApply();
    }

    /// <summary>
    /// すべての設定を最初の状態に戻す（settings.json を既定値にし、一時停止も解除する）。
    /// 既存の設定（蓋の動作の baseline）は利用者の Windows の設定なので、消さない。
    /// </summary>
    public void ResetAll()
    {
        Logger.Info("設定ウィンドウ: すべての設定をデフォルトにリセットします");

        Settings = new AppSettings();
        SaveAndApply();

        if (Status?.Paused == true) SetPaused(false);
    }

    // ------------------------------------------------------------------
    // NumLock の設定の追加・変更・削除
    // ------------------------------------------------------------------

    public CombinationRule? FindCombination(IReadOnlyList<MonitorInfo> monitors)
    {
        var ids = monitors.Select(m => m.Id).Order(StringComparer.Ordinal).ToList();
        var models = monitors.Select(m => m.ModelKey).Order(StringComparer.Ordinal).ToList();

        return Settings.NumLock.Combinations.FirstOrDefault(c =>
                   c.Monitors.Select(m => m.Id).Order(StringComparer.Ordinal).SequenceEqual(ids))
               ?? Settings.NumLock.Combinations.FirstOrDefault(c =>
                   c.Monitors.Select(m => m.ModelKey).Order(StringComparer.Ordinal).SequenceEqual(models));
    }

    public MonitorRule? FindMonitorRule(MonitorInfo monitor) =>
        Settings.NumLock.Monitors.FirstOrDefault(r => r.Id == monitor.Id)
        ?? Settings.NumLock.Monitors.FirstOrDefault(r => r.ModelKey == monitor.ModelKey);

    /// <param name="action">null なら設定を消す。</param>
    public void SetCombination(IReadOnlyList<MonitorInfo> monitors, NumLockAction? action)
    {
        var existing = FindCombination(monitors);
        if (existing is not null) Settings.NumLock.Combinations.Remove(existing);

        if (action is { } value)
        {
            Settings.NumLock.Combinations.Add(new CombinationRule
            {
                Monitors = monitors.Select(MonitorRef.From).ToList(),
                Action = value,
            });
        }

        Logger.Info($"設定ウィンドウ: 組み合わせ {string.Join(" + ", monitors.Select(m => m.Name))} → {(action is { } a ? NumLockResolver.Name(a) : "未設定")}");
        SaveAndApply();
    }

    /// <param name="action">null なら設定を消す。</param>
    public void SetMonitor(MonitorInfo monitor, NumLockAction? action)
    {
        var existing = FindMonitorRule(monitor);
        if (existing is not null) Settings.NumLock.Monitors.Remove(existing);

        if (action is { } value)
        {
            Settings.NumLock.Monitors.Add(new MonitorRule
            {
                Id = monitor.Id,
                ModelKey = monitor.ModelKey,
                Name = monitor.Name,
                Action = value,
            });
        }

        Logger.Info($"設定ウィンドウ: モニター {monitor.Name} → {(action is { } a ? NumLockResolver.Name(a) : "未設定")}");
        SaveAndApply();
    }
}
