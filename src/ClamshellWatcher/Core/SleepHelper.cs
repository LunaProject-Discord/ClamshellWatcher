using System.Runtime.InteropServices;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using ClamshellWatcher.Resources;
using Windows.System;

namespace ClamshellWatcher.Core;

/// <summary>
/// 蓋が閉じたまま外部ディスプレイが外れたときに、Windows が蓋を閉じたときに行うはずだった
/// 動作（スリープ・休止状態）を代わりに行う。
///
/// スリープは段階的に試す。
///   1. SetSuspendState(FALSE)。S3 の端末ならこれで眠る。
///   2. 失敗したら（Modern Standby の端末では ERROR_NOT_SUPPORTED になるという報告がある）
///      画面を消して、Modern Standby へ入るのを促す。
///   3. <see cref="FallbackDelay"/> 経っても「蓋が閉・外部なし」のままなら休止状態にする。
///      その間に眠っていた（＝Modern Standby に入った）なら取りやめる。
/// </summary>
internal sealed class SleepHelper
{
    /// <summary>画面を消してから休止状態に切り替えるまでの猶予。</summary>
    private static readonly TimeSpan FallbackDelay = TimeSpan.FromSeconds(30);

    /// <summary>この時間以上、2 つの時計がずれていたら「眠っていた」とみなす。</summary>
    private static readonly TimeSpan SleepTolerance = TimeSpan.FromSeconds(2);

    private readonly nint _hwnd;
    private readonly Func<bool> _stillApplies;
    private readonly DispatcherQueueTimer _fallbackTimer;

    private SleepAwareStamp _fallbackScheduledAt;

    /// <summary>休止状態にもできなかった。利用者に知らせるために使う。</summary>
    public event EventHandler<string>? Failed;

    /// <param name="hwnd">画面を消す WM_SYSCOMMAND を送る、自分のトップレベルウィンドウ。</param>
    /// <param name="stillApplies">「蓋が閉・外部なし・一時停止でない」がまだ続いているか。</param>
    public SleepHelper(DispatcherQueue dispatcher, nint hwnd, Func<bool> stillApplies)
    {
        _hwnd = hwnd;
        _stillApplies = stillApplies;

        _fallbackTimer = dispatcher.CreateTimer();
        _fallbackTimer.Interval = FallbackDelay;
        _fallbackTimer.IsRepeating = false;
        _fallbackTimer.Tick += (_, _) => OnFallback();
    }

    public void Sleep()
    {
        Cancel();

        if (TrySuspend(hibernate: false)) return;

        Logger.Info("スリープに入れませんでした。画面を消して Modern Standby への移行を待ちます");

        // 自分のウィンドウへ送る。HWND_BROADCAST に送ると、応答しないウィンドウで止まることがある。
        Win32Window.SendMessageW(_hwnd, Win32Window.WM_SYSCOMMAND, Win32Window.SC_MONITORPOWER, 2);

        _fallbackScheduledAt = SleepAwareStamp.Now();
        _fallbackTimer.Start();
    }

    public void Hibernate()
    {
        Cancel();

        if (!TrySuspend(hibernate: true))
        {
            Failed?.Invoke(this, Strings.Notify_HibernateFailed);
        }
    }

    /// <summary>蓋が開いた・外部ディスプレイが戻ったときに呼ぶ。</summary>
    public void Cancel()
    {
        if (!_fallbackTimer.IsRunning) return;

        _fallbackTimer.Stop();
        Logger.Info("休止状態への切り替えを取りやめました");
    }

    private void OnFallback()
    {
        // Modern Standby 中はアプリが止まり、復帰してからこのタイマーが発火する。
        // その場合は眠れていたので、ここで休止状態にしてはいけない。
        if (_fallbackScheduledAt.SleptSince(SleepTolerance))
        {
            Logger.Info("待っている間に眠っていたため、休止状態にはしません");
            return;
        }

        if (!_stillApplies())
        {
            Logger.Info("蓋が開いたか外部ディスプレイが戻ったため、休止状態にはしません");
            return;
        }

        Logger.Info($"{FallbackDelay.TotalSeconds:0} 秒待っても眠らなかったため、休止状態にします");

        if (!TrySuspend(hibernate: true))
        {
            Failed?.Invoke(this, Strings.Notify_SleepFailed);
        }
    }

    private static bool TrySuspend(bool hibernate)
    {
        var name = hibernate ? "休止状態" : "スリープ";

        var privilege = Privileges.EnableShutdownPrivilege();
        if (privilege != 0)
        {
            Logger.ApiError("AdjustTokenPrivileges(SeShutdownPrivilege)", privilege);
            return false;
        }

        Logger.Info($"{name}にします（SetSuspendState）");

        if (PowrProf.SetSuspendState(hibernate, false, false)) return true;

        Logger.ApiError($"SetSuspendState({name})", Marshal.GetLastWin32Error());
        return false;
    }
}
