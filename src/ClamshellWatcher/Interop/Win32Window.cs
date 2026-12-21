using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// 通知を受け取る非表示のトップレベルウィンドウ（SystemWatcher）と、
/// コマンド引数から動作中のアプリへ指示を送るための宣言。
/// </summary>
internal static class Win32Window
{
    internal delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WNDCLASSW
    {
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern ushort RegisterClassW(ref WNDCLASSW lpWndClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateWindowExW(
        uint dwExStyle, string lpClassName, string? lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint DefWindowProcW(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandleW(string? lpModuleName);

    /// <summary>
    /// メッセージ専用ウィンドウ（HWND_MESSAGE）にはブロードキャスト（WM_ENDSESSION）が届かず、
    /// FindWindow でも見つからない。表示しないだけの普通のトップレベルウィンドウにする。
    /// </summary>
    internal const uint WS_POPUP = 0x80000000;
    internal const uint WS_EX_TOOLWINDOW = 0x00000080;

    internal const uint WM_CLOSE = 0x0010;
    internal const uint WM_QUERYENDSESSION = 0x0011;
    internal const uint WM_ENDSESSION = 0x0016;
    internal const uint WM_DISPLAYCHANGE = 0x007E;

    /// <summary>システムの設定が変わった。lParam が "ImmersiveColorSet" なら、ライト / ダークの切り替え。</summary>
    internal const uint WM_SETTINGCHANGE = 0x001A;
    internal const uint WM_SYSCOMMAND = 0x0112;

    /// <summary>
    /// SC_MONITORPOWER。lParam=2 で画面を消す。DefWindowProc がトップレベルウィンドウで処理する。
    /// https://learn.microsoft.com/en-us/windows/win32/menurc/wm-syscommand
    /// </summary>
    internal const nint SC_MONITORPOWER = 0xF170;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint SendMessageW(nint hWnd, uint msg, nint wParam, nint lParam);

    // ------------------------------------------------------------------
    // セッションの通知（ロック解除・サインイン）
    // https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsregistersessionnotification
    // ------------------------------------------------------------------

    /// <summary>NOTIFY_FOR_THIS_SESSION（wtsapi32.h）。自分のセッションの変化だけを受け取る。</summary>
    internal const uint NOTIFY_FOR_THIS_SESSION = 0;

    /// <summary>WM_WTSSESSION_CHANGE。https://learn.microsoft.com/en-us/windows/win32/termserv/wm-wtssession-change</summary>
    internal const uint WM_WTSSESSION_CHANGE = 0x02B1;

    internal const nint WTS_SESSION_LOGON = 0x5;
    internal const nint WTS_SESSION_UNLOCK = 0x8;

    [DllImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool WTSRegisterSessionNotification(nint hWnd, uint dwFlags);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool WTSUnRegisterSessionNotification(nint hWnd);

    // FindWindow・SendMessageTimeout・RegisterWindowMessage は、設定ウィンドウとも共有するので
    // ClamshellWatcher.Common の CommandInterop にある。

    // ------------------------------------------------------------------
    // メッセージループ
    // https://learn.microsoft.com/en-us/windows/win32/winmsg/using-messages-and-message-queues
    //
    // ウィンドウも UI フレームワークも持たないので、自分で回す。
    // Windows.System.DispatcherQueue（タイマーと UI スレッドへの受け渡しに使う）も、
    // このスレッドでメッセージが回っていることを前提にしている。
    // ------------------------------------------------------------------

    /// <summary>MSG（winuser.h）。https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-msg</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct MSG
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public int ptX;
        public int ptY;
        public uint lPrivate;
    }

    /// <returns>WM_QUIT なら 0、エラーなら -1、それ以外は 0 以外。</returns>
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern int GetMessageW(out MSG msg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool TranslateMessage(ref MSG msg);

    [DllImport("user32.dll")]
    internal static extern nint DispatchMessageW(ref MSG msg);

    /// <summary>MSGFLT_ALLOW。</summary>
    internal const uint MSGFLT_ALLOW = 1;

    /// <summary>
    /// 権限の低いプロセスから、このウィンドウへのメッセージを通す（UIPI の例外）。
    ///
    /// アプリは管理者として動くことがある。そのままでは、昇格していないコマンドプロンプトから
    /// 起動した ClamshellWatcher.exe --pause などの指示が UIPI で落とされる。
    /// https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changewindowmessagefilterex
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ChangeWindowMessageFilterEx(
        nint hwnd, uint message, uint action, nint pChangeFilterStruct);
}
