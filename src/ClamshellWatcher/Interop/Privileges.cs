using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// プロセスのトークンの特権を有効にする。
/// SetSuspendState は SE_SHUTDOWN_NAME 特権を要求する。持っていても既定では無効なので、呼ぶ前に有効にする。
/// https://learn.microsoft.com/en-us/windows/win32/secbp/changing-privileges-in-a-token
/// </summary>
internal static class Privileges
{
    /// <summary>SE_SHUTDOWN_NAME（winnt.h）。</summary>
    private const string SE_SHUTDOWN_NAME = "SeShutdownPrivilege";

    private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint SE_PRIVILEGE_ENABLED = 0x00000002;

    /// <summary>ERROR_NOT_ALL_ASSIGNED。AdjustTokenPrivileges は成功を返しつつ、これで「持っていない」を知らせる。</summary>
    private const int ERROR_NOT_ALL_ASSIGNED = 1300;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    /// <summary>TOKEN_PRIVILEGES（winnt.h）を特権 1 つぶんに固定したもの。</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES
    {
        public uint PrivilegeCount;
        public LUID Luid;
        public uint Attributes;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(nint processHandle, uint desiredAccess, out nint tokenHandle);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValueW(string? systemName, string name, out LUID luid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(
        nint tokenHandle, [MarshalAs(UnmanagedType.Bool)] bool disableAllPrivileges,
        ref TOKEN_PRIVILEGES newState, uint bufferLength, nint previousState, nint returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    /// <returns>有効にできたら 0。できなければ Win32 のエラーコード。</returns>
    internal static int EnableShutdownPrivilege()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token))
        {
            return Marshal.GetLastWin32Error();
        }

        try
        {
            if (!LookupPrivilegeValueW(null, SE_SHUTDOWN_NAME, out var luid))
            {
                return Marshal.GetLastWin32Error();
            }

            var privileges = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SE_PRIVILEGE_ENABLED,
            };

            if (!AdjustTokenPrivileges(token, false, ref privileges, 0, 0, 0))
            {
                return Marshal.GetLastWin32Error();
            }

            // 成功しても、特権そのものを持っていなければ ERROR_NOT_ALL_ASSIGNED が残る。
            var error = Marshal.GetLastWin32Error();
            return error == ERROR_NOT_ALL_ASSIGNED ? error : 0;
        }
        finally
        {
            CloseHandle(token);
        }
    }
}
