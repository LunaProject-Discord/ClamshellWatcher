using Microsoft.Win32;
using System.Runtime.InteropServices;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Resources;

namespace ClamshellWatcher.Interop;

/// <summary>
/// タスクバーのジャンプリスト（アイコンを右クリックしたときのメニュー）に、アプリのタスクを登録する。
///
/// 「一時停止／再開」などを、スタートメニューの専用のショートカットではなく、アプリのタスクとして出す。
/// パッケージ化していないアプリは WinRT の JumpList を使えないので、シェルの COM API
/// （ICustomDestinationList）で登録する。
/// https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-icustomdestinationlist
///
/// ジャンプリストは AppUserModelID ごとにシェルが覚えている。設定ウィンドウのプロセス・スタートメニューの
/// ショートカット・トースト通知と同じ ID（<see cref="AppUserModelId"/>）に対して登録する。
/// </summary>
internal static class JumpList
{
    /// <summary>アプリの AppUserModelID。トースト通知・スタートメニューのショートカット・設定ウィンドウで共通。</summary>
    public const string AppUserModelId = "LunaProject.ClamshellWatcher";

    /// <summary>ジャンプリストのタスク 1 つ。</summary>
    /// <param name="Title">メニューに出す名前。</param>
    /// <param name="Exe">起動する実行ファイル。</param>
    /// <param name="Arguments">引数。</param>
    /// <param name="Description">ポインターを合わせたときの説明。</param>
    /// <param name="Icon">アイコンの名前（Assets\Tasks\〈Light|Dark〉\〈名前〉.ico。tools\make-task-icons.ps1 で作る）。</param>
    private sealed record JumpTask(string Title, string Exe, string Arguments, string Description, string Icon);

    /// <summary>
    /// 今の状態に合わせたタスク。一時停止中なら「再開」、動作中なら「一時停止」を出す
    /// （切り替えの 1 項目にするより、押すと何が起きるかが名前とアイコンで分かる）。
    /// </summary>
    private static JumpTask[] TasksFor(string residentExe, bool paused)
    {
        var folder = Path.GetDirectoryName(residentExe) ?? string.Empty;
        var settingsExe = Path.Combine(folder, "ClamshellWatcher.Settings.exe");

        var tasks = new List<JumpTask>
        {
            paused
                ? new(Strings.JumpList_Resume, residentExe, "--resume", Strings.JumpList_ResumeDescription, "Resume")
                : new(Strings.JumpList_Pause, residentExe, "--pause", Strings.JumpList_PauseDescription, "Pause"),
            new(Strings.JumpList_Status, residentExe, "--status", Strings.JumpList_StatusDescription, "Status"),
        };

        if (File.Exists(settingsExe))
        {
            tasks.Add(new(Strings.JumpList_Settings, settingsExe, string.Empty, Strings.JumpList_SettingsDescription, "Settings"));
        }

        return [.. tasks];
    }

    /// <summary>
    /// このプロセスのウィンドウに、アプリの AppUserModelID を付ける。
    /// 付けないと、タスクバーは exe のパスから別の ID を作り、ジャンプリストもアイコンも
    /// スタートメニューのショートカットと結び付かない。ウィンドウを作る前に呼ぶ。
    /// https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-setcurrentprocessexplicitappusermodelid
    /// </summary>
    public static void UseForCurrentProcess()
    {
        var hr = SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        if (hr != 0) Logger.ApiError("SetCurrentProcessExplicitAppUserModelID", hr);
    }

    [DllImport("shell32.dll")]
    private static extern int SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string appId);

    /// <summary>
    /// タスクを登録する（前の登録は置き換わる）。登録できなくても動作には影響しないので、失敗はログだけ。
    /// </summary>
    /// <param name="residentExe">常駐（ClamshellWatcher.exe）の場所。</param>
    /// <param name="paused">一時停止中か。「一時停止」と「再開」のどちらを出すかが変わる。</param>
    public static void Register(string residentExe, bool paused)
    {
        if (!File.Exists(residentExe))
        {
            Logger.Warn($"ジャンプリスト: 常駐の実行ファイルが見つかりません: {residentExe}");
            return;
        }

        try
        {
            var list = (ICustomDestinationList)new DestinationList();
            list.SetAppID(AppUserModelId);

            var removedIid = typeof(IObjectArray).GUID;
            list.BeginList(out _, ref removedIid, out _);

            var tasks = (IObjectCollection)new EnumerableObjectCollection();
            foreach (var task in TasksFor(residentExe, paused))
            {
                tasks.AddObject(CreateLink(task));
            }

            list.AddUserTasks((IObjectArray)tasks);
            list.CommitList();
        }
        catch (Exception ex)
        {
            Logger.Warn($"ジャンプリストを登録できませんでした: {ex.Message}");
        }
    }

    /// <summary>
    /// タスクバー・スタートなど、Windows 側の表示がライトかどうか。
    /// ジャンプリストはアプリのモード（AppsUseLightTheme）ではなく、こちらに従う。
    /// </summary>
    private static bool SystemUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
        }
        catch
        {
            return false; // 既定はダーク
        }
    }

    private static IShellLinkW CreateLink(JumpTask task)
    {
        var folder = Path.GetDirectoryName(task.Exe) ?? string.Empty;

        // タスクごとのアイコン。Segoe Fluent Icons の記号を単色で描いたもので、
        // タスクバー（ジャンプリスト）のライト / ダークに合わせて、見える色の方を使う。
        // 無ければ（開発中の古い出力など）exe のアイコンにする。
        var theme = SystemUsesLightTheme() ? "Light" : "Dark";
        var icon = Path.Combine(folder, "Assets", "Tasks", theme, $"{task.Icon}.ico");
        if (!File.Exists(icon)) icon = task.Exe;

        var link = (IShellLinkW)new ShellLink();
        link.SetPath(task.Exe);
        link.SetArguments(task.Arguments);
        link.SetDescription(task.Description);
        link.SetIconLocation(icon, 0);
        link.SetWorkingDirectory(folder);

        // ジャンプリストに出す名前は、ショートカットの PKEY_Title。
        var store = (IPropertyStore)link;
        var key = PKEY_Title;
        var value = new PropVariant { vt = VT_LPWSTR, pointer = Marshal.StringToCoTaskMemUni(task.Title) };

        try
        {
            store.SetValue(ref key, ref value);
            store.Commit();
        }
        finally
        {
            PropVariantClear(ref value);
        }

        return link;
    }

    // ------------------------------------------------------------------
    // 宣言（shobjidl_core.h / propsys.h / propkey.h）
    // ------------------------------------------------------------------

    /// <summary>CLSID_DestinationList</summary>
    [ComImport, Guid("77F10CF0-3DB5-4966-B520-B7C54FD35ED6")]
    private class DestinationList;

    /// <summary>CLSID_EnumerableObjectCollection</summary>
    [ComImport, Guid("2D3468C1-36A7-43B6-AC24-D3F02FD9607A")]
    private class EnumerableObjectCollection;

    /// <summary>CLSID_ShellLink</summary>
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-icustomdestinationlist</summary>
    [ComImport, Guid("6332DEBF-87B5-4670-90C0-5E57B408A49E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICustomDestinationList
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);
        void BeginList(out uint pcMinSlots, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        void AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string pszCategory, IObjectArray poa);
        void AppendKnownCategory(int category);
        void AddUserTasks(IObjectArray poa);
        void CommitList();
        void GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        void DeleteList([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);
        void AbortList();
    }

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/objectarray/nn-objectarray-iobjectarray</summary>
    [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        void GetCount(out uint pcObjects);
        void GetAt(uint uiIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    }

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/objectarray/nn-objectarray-iobjectcollection</summary>
    [ComImport, Guid("5632B1A4-E38A-400A-928A-D4CD63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectCollection
    {
        // IObjectArray
        void GetCount(out uint pcObjects);
        void GetAt(uint uiIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);

        void AddObject([MarshalAs(UnmanagedType.Interface)] object punk);
        void AddFromArray(IObjectArray poaSource);
        void RemoveObjectAt(uint uiIndex);
        void Clear();
    }

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-ishelllinkw</summary>
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cch, nint pfd, uint fFlags);
        void GetIDList(out nint ppidl);
        void SetIDList(nint pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out ushort pwHotkey);
        void SetHotkey(ushort wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(nint hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    /// <summary>https://learn.microsoft.com/en-us/windows/win32/api/propsys/nn-propsys-ipropertystore</summary>
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint cProps);
        void GetAt(uint iProp, out PropertyKey pkey);
        void GetValue(ref PropertyKey key, out PropVariant pv);
        void SetValue(ref PropertyKey key, ref PropVariant propvar);
        void Commit();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
    }

    /// <summary>PKEY_Title（propkey.h）。{F29F85E0-4FF9-1068-AB91-08002B27B3D9}, 2</summary>
    private static readonly PropertyKey PKEY_Title = new() { fmtid = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), pid = 2 };

    /// <summary>VT_LPWSTR</summary>
    private const ushort VT_LPWSTR = 31;

    /// <summary>
    /// PROPVARIANT（propidlbase.h）のうち、文字列（VT_LPWSTR）を入れるのに要る部分。
    /// 先頭に型（2 バイト）と予約（6 バイト）、8 バイト目から値。x64 / arm64 では全体で 24 バイト。
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public nint pointer;
    }

    /// <summary>VT_LPWSTR の文字列（CoTaskMem）も解放する。</summary>
    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);
}
