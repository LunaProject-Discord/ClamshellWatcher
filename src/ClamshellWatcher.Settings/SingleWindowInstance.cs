namespace ClamshellWatcher.SettingsApp;

/// <summary>
/// 設定ウィンドウを 1 つだけにする（TouchKeyboard の SingleInstance と同じ作り）。
/// 2 回目以降の起動は、開いているウィンドウを前に出す操作として伝える。
///
/// 常駐（Global\）と違い、こちらはユーザーごとに 1 つでよいので Local\ にする。
/// </summary>
internal sealed class SingleWindowInstance : IDisposable
{
    private const string MutexName = @"Local\ClamshellWatcher.Settings.SingleInstance";
    private const string ActivateEventName = @"Local\ClamshellWatcher.Settings.Activate";
    private const string StopEventName = @"Local\ClamshellWatcher.Settings.ListenerStop";

    private readonly Mutex _mutex;
    private EventWaitHandle? _activateEvent;
    private EventWaitHandle? _stopEvent;
    private bool _disposed;

    public bool IsFirst { get; }

    /// <summary>2 つ目が起動した。リスナースレッドから発火するので、UI はディスパッチャ経由で触ること。</summary>
    public event EventHandler? ActivateRequested;

    private SingleWindowInstance(Mutex mutex, bool owned)
    {
        _mutex = mutex;
        IsFirst = owned;
    }

    public static SingleWindowInstance Acquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var created);
        var instance = new SingleWindowInstance(mutex, created);

        if (created) instance.StartListening();
        else instance.RequestActivate();

        return instance;
    }

    private void StartListening()
    {
        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        _stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName);

        new Thread(Listen) { IsBackground = true, Name = "settings-single-instance" }.Start();
    }

    private void Listen()
    {
        var handles = new WaitHandle[] { _activateEvent!, _stopEvent! };

        while (WaitHandle.WaitAny(handles) == 0)
        {
            ActivateRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void RequestActivateCore()
    {
        if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var handle))
        {
            using (handle) handle.Set();
        }
    }

    private void RequestActivate()
    {
        try
        {
            RequestActivateCore();
        }
        catch (Exception)
        {
            // 開いている方が閉じる途中など。前に出せなくても、二重に開かないことは守れている。
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _stopEvent?.Set(); } catch (Exception) { /* 終了時なので無視 */ }

        _activateEvent?.Dispose();
        _stopEvent?.Dispose();

        if (IsFirst)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { /* 別スレッドから。無視 */ }
        }

        _mutex.Dispose();
    }
}
