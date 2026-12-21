using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// 電源設定とデバイスの変化を、ウィンドウメッセージとして受け取るための宣言。
/// </summary>
internal static class PowerNotifications
{
    // ------------------------------------------------------------------
    // 電源設定の通知
    // https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerpowersettingnotification
    // ------------------------------------------------------------------

    /// <summary>
    /// DEVICE_NOTIFY_WINDOW_HANDLE。通知を WM_POWERBROADCAST で受け取る（winuser.h）。
    /// 対話アプリはこれとウィンドウハンドルの組で登録する（Learn の hRecipient の説明）。
    /// </summary>
    internal const uint DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;

    /// <summary>WM_POWERBROADCAST（winuser.h）。https://learn.microsoft.com/en-us/windows/win32/power/wm-powerbroadcast</summary>
    internal const uint WM_POWERBROADCAST = 0x0218;

    /// <summary>
    /// PBT_POWERSETTINGCHANGE（winuser.h）。lParam は POWERBROADCAST_SETTING へのポインタ。
    /// https://learn.microsoft.com/en-us/windows/win32/power/pbt-powersettingchange
    /// </summary>
    internal const nint PBT_POWERSETTINGCHANGE = 0x8013;

    /// <summary>PBT_APMRESUMESUSPEND（winuser.h）。利用者の操作でスリープから復帰した。</summary>
    internal const nint PBT_APMRESUMESUSPEND = 0x0007;

    /// <summary>
    /// PBT_APMRESUMEAUTOMATIC（winuser.h）。スリープから復帰した（復帰の理由を問わず必ず届く）。
    /// https://learn.microsoft.com/en-us/windows/win32/power/pbt-apmresumeautomatic
    /// </summary>
    internal const nint PBT_APMRESUMEAUTOMATIC = 0x0012;

    /// <summary>
    /// GUID_ACDC_POWER_SOURCE（WinNT.h）。Data は DWORD：0=AC（PoAc）、1=バッテリー（PoDc）、2=UPS など（PoHot）。
    /// https://learn.microsoft.com/en-us/windows/win32/power/power-setting-guids
    /// </summary>
    internal static readonly Guid GUID_ACDC_POWER_SOURCE = new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

    /// <summary>
    /// GUID_LIDSWITCH_STATE_CHANGE（WinNT.h）。Data は DWORD：0=閉、1=開。
    /// 「蓋デバイスが見つかり、その状態が分かるまでは呼ばれない」と明記されている。
    /// 蓋の無い端末ではいつまでも届かない。
    /// https://learn.microsoft.com/en-us/windows/win32/power/power-setting-guids
    /// </summary>
    internal static readonly Guid GUID_LIDSWITCH_STATE_CHANGE = new("BA3E0F4D-B817-4094-A2D1-D56379E6A0F3");

    /// <summary>
    /// GUID_ACTIVE_POWERSCHEME（WinNT.h）。アクティブな電源プランが切り替わった。Data は新しいプランの GUID。
    /// Learn の Power Setting GUIDs の一覧には載っていない。WinNT.h の定義に従う。
    /// // TODO: 実機確認（届かなくても Evaluate のたびにアクティブなプランを読み直すので動作は保たれる）
    /// </summary>
    internal static readonly Guid GUID_ACTIVE_POWERSCHEME = new("31F9F286-5084-42FE-B720-2B0264993763");

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint RegisterPowerSettingNotification(
        nint hRecipient, ref Guid powerSettingGuid, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterPowerSettingNotification(nint handle);

    /// <summary>
    /// POWERBROADCAST_SETTING（winuser.h）の固定部分。Data は可変長なので後ろを直接読む。
    /// https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-powerbroadcast_setting
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct POWERBROADCAST_SETTING_HEADER
    {
        public Guid PowerSetting;
        public uint DataLength;
        // UCHAR Data[1]; がこの直後に続く。
    }

    /// <summary>POWERBROADCAST_SETTING の Data が始まる位置。GUID（16）＋ DataLength（4）。</summary>
    internal static readonly int PowerBroadcastDataOffset = Marshal.SizeOf<POWERBROADCAST_SETTING_HEADER>();

    // ------------------------------------------------------------------
    // デバイスインターフェースの到着・取り外し
    // https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerdevicenotificationw
    // ------------------------------------------------------------------

    /// <summary>WM_DEVICECHANGE（winuser.h）。https://learn.microsoft.com/en-us/windows/win32/devio/wm-devicechange</summary>
    internal const uint WM_DEVICECHANGE = 0x0219;

    /// <summary>DBT_DEVICEARRIVAL（Dbt.h）。</summary>
    internal const nint DBT_DEVICEARRIVAL = 0x8000;

    /// <summary>DBT_DEVICEREMOVECOMPLETE（Dbt.h）。</summary>
    internal const nint DBT_DEVICEREMOVECOMPLETE = 0x8004;

    /// <summary>DBT_DEVTYP_DEVICEINTERFACE（Dbt.h）。</summary>
    internal const uint DBT_DEVTYP_DEVICEINTERFACE = 0x00000005;

    /// <summary>
    /// GUID_DEVINTERFACE_MONITOR（ntddvdeo.h）。モニターのデバイスインターフェースクラス。
    /// https://learn.microsoft.com/en-us/windows-hardware/drivers/install/guid-devinterface-monitor
    /// </summary>
    internal static readonly Guid GUID_DEVINTERFACE_MONITOR = new("E6F07B5F-EE97-4A90-B076-33F57BF4EAA7");

    /// <summary>
    /// DEV_BROADCAST_DEVICEINTERFACE_W（Dbt.h）。登録時は dbcc_name を使わないので 1 文字ぶんだけ持つ。
    /// https://learn.microsoft.com/en-us/windows/win32/api/dbt/ns-dbt-dev_broadcast_deviceinterface_w
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DEV_BROADCAST_DEVICEINTERFACE_W
    {
        public uint dbcc_size;
        public uint dbcc_devicetype;
        public uint dbcc_reserved;
        public Guid dbcc_classguid;
        public char dbcc_name;
    }

    /// <summary>
    /// DEV_BROADCAST_HDR（Dbt.h）。WM_DEVICECHANGE の lParam の先頭。種別を見分けるのに使う。
    /// https://learn.microsoft.com/en-us/windows/win32/api/dbt/ns-dbt-dev_broadcast_hdr
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DEV_BROADCAST_HDR
    {
        public uint dbch_size;
        public uint dbch_devicetype;
        public uint dbch_reserved;
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint RegisterDeviceNotificationW(
        nint hRecipient, ref DEV_BROADCAST_DEVICEINTERFACE_W notificationFilter, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterDeviceNotification(nint handle);

    // ------------------------------------------------------------------
    // 起動時の電源の初期値
    // ------------------------------------------------------------------

    /// <summary>
    /// SYSTEM_POWER_STATUS（winbase.h）。
    /// https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-system_power_status
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SYSTEM_POWER_STATUS
    {
        /// <summary>0=オフライン（バッテリー）、1=オンライン（AC）、255=不明。</summary>
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
}
