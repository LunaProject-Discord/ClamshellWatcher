using System.Runtime.InteropServices;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using Windows.System;
using Microsoft.Win32;

namespace ClamshellWatcher.Core;

/// <summary>
/// 判定に関わる OS の通知を受け取り、イベントとして流す。ポーリングはしない。
///
///   - 電源（AC / DC）と蓋の開閉、アクティブな電源プランの切り替え: RegisterPowerSettingNotification
///   - モニターの抜き差し: RegisterDeviceNotification(GUID_DEVINTERFACE_MONITOR)
///   - 画面構成の変化: SystemEvents.DisplaySettingsChanged と WM_DISPLAYCHANGE
///   - スリープからの復帰: PBT_APMRESUMEAUTOMATIC
///   - Windows のライト / ダークの切り替え: WM_SETTINGCHANGE（"ImmersiveColorSet"）
///   - サインアウト・シャットダウン（WM_ENDSESSION）、uninstall.ps1 からの終了要求（WM_CLOSE）
///   - コマンド引数（--pause など）からの指示（<see cref="AppCommands.Message"/>）
///
/// 受け口は表示しないトップレベルウィンドウにする。メッセージ専用ウィンドウ（HWND_MESSAGE）には
/// ブロードキャストが届かず WM_ENDSESSION を受け取れないうえ、FindWindow でも見つからない。
/// ウィンドウは UI スレッドで作るので、イベントはすべて UI スレッドで発火する。
/// </summary>
internal sealed class SystemWatcher : IDisposable
{
    private readonly DispatcherQueue _dispatcher;

    /// <summary>GC に回収されると WndProc が消えるため、デリゲートを保持する。</summary>
    private readonly Win32Window.WndProc _wndProc;

    private readonly List<nint> _powerNotifications = [];
    private nint _deviceNotification;
    private bool _disposed;

    public nint Handle { get; private set; }

    public event EventHandler<uint>? PowerSourceChanged;
    public event EventHandler<uint>? LidStateChanged;
    public event EventHandler<Guid>? ActiveSchemeChanged;

    /// <summary>画面構成が変わった可能性がある。引数は何が知らせてきたか（ログ用）。</summary>
    public event EventHandler<string>? DisplayMayHaveChanged;

    public event EventHandler? Resumed;

    /// <summary>ロックが解除された、またはサインインした。NumLock を合わせ直すのに使う。</summary>
    public event EventHandler? SessionUnlocked;
    public event EventHandler? SessionEnding;

    /// <summary>Windows のライト / ダークが切り替わったかもしれない（ジャンプリストのアイコンを合わせ直す）。</summary>
    public event EventHandler? ThemeChanged;
    public event EventHandler? CloseRequested;

    /// <summary>コマンド引数からの指示。受け取ったら true を返すこと。</summary>
    public event Func<AppCommand, bool>? CommandReceived;

    /// <summary>ウィンドウだけを作る。通知の登録は <see cref="Start"/> で行う。</summary>
    public SystemWatcher(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _wndProc = HandleMessage;

        CreateWindow();

        if (Handle == 0) Logger.ApiError("CreateWindowExW", Marshal.GetLastWin32Error());
    }

    /// <summary>
    /// 通知を登録する。
    /// 登録した時点で AC / DC と（分かっていれば）蓋の現在値が届くので、
    /// イベントを購読してから呼ぶこと。
    /// </summary>
    public void Start()
    {
        if (Handle == 0) return;

        // 管理者として動いていると、昇格していないコマンドからの指示が UIPI で落とされる。通しておく。
        AllowFromLowerIntegrity(AppCommands.Message);

        RegisterPowerSetting(PowerNotifications.GUID_ACDC_POWER_SOURCE, "GUID_ACDC_POWER_SOURCE");
        RegisterPowerSetting(PowerNotifications.GUID_LIDSWITCH_STATE_CHANGE, "GUID_LIDSWITCH_STATE_CHANGE");
        RegisterPowerSetting(PowerNotifications.GUID_ACTIVE_POWERSCHEME, "GUID_ACTIVE_POWERSCHEME");

        RegisterMonitorInterface();

        if (!Win32Window.WTSRegisterSessionNotification(Handle, Win32Window.NOTIFY_FOR_THIS_SESSION))
        {
            Logger.ApiError("WTSRegisterSessionNotification", Marshal.GetLastWin32Error());
        }

        // 別のスレッドから届くことがあるので、UI スレッドへ回す。
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    private void CreateWindow()
    {
        var instance = Win32Window.GetModuleHandleW(null);

        var cls = new Win32Window.WNDCLASSW
        {
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = instance,
            lpszClassName = AppCommands.WindowClassName,
        };

        // 既に登録済みでも失敗するだけなので戻り値は見ない。
        Win32Window.RegisterClassW(ref cls);

        // WS_POPUP の大きさ 0 で作り、ShowWindow はしない。WS_EX_TOOLWINDOW で Alt+Tab にも出さない。
        Handle = Win32Window.CreateWindowExW(
            Win32Window.WS_EX_TOOLWINDOW, AppCommands.WindowClassName, "ClamshellWatcher", Win32Window.WS_POPUP,
            0, 0, 0, 0, 0, 0, instance, 0);
    }

    private void AllowFromLowerIntegrity(uint message)
    {
        if (message == 0) return;

        if (!Win32Window.ChangeWindowMessageFilterEx(Handle, message, Win32Window.MSGFLT_ALLOW, 0))
        {
            Logger.ApiError($"ChangeWindowMessageFilterEx(0x{message:X})", Marshal.GetLastWin32Error());
        }
    }

    private void RegisterPowerSetting(Guid setting, string name)
    {
        var handle = PowerNotifications.RegisterPowerSettingNotification(
            Handle, ref setting, PowerNotifications.DEVICE_NOTIFY_WINDOW_HANDLE);

        if (handle == 0)
        {
            Logger.ApiError($"RegisterPowerSettingNotification({name})", Marshal.GetLastWin32Error());
            return;
        }

        _powerNotifications.Add(handle);
    }

    private void RegisterMonitorInterface()
    {
        var filter = new PowerNotifications.DEV_BROADCAST_DEVICEINTERFACE_W
        {
            dbcc_size = (uint)Marshal.SizeOf<PowerNotifications.DEV_BROADCAST_DEVICEINTERFACE_W>(),
            dbcc_devicetype = PowerNotifications.DBT_DEVTYP_DEVICEINTERFACE,
            dbcc_classguid = PowerNotifications.GUID_DEVINTERFACE_MONITOR,
        };

        _deviceNotification = PowerNotifications.RegisterDeviceNotificationW(
            Handle, ref filter, PowerNotifications.DEVICE_NOTIFY_WINDOW_HANDLE);

        if (_deviceNotification == 0)
        {
            Logger.ApiError("RegisterDeviceNotification(GUID_DEVINTERFACE_MONITOR)", Marshal.GetLastWin32Error());
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        _dispatcher.TryEnqueue(() => DisplayMayHaveChanged?.Invoke(this, "DisplaySettingsChanged"));

    private nint HandleMessage(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            switch (msg)
            {
                case PowerNotifications.WM_POWERBROADCAST:
                    OnPowerBroadcast(wParam, lParam);
                    return 1;

                case PowerNotifications.WM_DEVICECHANGE:
                    OnDeviceChange(wParam, lParam);
                    return 1;

                case Win32Window.WM_WTSSESSION_CHANGE:
                    if (wParam == Win32Window.WTS_SESSION_UNLOCK || wParam == Win32Window.WTS_SESSION_LOGON)
                    {
                        SessionUnlocked?.Invoke(this, EventArgs.Empty);
                    }

                    return 0;

                case Win32Window.WM_DISPLAYCHANGE:
                    DisplayMayHaveChanged?.Invoke(this, "WM_DISPLAYCHANGE");
                    break;

                case Win32Window.WM_SETTINGCHANGE:
                    if (lParam != 0 && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
                    {
                        ThemeChanged?.Invoke(this, EventArgs.Empty);
                    }

                    break;

                // サインアウト・シャットダウンは止めない。
                case Win32Window.WM_QUERYENDSESSION:
                    return 1;

                case Win32Window.WM_ENDSESSION:
                    if (wParam != 0) SessionEnding?.Invoke(this, EventArgs.Empty);
                    return 0;

                // uninstall.ps1 からの終了要求。
                // DefWindowProc に渡すとウィンドウだけが壊れるので、ここで止めて終了処理へ回す。
                case Win32Window.WM_CLOSE:
                    CloseRequested?.Invoke(this, EventArgs.Empty);
                    return 0;
            }

            if (AppCommands.Message != 0 && msg == AppCommands.Message)
            {
                if (!Enum.IsDefined(typeof(AppCommand), (int)wParam)) return 0;

                return CommandReceived?.Invoke((AppCommand)(int)wParam) == true ? 1 : 0;
            }
        }
        catch (Exception ex)
        {
            // ウィンドウプロシージャから例外を漏らすと、プロセスごと落ちる。
            Logger.Error($"メッセージ 0x{msg:X} の処理中に例外: {ex}");
        }

        return Win32Window.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void OnPowerBroadcast(nint wParam, nint lParam)
    {
        if (wParam == PowerNotifications.PBT_APMRESUMEAUTOMATIC || wParam == PowerNotifications.PBT_APMRESUMESUSPEND)
        {
            Resumed?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (wParam != PowerNotifications.PBT_POWERSETTINGCHANGE || lParam == 0) return;

        var header = Marshal.PtrToStructure<PowerNotifications.POWERBROADCAST_SETTING_HEADER>(lParam);
        var data = lParam + PowerNotifications.PowerBroadcastDataOffset;

        if (header.PowerSetting == PowerNotifications.GUID_ACDC_POWER_SOURCE && header.DataLength >= sizeof(uint))
        {
            PowerSourceChanged?.Invoke(this, (uint)Marshal.ReadInt32(data));
        }
        else if (header.PowerSetting == PowerNotifications.GUID_LIDSWITCH_STATE_CHANGE && header.DataLength >= sizeof(uint))
        {
            LidStateChanged?.Invoke(this, (uint)Marshal.ReadInt32(data));
        }
        else if (header.PowerSetting == PowerNotifications.GUID_ACTIVE_POWERSCHEME && header.DataLength >= 16)
        {
            ActiveSchemeChanged?.Invoke(this, Marshal.PtrToStructure<Guid>(data));
        }
    }

    private void OnDeviceChange(nint wParam, nint lParam)
    {
        if (wParam != PowerNotifications.DBT_DEVICEARRIVAL && wParam != PowerNotifications.DBT_DEVICEREMOVECOMPLETE) return;
        if (lParam == 0) return;

        var header = Marshal.PtrToStructure<PowerNotifications.DEV_BROADCAST_HDR>(lParam);
        if (header.dbch_devicetype != PowerNotifications.DBT_DEVTYP_DEVICEINTERFACE) return;

        var kind = wParam == PowerNotifications.DBT_DEVICEARRIVAL ? "接続" : "取り外し";
        DisplayMayHaveChanged?.Invoke(this, $"モニターの{kind}");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        foreach (var handle in _powerNotifications)
        {
            PowerNotifications.UnregisterPowerSettingNotification(handle);
        }

        _powerNotifications.Clear();

        if (_deviceNotification != 0)
        {
            PowerNotifications.UnregisterDeviceNotification(_deviceNotification);
            _deviceNotification = 0;
        }

        if (Handle != 0)
        {
            Win32Window.WTSUnRegisterSessionNotification(Handle);
            Win32Window.DestroyWindow(Handle);
            Handle = 0;
        }
    }
}
