using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// 電源プランの読み書きとスリープ（powrprof.dll）。powercfg.exe は使わない。
/// </summary>
internal static class PowrProf
{
    internal const uint ERROR_SUCCESS = 0;
    internal const uint ERROR_ACCESS_DENIED = 5;

    /// <summary>
    /// GUID_SYSTEM_BUTTON_SUBGROUP（WinNT.h）。電源ボタンとカバーのサブグループ。powercfg の別名は SUB_BUTTONS。
    /// https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/power-button-and-lid-settings
    /// </summary>
    internal static readonly Guid GUID_SYSTEM_BUTTON_SUBGROUP = new("4F971E89-EEBD-4455-A8DE-9E59040E7347");

    /// <summary>
    /// GUID_LIDCLOSE_ACTION（WinNT.h）。カバーを閉じたときの動作。powercfg の別名は LIDACTION。
    /// 値は ClamshellWatcher.Common の <see cref="Core.LidAction"/> を参照。
    /// https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/power-button-and-lid-settings-lid-switch-close-action
    /// </summary>
    internal static readonly Guid GUID_LIDCLOSE_ACTION = new("5CA83367-6E45-459F-A27B-476B1D01C936");

    /// <summary>
    /// 受け取ったポインタは LocalFree で解放する（Learn の Remarks）。
    /// https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powergetactivescheme
    /// </summary>
    [DllImport("powrprof.dll")]
    internal static extern uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuid);

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powerreadacvalueindex</summary>
    [DllImport("powrprof.dll")]
    internal static extern uint PowerReadACValueIndex(
        nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid, out uint acValueIndex);

    /// <summary>
    /// バッテリー駆動時の値。読むだけで、書くことはしない（DC 側の設定には触れない）。
    /// 蓋が閉じたまま外部ディスプレイとともに電源も外れたとき、Windows が行うはずの動作を知るのに使う。
    /// https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powerreaddcvalueindex
    /// </summary>
    [DllImport("powrprof.dll")]
    internal static extern uint PowerReadDCValueIndex(
        nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid, out uint dcValueIndex);

    /// <summary>
    /// アクティブなプランへ書いても、PowerSetActiveScheme を呼び直すまで反映されない。
    /// https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powerwriteacvalueindex
    /// </summary>
    [DllImport("powrprof.dll")]
    internal static extern uint PowerWriteACValueIndex(
        nint rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid, uint acValueIndex);

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/powersetting/nf-powersetting-powersetactivescheme</summary>
    [DllImport("powrprof.dll")]
    internal static extern uint PowerSetActiveScheme(nint userRootPowerKey, ref Guid schemeGuid);

    /// <summary>
    /// 呼び出し元は SE_SHUTDOWN_NAME 特権を有効にしておく必要がある（Learn の Remarks）。
    /// <see cref="Privileges.EnableShutdownPrivilege"/> を先に呼ぶ。
    /// bForce は「効果なし」と明記されている。
    /// https://learn.microsoft.com/en-us/windows/win32/api/powrprof/nf-powrprof-setsuspendstate
    /// </summary>
    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool SetSuspendState(
        [MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool force,
        [MarshalAs(UnmanagedType.U1)] bool wakeupEventsDisabled);

    [DllImport("kernel32.dll")]
    internal static extern nint LocalFree(nint hMem);
}
