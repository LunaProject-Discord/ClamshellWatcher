using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// 動作中の常駐（ClamshellWatcher.exe）を探して指示を送るための宣言。
/// コマンド引数の処理と、設定ウィンドウの両方から使う。
/// </summary>
internal static class CommandInterop
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint FindWindowW(string? lpClassName, string? lpWindowName);

    /// <summary>SMTO_ABORTIFHUNG。相手が応答しなければ待たずに戻る。</summary>
    internal const uint SMTO_ABORTIFHUNG = 0x0002;

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendmessagetimeoutw</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint SendMessageTimeoutW(
        nint hWnd, uint msg, nint wParam, nint lParam, uint flags, uint timeout, out nint result);

    /// <summary>
    /// コマンドに使うメッセージ番号を得る。
    /// https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerwindowmessagew
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint RegisterWindowMessageW(string lpString);
}
