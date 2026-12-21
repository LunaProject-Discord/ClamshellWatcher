using System.Runtime.InteropServices;
using Windows.System;

namespace ClamshellWatcher.Interop;

/// <summary>
/// 今のスレッドに Windows.System.DispatcherQueue を作る。
///
/// WinUI（Windows App SDK）の DispatcherQueueController.CreateOnCurrentThread に当たるものが、
/// OS の WinRT 投影には無い。OS 側の作り方は CoreMessaging.dll の CreateDispatcherQueueController。
/// https://learn.microsoft.com/en-us/windows/win32/api/dispatcherqueue/nf-dispatcherqueue-createdispatcherqueuecontroller
///
/// DQTYPE_THREAD_CURRENT で作ったキューは、呼び出したスレッドでメッセージループが
/// 回っていることを前提に動く（ClamshellApp.RunMessageLoop）。
/// </summary>
internal static class DispatcherQueueInterop
{
    /// <summary>DISPATCHERQUEUE_THREAD_TYPE（dispatcherqueue.h）。DQTYPE_THREAD_CURRENT。</summary>
    private const int DQTYPE_THREAD_CURRENT = 2;

    /// <summary>DISPATCHERQUEUE_THREAD_APARTMENTTYPE（dispatcherqueue.h）。DQTAT_COM_NONE。既存の STA をそのまま使う。</summary>
    private const int DQTAT_COM_NONE = 0;

    /// <summary>DispatcherQueueOptions（dispatcherqueue.h）。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int dwSize;
        public int threadType;
        public int apartmentType;
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(
        DispatcherQueueOptions options, out nint dispatcherQueueController);

    /// <summary>
    /// 今のスレッドに DispatcherQueue を作る。返したコントローラーは、使い終わるまで参照を持っておくこと。
    /// </summary>
    public static DispatcherQueueController CreateOnCurrentThread()
    {
        var options = new DispatcherQueueOptions
        {
            dwSize = Marshal.SizeOf<DispatcherQueueOptions>(),
            threadType = DQTYPE_THREAD_CURRENT,
            apartmentType = DQTAT_COM_NONE,
        };

        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out var pointer));

        try
        {
            // FromAbi は参照を自分で 1 つ持つので、受け取った分は下で手放す。
            return DispatcherQueueController.FromAbi(pointer);
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }
}
