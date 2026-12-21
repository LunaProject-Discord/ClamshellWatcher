using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using ClamshellWatcher.Resources;
using Windows.System;
using static ClamshellWatcher.Interop.PowrProf;

namespace ClamshellWatcher.Core;

/// <summary>--status の通知に出す、ある時点の状態。</summary>
internal sealed record ClamshellStatus(
    bool Paused,
    bool? ExternalDisplay,
    PowerSource Power,
    LidState Lid,
    uint? CurrentAction,
    uint? Baseline,
    bool AccessDenied);

/// <summary>
/// 判定の本体。
///
/// 外部ディスプレイがある間だけ AC の LIDACTION を 0（何もしない）にし、
/// 無くなったら利用者の設定（baseline）に戻す。「スリープ」などの値を決め打ちで書くことはない。
/// 判定や API 呼び出しに失敗したときも baseline に戻す側へ倒す。
///
/// 通知は短時間に続けて届くので、最後の通知から <see cref="Debounce"/> 待ってから判定する。
/// すべて UI スレッドで動く。
/// </summary>
internal sealed class ClamshellController
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// 蓋が閉じたまま外部ディスプレイが外れてから、代わりの動作を行うまでの待ち時間。
    /// Windows 自身が眠らせた場合に二重に動かないよう、少し待ってから眠っていたかを確かめる。
    /// </summary>
    private static readonly TimeSpan LidActionDelay = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan SleepTolerance = TimeSpan.FromSeconds(2);

    private readonly BaselineStore _store;
    private readonly Func<bool> _lidControlEnabled;
    private readonly DisplayDetector _detector = new();
    private readonly SleepHelper _sleep;
    private readonly DispatcherQueueTimer _debounceTimer;
    private readonly DispatcherQueueTimer _lidActionTimer;

    private SleepAwareStamp _lidActionScheduledAt;

    private PowerSource _power = PowerSource.Unknown;
    private LidState _lid = LidState.Unknown;

    /// <summary>直前の判定結果。null は判定できなかった。</summary>
    private bool? _external;

    /// <summary>最後に判定できたときの結果。「あり → なし」の変化を捉えるのに使う。</summary>
    private bool? _lastKnownExternal;

    /// <summary>直前に見たアクティブな電源プラン。切り替わりを見分けるのに使う。</summary>
    private Guid? _scheme;

    private uint? _currentAction;
    private uint? _baseline;

    private bool _accessDenied;
    private bool _accessDeniedNotified;

    public ClamshellStatus Status { get; private set; } =
        new(false, null, PowerSource.Unknown, LidState.Unknown, null, null, false);

    public event EventHandler<ClamshellStatus>? StatusChanged;

    /// <summary>
    /// 判定するたびに、そのときの画面構成を渡す（判定できなければ null）。
    /// 状態が変わっていなくても毎回発火する。NumLock の接続先は、外部ディスプレイの有無が同じでも変わりうるため。
    /// </summary>
    public event EventHandler<DisplaySnapshot?>? Evaluated;

    /// <summary>利用者に知らせたいこと（タイトル、本文、警告か）。</summary>
    public event EventHandler<(string Title, string Message, bool Warning)>? Notify;

    /// <summary>最後に判定したときの画面構成。</summary>
    public DisplaySnapshot? LastSnapshot { get; private set; }

    /// <param name="lidControlEnabled">設定の「蓋の設定を切り替える」が有効か。</param>
    public ClamshellController(DispatcherQueue dispatcher, BaselineStore store, nint hwnd, Func<bool> lidControlEnabled)
    {
        _store = store;
        _lidControlEnabled = lidControlEnabled;

        _sleep = new SleepHelper(dispatcher, hwnd, StillLidClosedWithoutExternal);
        _sleep.Failed += (_, message) => Notify?.Invoke(this, ("ClamshellWatcher", message, true));

        _debounceTimer = dispatcher.CreateTimer();
        _debounceTimer.Interval = Debounce;
        _debounceTimer.IsRepeating = false;
        _debounceTimer.Tick += (_, _) => Evaluate();

        _lidActionTimer = dispatcher.CreateTimer();
        _lidActionTimer.Interval = LidActionDelay;
        _lidActionTimer.IsRepeating = false;
        _lidActionTimer.Tick += (_, _) => PerformLidAction();

        // 通知の登録時にも AC / DC は届くが、それより前に表示する値として読んでおく。
        if (PowerNotifications.GetSystemPowerStatus(out var status))
        {
            _power = status.ACLineStatus switch
            {
                0 => PowerSource.Battery,
                1 => PowerSource.Ac,
                _ => PowerSource.Unknown,
            };
        }
    }

    public bool Paused => _store.Paused;

    /// <summary>
    /// 蓋の設定を切り替えない状態か。全体の一時停止中か、設定で蓋の機能を切っているとき。
    /// このときは既存の設定に戻し、蓋を閉じたときの代わりの動作もしない。
    /// </summary>
    private bool LidSuspended => _store.Paused || !_lidControlEnabled();

    // ------------------------------------------------------------------
    // 通知の受け口
    // ------------------------------------------------------------------

    public void OnPowerSource(uint value)
    {
        var next = value switch
        {
            0 => PowerSource.Ac,
            1 => PowerSource.Battery,
            2 => PowerSource.ShortTerm,
            _ => PowerSource.Unknown,
        };

        if (next != _power) Logger.Info($"電源: {StatusText.Power(_power)} → {StatusText.Power(next)}");

        _power = next;
        RequestEvaluate();
    }

    public void OnLidState(uint value)
    {
        var next = value switch
        {
            0 => LidState.Closed,
            1 => LidState.Open,
            _ => LidState.Unknown,
        };

        if (next != _lid) Logger.Info($"カバー: {StatusText.Lid(_lid)} → {StatusText.Lid(next)}");

        _lid = next;

        // 蓋が開いたら、代わりに眠らせる予定はすべて取りやめる。判定を待たない。
        if (next != LidState.Closed) CancelLidAction();

        RequestEvaluate();
    }

    public void OnActiveScheme(Guid scheme)
    {
        if (_scheme is { } previous && previous != scheme)
        {
            Logger.Info($"電源プランの切り替えを通知 {previous} → {scheme}");
        }

        RequestEvaluate();
    }

    /// <summary>判定を予約する。続けて呼ばれたら最後の呼び出しから数え直す。</summary>
    public void RequestEvaluate()
    {
        _debounceTimer.Stop();
        _debounceTimer.Start();
    }

    /// <summary>待たずに判定する。起動直後と、一時停止の切り替えで使う。</summary>
    public void EvaluateNow()
    {
        _debounceTimer.Stop();
        Evaluate();
    }

    public void SetPaused(bool paused)
    {
        if (_store.Paused == paused) return;

        _store.Paused = paused;
        Logger.Info(paused ? "一時停止しました" : "再開しました");

        if (paused)
        {
            CancelLidAction();
            BaselineRestorer.RestoreAll(_store);
        }

        EvaluateNow();
    }

    /// <summary>設定の「蓋の設定を切り替える」が変わったときに呼ぶ。</summary>
    public void OnLidControlSettingChanged()
    {
        Logger.Info(_lidControlEnabled() ? "蓋の設定の切り替えを有効にしました" : "蓋の設定の切り替えを無効にしました");

        if (LidSuspended)
        {
            CancelLidAction();
            BaselineRestorer.RestoreAll(_store);
        }

        EvaluateNow();
    }

    // ------------------------------------------------------------------
    // 判定
    // ------------------------------------------------------------------

    private void Evaluate()
    {
        var error = LidPolicy.TryGetActiveScheme(out var scheme);
        if (error != ERROR_SUCCESS)
        {
            Logger.ApiError("PowerGetActiveScheme", error);
            _currentAction = null;
            Publish();
            return;
        }

        // 通知が届かなくても、ここで切り替わりに気付ける。
        // 前のプランに 0 を書いたままにしない。アクティブでないので PowerSetActiveScheme は呼ばない。
        if (_scheme is { } previous && previous != scheme)
        {
            Logger.Info($"電源プランが切り替わりました {previous} → {scheme}");

            if (_store.Get(previous) is { Overridden: true } previousState)
            {
                Restore(previous, previousState, activate: false);
            }
        }

        _scheme = scheme;

        error = LidPolicy.TryReadAc(scheme, out var current);
        if (error != ERROR_SUCCESS)
        {
            Logger.ApiError("PowerReadACValueIndex", error, $"scheme={scheme}");
            _currentAction = null;
            Publish();
            return;
        }

        var state = _store.Get(scheme);
        if (state is null)
        {
            state = new SchemeState { Baseline = current };
            _store.Set(scheme, state);
            Logger.Info($"既存の設定を記録しました scheme={scheme} {LidAction.Name(current)}");
        }

        var snapshot = _detector.Detect();
        LastSnapshot = snapshot;

        var external = snapshot?.HasExternal;
        if (external != _external)
        {
            Logger.Info($"外部ディスプレイ: {StatusText.External(_external)} → {StatusText.External(external)}");
            _external = external;
        }

        if (LidSuspended)
        {
            state = FollowUser(scheme, state, current);
        }
        else if (external == true)
        {
            state = Override(scheme, state, current);
        }
        else
        {
            // 外部ディスプレイなし、または判定できなかった。どちらも baseline に戻す側へ倒す。
            state = FollowUser(scheme, state, current);
        }

        _currentAction = LidPolicy.TryReadAc(scheme, out var after) == ERROR_SUCCESS ? after : null;
        _baseline = state.Baseline;

        TrackLidAction(external);
        Publish();
        Evaluated?.Invoke(this, snapshot);
    }

    /// <summary>
    /// 外部ディスプレイがある。0（何もしない）を書く。
    /// 今の値が 0 でなければ、それは利用者の設定（初めて上書きする、または上書き中に利用者が変えた）。
    /// baseline として覚えてから書く。
    /// </summary>
    private SchemeState Override(Guid scheme, SchemeState state, uint current)
    {
        if (current == LidAction.DoNothing)
        {
            // 上書きしていないのに 0 なら、利用者が自分で「何もしない」にしている。
            if (!state.Overridden && state.Baseline != current)
            {
                Logger.Info($"既存の設定が変わりました {LidAction.Name(state.Baseline)} → {LidAction.Name(current)}");
                state = state with { Baseline = current };
                _store.Set(scheme, state);
            }

            return state;
        }

        if (state.Overridden)
        {
            Logger.Info($"上書き中に設定が変更されました。新しい既存の設定として扱います {LidAction.Name(current)}");
        }

        // 書く前に「上書き中」を残す。書いた直後に落ちても、次の起動で戻せる。
        state = state with { Baseline = current, Overridden = true };
        _store.Set(scheme, state);

        var error = LidPolicy.TryWriteAc(scheme, LidAction.DoNothing, activate: true);
        if (error != ERROR_SUCCESS)
        {
            state = state with { Overridden = false };
            _store.Set(scheme, state);
            ReportWriteFailure(error);
            return state;
        }

        _accessDenied = false;
        return state;
    }

    /// <summary>
    /// 外部ディスプレイが無い（または一時停止中）。上書き中なら baseline に戻す。
    /// 上書きしていないのに値が違えば、利用者が設定を変えたので baseline を合わせる。
    /// </summary>
    private SchemeState FollowUser(Guid scheme, SchemeState state, uint current)
    {
        if (state.Overridden) return Restore(scheme, state, activate: true);

        if (current != state.Baseline)
        {
            Logger.Info($"既存の設定が変わりました {LidAction.Name(state.Baseline)} → {LidAction.Name(current)}");
            state = state with { Baseline = current };
            _store.Set(scheme, state);
        }

        return state;
    }

    private SchemeState Restore(Guid scheme, SchemeState state, bool activate)
    {
        var error = LidPolicy.TryWriteAc(scheme, state.Baseline, activate);
        if (error != ERROR_SUCCESS)
        {
            ReportWriteFailure(error);
            return state;
        }

        _accessDenied = false;
        state = state with { Overridden = false };
        _store.Set(scheme, state);
        return state;
    }

    private void ReportWriteFailure(uint error)
    {
        if (error != ERROR_ACCESS_DENIED) return;

        _accessDenied = true;
        if (_accessDeniedNotified) return;

        // 繰り返すとうるさいので、起動中に 1 回だけ知らせる。
        _accessDeniedNotified = true;
        Notify?.Invoke(this, (
            Strings.Notify_AccessDeniedTitle,
            Strings.Notify_AccessDenied,
            true));
    }

    // ------------------------------------------------------------------
    // 蓋が閉じたまま外部ディスプレイが外れたときの代行
    // ------------------------------------------------------------------

    private void TrackLidAction(bool? external)
    {
        // 判定できなかったときは「あり → なし」とはみなさない。誤って眠らせないため。
        if (external is null) return;

        if (external == true) CancelLidAction();

        var removed = _lastKnownExternal == true && external == false;
        _lastKnownExternal = external;

        if (!removed || LidSuspended) return;

        if (_lid != LidState.Closed)
        {
            // 蓋が開いているか、蓋の状態が分からない（蓋の無い端末を含む）。何もしない。
            return;
        }

        Logger.Info("蓋が閉じたまま外部ディスプレイが外れました");
        _lidActionScheduledAt = SleepAwareStamp.Now();
        _lidActionTimer.Stop();
        _lidActionTimer.Start();
    }

    private void PerformLidAction()
    {
        if (_lidActionScheduledAt.SleptSince(SleepTolerance))
        {
            Logger.Info("すでに眠っていたため、代わりの動作は行いません");
            return;
        }

        if (!StillLidClosedWithoutExternal())
        {
            Logger.Info("蓋が開いたか外部ディスプレイが戻ったため、代わりの動作は行いません");
            return;
        }

        var action = LidActionToPerform();
        Logger.Info($"既存の設定に従って代わりの動作を行います: {LidAction.Name(action)}（電源: {StatusText.Power(_power)}）");

        switch (action)
        {
            case LidAction.Sleep:
                _sleep.Sleep();
                break;

            case LidAction.Hibernate:
                _sleep.Hibernate();
                break;

            case LidAction.ShutDown:
                // 未保存の作業を失わせるおそれがあるので、自動では行わない。
                Notify?.Invoke(this, (
                    Strings.Notify_ShutDownSkippedTitle,
                    Strings.Notify_ShutDownSkipped,
                    true));
                break;
        }
    }

    /// <summary>
    /// Windows が今の電源で蓋を閉じたときに行う動作。
    /// バッテリー駆動なら DC の値（このアプリは書かないので、そのまま利用者の設定）、
    /// それ以外は AC の baseline。
    /// </summary>
    private uint? LidActionToPerform()
    {
        if (_scheme is not { } scheme) return _baseline;

        if (_power == PowerSource.Battery)
        {
            var error = LidPolicy.TryReadDc(scheme, out var dc);
            if (error == ERROR_SUCCESS) return dc;

            Logger.ApiError("PowerReadDCValueIndex", error, $"scheme={scheme}");
        }

        return _store.Get(scheme)?.Baseline ?? _baseline;
    }

    private bool StillLidClosedWithoutExternal() =>
        _lid == LidState.Closed && _lastKnownExternal == false && !LidSuspended;

    private void CancelLidAction()
    {
        _lidActionTimer.Stop();
        _sleep.Cancel();
    }

    // ------------------------------------------------------------------
    // 表示
    // ------------------------------------------------------------------

    private void Publish()
    {
        var next = new ClamshellStatus(
            _store.Paused, _external, _power, _lid, _currentAction, _baseline, _accessDenied);

        if (next == Status) return;

        Status = next;
        StatusChanged?.Invoke(this, next);
    }
}
