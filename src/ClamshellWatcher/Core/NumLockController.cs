using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using ClamshellWatcher.Settings;
using Windows.System;

namespace ClamshellWatcher.Core;

/// <summary>
/// 接続先（表示中の外部モニターの組み合わせ）に合わせて NumLock を切り替える。
///
/// 切り替えるのは次のときだけ。
///   - 接続先が変わったとき
///   - 起動・スリープからの復帰・ロック解除・サインイン・設定の変更・機能の再開のとき（force）
/// 判定のたびに合わせ直すと、利用者が自分で NumLock キーを押しても次の判定で戻されてしまう。
///
/// どの設定に従うかは <see cref="NumLockResolver"/> が決める。
/// </summary>
internal sealed class NumLockController
{
    /// <summary>切り替えてから、本当に変わったかを確かめるまでの間。</summary>
    private static readonly TimeSpan VerifyDelay = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherQueueTimer _verifyTimer;

    /// <summary>最後に扱った接続先。null はまだ一度も扱っていない（起動直後）。</summary>
    private string? _lastKey;

    /// <summary>未接続 → 接続に変わる直前の NumLock の状態。「接続前に戻す」に使う。</summary>
    private bool? _beforeConnect;

    /// <summary>確かめるときに期待する状態。</summary>
    private bool _expected;

    private readonly string? _layoutError = Keyboard.VerifyLayout();

    public NumLockDecision? LastDecision { get; private set; }

    public bool? LastKnownState { get; private set; }

    /// <summary>NumLock の状態か、従う設定が変わった。</summary>
    public event EventHandler? Changed;

    public NumLockController(DispatcherQueue dispatcher)
    {
        _verifyTimer = dispatcher.CreateTimer();
        _verifyTimer.Interval = VerifyDelay;
        _verifyTimer.IsRepeating = false;
        _verifyTimer.Tick += (_, _) => Verify();

        if (_layoutError is not null) Logger.Error(_layoutError);
    }

    /// <param name="snapshot">今の画面構成。判定できなかったなら null（何もしない）。</param>
    /// <param name="settings">今の設定。</param>
    /// <param name="paused">全体の一時停止中か。</param>
    /// <param name="force">接続先が同じでも合わせ直すか。</param>
    /// <param name="reason">ログに出す、きっかけ。</param>
    public void Update(DisplaySnapshot? snapshot, AppSettings settings, bool paused, bool force, string reason)
    {
        if (snapshot is null) return;

        var monitors = snapshot.ExternalMonitors;
        var key = NumLockResolver.ConnectionKey(monitors);
        var changed = key != _lastKey;

        // 未接続から接続に変わるときは、切り替える前の状態を覚えておく。
        // 起動したときにすでに接続していた場合は、接続前の状態は分からない。
        if (changed && monitors.Count > 0 && _lastKey == string.Empty)
        {
            _beforeConnect = Keyboard.IsNumLockOn();
        }

        var decision = NumLockResolver.Resolve(settings.NumLock, monitors);
        var decisionChanged = decision != LastDecision;

        _lastKey = key;
        LastDecision = decision;
        LastKnownState = Keyboard.IsNumLockOn();

        if (!changed && !force)
        {
            if (decisionChanged) Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (paused || !settings.NumLockEnabled)
        {
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        var desired = decision.Action switch
        {
            NumLockAction.On => true,
            NumLockAction.Off => false,
            NumLockAction.Restore => _beforeConnect,
            _ => (bool?)null,
        };

        // 「接続前に戻す」は 1 回だけ使う。次に接続したときに、また覚え直す。
        if (monitors.Count == 0) _beforeConnect = null;

        if (desired is not { } on)
        {
            var why = decision.Action == NumLockAction.Restore ? "（接続前の状態が分からないため）" : string.Empty;
            Logger.Info($"NumLock: {reason} → {decision.Source}に従い、変えません{why}");
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        Apply(on, $"{reason} → {decision.Source}");
    }

    private void Apply(bool on, string why)
    {
        if (_layoutError is not null) return;

        var current = Keyboard.IsNumLockOn();
        if (current == on)
        {
            Logger.Info($"NumLock: {why}。すでに {(on ? "ON" : "OFF")} です");
            LastKnownState = current;
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (!Keyboard.ToggleNumLock())
        {
            // ロック画面や UAC の確認画面が出ていると送れない。ロック解除のときに合わせ直す。
            Logger.Warn($"NumLock: {why}。{(on ? "ON" : "OFF")} にしようとしましたが、キー入力を送れませんでした");
            return;
        }

        Logger.Info($"NumLock: {why}。{(on ? "ON" : "OFF")} にしました");

        _expected = on;
        _verifyTimer.Stop();
        _verifyTimer.Start();
    }

    private void Verify()
    {
        var actual = Keyboard.IsNumLockOn();
        LastKnownState = actual;

        if (actual != _expected)
        {
            Logger.Warn($"NumLock: 切り替えたあとの状態が {(actual ? "ON" : "OFF")} でした（期待は {(_expected ? "ON" : "OFF")}）");
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
