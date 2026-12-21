using ClamshellWatcher.Interop;

namespace ClamshellWatcher.Core;

/// <summary>
/// コマンド引数や設定ウィンドウから、動作中の常駐へ送る指示。
/// 値はメッセージの wParam にそのまま載せるので、変えないこと。
/// </summary>
internal enum AppCommand
{
    Pause = 1,
    Resume = 2,
    Toggle = 3,
    Status = 4,
    Exit = 5,

    /// <summary>settings.json を読み直す。設定ウィンドウが保存したあとに送る。</summary>
    ReloadSettings = 6,

    /// <summary>サインイン時に起動するタスクを有効にする（設定ウィンドウの「起動時に実行」）。</summary>
    EnableAutoStart = 7,

    /// <summary>サインイン時に起動するタスクを無効にする。</summary>
    DisableAutoStart = 8,
}

/// <summary>
/// 動作中の常駐とのやりとり。
///
/// 受け手は SystemWatcher の非表示ウィンドウ。登録したメッセージ番号に、
/// <see cref="AppCommand"/> を wParam として送る。見つかるのは同じセッションのものだけ。
/// </summary>
internal static class AppCommands
{
    /// <summary>SystemWatcher のウィンドウクラス名。uninstall.ps1 もこの名前で探す。</summary>
    public const string WindowClassName = "ClamshellWatcher.SystemWatcher";

    /// <summary>コマンドに使うメッセージ番号。どちらの側でも同じ文字列から得る。</summary>
    public static uint Message { get; } = CommandInterop.RegisterWindowMessageW("ClamshellWatcher.Command");

    /// <summary>引数の名前と指示の対応。</summary>
    public static AppCommand? Parse(string argument) => argument.ToLowerInvariant() switch
    {
        "--pause" => AppCommand.Pause,
        "--resume" => AppCommand.Resume,
        "--toggle" => AppCommand.Toggle,
        "--status" => AppCommand.Status,
        "--exit" => AppCommand.Exit,
        _ => null,
    };

    /// <summary>このセッションで常駐が動いているか。</summary>
    public static bool IsRunning() => CommandInterop.FindWindowW(WindowClassName, null) != 0;

    /// <summary>動作中の常駐へ指示を送る。</summary>
    /// <returns>受け取られたら true。動いていない・応答しない場合は false。</returns>
    public static bool Send(AppCommand command)
    {
        var hwnd = CommandInterop.FindWindowW(WindowClassName, null);
        if (hwnd == 0 || Message == 0) return false;

        var sent = CommandInterop.SendMessageTimeoutW(
            hwnd, Message, (nint)command, 0, CommandInterop.SMTO_ABORTIFHUNG, 5000, out var result);

        return sent != 0 && result != 0;
    }
}
