using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// NumLock の状態を読み、切り替える。
///
/// 切り替えは NumLock キーを押して離したことにする（SendInput）。状態を直接書き換える API は無い。
/// Learn の keybd_event の例（NumLock の切り替え）と同じく、仮想キー VK_NUMLOCK・スキャンコード 0x45・
/// KEYEVENTF_EXTENDEDKEY の組で送る。
/// https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-keybd_event
/// https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput
///
/// ロック画面や UAC の確認画面が出ている間は、入力が届かず切り替わらない。
/// その場合は、ロックが解除されたときに合わせ直す（ClamshellApp）。
/// </summary>
internal static class Keyboard
{
    private const int VK_NUMLOCK = 0x90;
    private const ushort NUMLOCK_SCAN_CODE = 0x45;

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    /// <summary>
    /// NumLock が ON か。GetKeyState の下位ビットがトグルの状態。
    /// https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getkeystate
    ///
    /// // TODO: 実機確認。GetKeyState はスレッドの入力状態を返すため、キーボード入力を受けない
    /// // このスレッドで最新の状態が返るかを確かめる。食い違う場合は、切り替えたあとの確認（ログ）に出る。
    /// </summary>
    public static bool IsNumLockOn() => (GetKeyState(VK_NUMLOCK) & 1) != 0;

    /// <summary>NumLock キーを 1 回押して離す。</summary>
    /// <returns>2 つの入力がどちらも送れたら true。</returns>
    public static bool ToggleNumLock()
    {
        var inputs = new[]
        {
            KeyInput(0),
            KeyInput(KEYEVENTF_KEYUP),
        };

        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        return sent == inputs.Length;
    }

    private static INPUT KeyInput(uint flags) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = VK_NUMLOCK,
                wScan = NUMLOCK_SCAN_CODE,
                dwFlags = KEYEVENTF_EXTENDEDKEY | flags,
            },
        },
    };

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint cInputs, INPUT[] pInputs, int cbSize);

    /// <summary>INPUT（winuser.h）。x64 / arm64 では 40 バイト。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    /// <summary>INPUT のユニオン。いちばん大きい MOUSEINPUT に合わせる。</summary>
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    /// <summary>MOUSEINPUT（winuser.h）。ユニオンの大きさを合わせるためだけに持つ。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    /// <summary>KEYBDINPUT（winuser.h）。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    /// <summary>INPUT の大きさが SDK と一致しているか。食い違うと SendInput は黙って失敗する。</summary>
    public static string? VerifyLayout()
    {
        var size = Marshal.SizeOf<INPUT>();
        var expected = IntPtr.Size == 8 ? 40 : 28;
        return size == expected ? null : $"INPUT 構造体の大きさが想定と違います {size}（{expected}）";
    }
}
