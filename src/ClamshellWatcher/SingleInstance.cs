namespace ClamshellWatcher;

/// <summary>
/// 多重起動を防ぐ（TouchKeyboard の SingleInstance から Mutex の部分だけを持ってきたもの）。
///
/// 名前は Local\ ではなく Global\ にする。蓋を閉じたときの動作は端末全体の電源プランの
/// 設定なので、ユーザーを切り替えて別のセッションでもう 1 つ動くと、互いの書き込みを
/// 「利用者が設定を変えた」と取り違えて元の設定（baseline）が壊れる。
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Global\ClamshellWatcher.SingleInstance";

    private readonly Mutex? _mutex;
    private bool _disposed;

    /// <summary>このプロセスが唯一のインスタンスか。</summary>
    public bool IsFirst { get; }

    private SingleInstance(Mutex? mutex, bool owned)
    {
        _mutex = mutex;
        IsFirst = owned;
    }

    public static SingleInstance Acquire()
    {
        try
        {
            var mutex = new Mutex(initiallyOwned: true, MutexName, out var created);
            return new SingleInstance(mutex, created);
        }
        catch (UnauthorizedAccessException)
        {
            // 別のユーザーが（多くは昇格して）作った Mutex に、このユーザーは触れない。
            // つまり既に動いている。
            return new SingleInstance(null, false);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_mutex is null) return;

        if (IsFirst)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // 別スレッドから解放された場合。終了時なので無視してよい。
            }
        }

        _mutex.Dispose();
    }
}
