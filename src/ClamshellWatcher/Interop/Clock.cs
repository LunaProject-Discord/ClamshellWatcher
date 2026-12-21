using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// 「この間にシステムが眠っていたか」を見分けるための 2 つの時計。
///
/// GetTickCount64 は眠っていた時間も進む。QueryUnbiasedInterruptTime は進まない
/// （Learn: "does not include time the system spends in sleep or hibernation"）。
/// 両者の進み方の差が、その間に眠っていた時間になる。
/// </summary>
internal readonly struct SleepAwareStamp
{
    private readonly long _tick;
    private readonly ulong _unbiased;

    private SleepAwareStamp(long tick, ulong unbiased)
    {
        _tick = tick;
        _unbiased = unbiased;
    }

    public static SleepAwareStamp Now()
    {
        QueryUnbiasedInterruptTime(out var unbiased);
        return new SleepAwareStamp(Environment.TickCount64, unbiased);
    }

    /// <summary>
    /// この時点から今までに眠っていたか。
    /// 2 つの時計の精度の違いで数十ミリ秒はずれるので、余裕を持たせて判定する。
    /// </summary>
    public bool SleptSince(TimeSpan tolerance)
    {
        var now = Now();
        var wall = TimeSpan.FromMilliseconds(now._tick - _tick);

        // 100 ナノ秒単位。
        var awake = TimeSpan.FromTicks((long)(now._unbiased - _unbiased));

        return wall - awake > tolerance;
    }

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/realtimeapiset/nf-realtimeapiset-queryunbiasedinterrupttime</summary>
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryUnbiasedInterruptTime(out ulong unbiasedTime);
}
