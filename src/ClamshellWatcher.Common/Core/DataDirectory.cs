using System.Security.AccessControl;
using System.Security.Principal;
using ClamshellWatcher.Diagnostics;

namespace ClamshellWatcher.Core;

/// <summary>
/// 端末全体で 1 つの置き場所（%ProgramData%\ClamshellWatcher）。
///
///   state.json     既存の設定（baseline）と一時停止。常駐が書く
///   settings.json  利用者の設定（機能ごとのスイッチ、NumLock の設定）。設定ウィンドウが書く
///   status.json    今の状態。常駐が書き、設定ウィンドウが読む
///
/// 常駐は管理者として動くことがあり、設定ウィンドウは昇格せずに動く。
/// 管理者が作ったファイルは既定では Users が書き換えられないので、フォルダーに
/// Users の「変更」を継承付きで付けておく（MSI でも同じ権限を付けている）。
/// </summary>
internal static class DataDirectory
{
    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "ClamshellWatcher");

    private static bool _ensured;

    public static string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>フォルダーを作り、Users が書き換えられるようにする。権限を変えられなくても動作は止めない。</summary>
    public static void Ensure()
    {
        if (_ensured) return;
        _ensured = true;

        try
        {
            var directory = Directory.CreateDirectory(Path);

            var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            var security = directory.GetAccessControl();

            var hasModify = security
                .GetAccessRules(true, true, typeof(SecurityIdentifier))
                .OfType<FileSystemAccessRule>()
                .Any(rule => rule.IdentityReference == users
                             && rule.AccessControlType == AccessControlType.Allow
                             && (rule.FileSystemRights & FileSystemRights.Modify) == FileSystemRights.Modify
                             && rule.InheritanceFlags.HasFlag(InheritanceFlags.ObjectInherit));

            if (hasModify) return;

            security.AddAccessRule(new FileSystemAccessRule(
                users,
                FileSystemRights.Modify,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));

            directory.SetAccessControl(security);
            Logger.Info($"{Path} に Users の変更権限を付けました");
        }
        catch (UnauthorizedAccessException)
        {
            // 昇格していないと権限は変えられない。MSI で入れていれば付いている。
        }
        catch (Exception ex)
        {
            Logger.Warn($"{Path} の準備に失敗しました: {ex.Message}");
        }
    }
}
