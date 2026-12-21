using System.Security;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace ClamshellWatcher.Core;

/// <summary>
/// Windows のトースト通知を出す。トレイアイコンを持たないので、利用者に知らせる手段はこれだけ。
///
/// パッケージ化していないアプリがトーストを出すには、AppUserModelID（AUMID）が要る。
/// 次の 2 つで用意する。
///   - HKCU\Software\Classes\AppUserModelId\&lt;AUMID&gt; に表示名を登録する（ここで毎回行う）
///   - MSI が作るスタートメニューのショートカットにも同じ AUMID を付ける（ClamshellWatcher.wxs）
/// install.ps1 で手動配置した場合はショートカットが無いので、前者だけが頼り。
/// // TODO: 実機確認（ショートカット無し・管理者として実行のときに表示されるか）
///
/// 押されたときの動作（アクティベーション）は持たない。知らせるだけ。
/// </summary>
internal static class Notifier
{
    /// <summary>ジャンプリスト・スタートメニューのショートカット・設定ウィンドウと同じ ID。</summary>
    public const string AppUserModelId = JumpList.AppUserModelId;

    private const string DisplayName = "ClamshellWatcher";

    private static bool _registered;

    /// <param name="title">1 行目。太字で出る。</param>
    /// <param name="lines">2 行目以降。トーストは 3 行（タイトル含む）までしか出さないので、2 つまで。</param>
    public static void Show(string title, params string[] lines)
    {
        Logger.Info($"通知: {title} {string.Join(" / ", lines)}");

        try
        {
            EnsureRegistered();

            var texts = string.Concat(
                new[] { title }.Concat(lines.Take(2)).Select(text => $"<text>{SecurityElement.Escape(text)}</text>"));

            var xml = new XmlDocument();
            xml.LoadXml($"<toast><visual><binding template=\"ToastGeneric\">{texts}</binding></visual></toast>");

            ToastNotificationManager.CreateToastNotifier(AppUserModelId).Show(new ToastNotification(xml));
        }
        catch (Exception ex)
        {
            // 通知が出せなくても本体の動作は止めない。内容は上でログに残してある。
            Logger.Error($"通知を表示できませんでした: {ex.Message}");
        }
    }

    private static void EnsureRegistered()
    {
        if (_registered) return;

        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppUserModelId}");
        key.SetValue("DisplayName", DisplayName);

        // 通知に出す送り主のアイコン。exe と同じフォルダーの Assets\AppIcon.ico（csproj で出力にコピーしている）。
        var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(icon)) key.SetValue("IconUri", icon);

        _registered = true;
    }
}
