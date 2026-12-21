using System.Runtime.InteropServices;

namespace ClamshellWatcher.Interop;

/// <summary>
/// CCD（Connecting and Configuring Displays）API の宣言。
/// 構造体は wingdi.h / Learn の定義どおりに並べ、大きさを <see cref="VerifyLayout"/> で確かめる。
/// </summary>
internal static class DisplayConfig
{
    /// <summary>QDC_ONLY_ACTIVE_PATHS（wingdi.h）。アクティブなパスだけを返す。</summary>
    internal const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;

    internal const int ERROR_SUCCESS = 0;
    internal const int ERROR_INSUFFICIENT_BUFFER = 122;

    // ------------------------------------------------------------------
    // DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY（wingdi.h）
    // https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ne-wingdi-displayconfig_video_output_technology
    // 内蔵パネルを表す 3 種だけを定数にする。これ以外は外部ディスプレイとして扱う。
    // ------------------------------------------------------------------

    /// <summary>DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED。eDP の内蔵パネル。</summary>
    internal const uint OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED = 11;

    /// <summary>DISPLAYCONFIG_OUTPUT_TECHNOLOGY_UDI_EMBEDDED。UDI の内蔵パネル。</summary>
    internal const uint OUTPUT_TECHNOLOGY_UDI_EMBEDDED = 13;

    /// <summary>DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL。種別を問わない内部接続。</summary>
    internal const uint OUTPUT_TECHNOLOGY_INTERNAL = 0x80000000;

    /// <summary>ログに出すための名前。値は上の Learn のページのとおり。</summary>
    internal static string OutputTechnologyName(uint value) => value switch
    {
        0xFFFFFFFF => "OTHER",
        0 => "HD15",
        1 => "SVIDEO",
        2 => "COMPOSITE_VIDEO",
        3 => "COMPONENT_VIDEO",
        4 => "DVI",
        5 => "HDMI",
        6 => "LVDS",
        8 => "D_JPN",
        9 => "SDI",
        10 => "DISPLAYPORT_EXTERNAL",
        11 => "DISPLAYPORT_EMBEDDED",
        12 => "UDI_EXTERNAL",
        13 => "UDI_EMBEDDED",
        14 => "SDTVDONGLE",
        15 => "MIRACAST",
        16 => "INDIRECT_WIRED",
        17 => "INDIRECT_VIRTUAL",
        18 => "DISPLAYPORT_USB_TUNNEL",
        0x80000000 => "INTERNAL",
        _ => $"0x{value:X8}",
    };

    // ------------------------------------------------------------------
    // 構造体
    // ------------------------------------------------------------------

    /// <summary>LUID（winnt.h）。</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    /// <summary>DISPLAYCONFIG_RATIONAL（wingdi.h）。</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DISPLAYCONFIG_RATIONAL
    {
        public uint Numerator;
        public uint Denominator;
    }

    /// <summary>
    /// DISPLAYCONFIG_PATH_SOURCE_INFO（wingdi.h）。20 バイト。
    /// modeInfoIdx は cloneGroupId / sourceModeInfoIdx とのユニオン（どれも UINT32）。
    /// https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_path_source_info
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DISPLAYCONFIG_PATH_SOURCE_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint statusFlags;
    }

    /// <summary>
    /// DISPLAYCONFIG_PATH_TARGET_INFO（wingdi.h）。48 バイト。
    /// modeInfoIdx は desktopModeInfoIdx / targetModeInfoIdx とのユニオン（どれも UINT32）。
    /// 列挙型（outputTechnology / rotation / scaling / scanLineOrdering）は 4 バイトの uint で持つ。
    /// targetAvailable は BOOL（4 バイト）。bool にすると blittable でなくなるので int にする。
    /// https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_path_target_info
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint outputTechnology;
        public uint rotation;
        public uint scaling;
        public DISPLAYCONFIG_RATIONAL refreshRate;
        public uint scanLineOrdering;
        public int targetAvailable;
        public uint statusFlags;
    }

    /// <summary>
    /// DISPLAYCONFIG_PATH_INFO（wingdi.h）。72 バイト。
    /// https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_path_info
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DISPLAYCONFIG_PATH_INFO
    {
        public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
        public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
        public uint flags;
    }

    /// <summary>
    /// DISPLAYCONFIG_MODE_INFO（wingdi.h）。64 バイト。
    /// 後半はユニオン（targetMode / sourceMode / desktopImageInfo）。最大の targetMode
    /// （DISPLAYCONFIG_VIDEO_SIGNAL_INFO、UINT64 を含む 48 バイト）に合わせて
    /// 16 バイト目から 48 バイトを確保する。
    ///
    /// 読むのは sourceMode の position だけ（メインディスプレイの判定に使う）。
    /// DISPLAYCONFIG_SOURCE_MODE は width(4) height(4) pixelFormat(4) position(POINTL, 8) の順なので、
    /// position.x はユニオンの先頭から 12 バイト目（構造体の 28 バイト目）、y は 32 バイト目。
    /// https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_mode_info
    /// https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_source_mode
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct DISPLAYCONFIG_MODE_INFO
    {
        /// <summary>DISPLAYCONFIG_MODE_INFO_TYPE。<see cref="MODE_INFO_TYPE_SOURCE"/> のときだけ sourceMode を読む。</summary>
        [FieldOffset(0)] public uint infoType;
        [FieldOffset(4)] public uint id;
        [FieldOffset(8)] public LUID adapterId;

        /// <summary>ユニオンの先頭。UINT64 を含むので 8 バイト境界に置かれる。</summary>
        [FieldOffset(16)] public ulong unionStart;

        /// <summary>sourceMode.position.x（デスクトップ上の左上の座標）。</summary>
        [FieldOffset(28)] public int sourcePositionX;

        /// <summary>sourceMode.position.y。</summary>
        [FieldOffset(32)] public int sourcePositionY;
    }

    /// <summary>DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE（wingdi.h）。</summary>
    internal const uint MODE_INFO_TYPE_SOURCE = 1;

    /// <summary>
    /// DISPLAYCONFIG_PATH_SOURCE_INFO.modeInfoIdx が「モード無し」を表す値（DISPLAYCONFIG_PATH_MODE_IDX_INVALID）。
    /// </summary>
    internal const uint PATH_MODE_IDX_INVALID = 0xFFFFFFFF;

    // ------------------------------------------------------------------
    // モニターの名前とデバイスパス
    // https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_target_device_name
    // ------------------------------------------------------------------

    /// <summary>DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME（wingdi.h）。</summary>
    internal const uint DEVICE_INFO_GET_TARGET_NAME = 2;

    /// <summary>
    /// DISPLAYCONFIG_DEVICE_INFO_HEADER（wingdi.h）。20 バイト。
    /// https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-displayconfig_device_info_header
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DISPLAYCONFIG_DEVICE_INFO_HEADER
    {
        public uint type;
        public uint size;
        public LUID adapterId;
        public uint id;
    }

    /// <summary>
    /// DISPLAYCONFIG_TARGET_DEVICE_NAME（wingdi.h）。420 バイト。
    /// flags は DISPLAYCONFIG_TARGET_DEVICE_NAME_FLAGS（UINT32 のユニオン）。
    /// monitorDevicePath にはモニターのデバイスインスタンスのパスが入る
    /// （例: \\?\DISPLAY#GSM5B7F#...#{e6f07b5f-...}）。これをモニターの ID にする。
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags;
        public uint outputTechnology;
        public ushort edidManufactureId;
        public ushort edidProductCodeId;
        public uint connectorInstance;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string monitorFriendlyDeviceName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string monitorDevicePath;
    }

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-displayconfiggetdeviceinfo</summary>
    [DllImport("user32.dll")]
    internal static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);

    // ------------------------------------------------------------------
    // 関数
    // ------------------------------------------------------------------

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getdisplayconfigbuffersizes</summary>
    [DllImport("user32.dll")]
    internal static extern int GetDisplayConfigBufferSizes(
        uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    /// <summary>
    /// https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-querydisplayconfig
    /// QDC_ONLY_ACTIVE_PATHS では currentTopologyId に NULL を渡す。
    /// </summary>
    [DllImport("user32.dll")]
    internal static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
        ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
        nint currentTopologyId);

    /// <summary>
    /// 構造体の大きさが SDK と一致しているかを確かめる。
    /// 食い違うと QueryDisplayConfig は配列を誤って解釈し、判定が黙って狂う。
    /// </summary>
    /// <returns>一致しなければその内容。一致すれば null。</returns>
    internal static string? VerifyLayout()
    {
        var path = Marshal.SizeOf<DISPLAYCONFIG_PATH_INFO>();
        var mode = Marshal.SizeOf<DISPLAYCONFIG_MODE_INFO>();
        var name = Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>();

        return path == 72 && mode == 64 && name == 420
            ? null
            : $"DISPLAYCONFIG 構造体の大きさが想定と違います path={path}（72） mode={mode}（64） targetName={name}（420）";
    }
}
