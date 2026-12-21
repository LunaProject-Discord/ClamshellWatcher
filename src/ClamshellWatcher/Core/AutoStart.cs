using System.Diagnostics;
using System.Xml.Linq;
using ClamshellWatcher.Diagnostics;

namespace ClamshellWatcher.Core;

/// <summary>
/// サインイン時に起動するタスク（MSI・install-dev.ps1・install.ps1 が登録する ClamshellWatcher）の有効・無効。
/// 設定ウィンドウの「起動時に実行」から使う。
///
/// タスクは管理者の権限で登録されているので、変えられるのは管理者として動く常駐だけ。
/// 設定ウィンドウ（昇格しない）からはコマンドで頼む。
/// 状態は schtasks の XML（Settings/Enabled）で読む。一覧の表示形式（/FO）は言語で文字が変わるので使わない。
/// </summary>
internal static class AutoStart
{
    private const string TaskName = "ClamshellWatcher";

    /// <returns>有効なら true、無効なら false、タスクが無い・読めなければ null。</returns>
    public static bool? IsEnabled()
    {
        var (exitCode, output) = RunSchtasks($"/Query /TN {TaskName} /XML");
        if (exitCode != 0) return null;

        try
        {
            var task = XDocument.Parse(output);
            XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            var enabled = task.Root?.Element(ns + "Settings")?.Element(ns + "Enabled")?.Value;

            // 省略されていれば有効（タスクスケジューラの既定値）。
            return enabled is null || bool.Parse(enabled);
        }
        catch (Exception ex)
        {
            Logger.Warn($"タスクの定義を読めませんでした: {ex.Message}");
            return null;
        }
    }

    /// <returns>変えられたら true。</returns>
    public static bool SetEnabled(bool enabled)
    {
        var (exitCode, output) = RunSchtasks($"/Change /TN {TaskName} {(enabled ? "/ENABLE" : "/DISABLE")}");
        if (exitCode == 0)
        {
            Logger.Info(enabled ? "起動時に実行を有効にしました" : "起動時に実行を無効にしました");
            return true;
        }

        Logger.Error($"タスクを変更できませんでした（schtasks の終了コード {exitCode}）: {output.Trim()}");
        return false;
    }

    private static (int ExitCode, string Output) RunSchtasks(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });

            if (process is null) return (-1, string.Empty);

            var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit(10000);
            return (process.ExitCode, output);
        }
        catch (Exception ex)
        {
            Logger.Error($"schtasks を実行できませんでした: {ex.Message}");
            return (-1, string.Empty);
        }
    }
}
