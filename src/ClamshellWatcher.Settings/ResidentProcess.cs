using System.Diagnostics;
using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;

namespace ClamshellWatcher.SettingsApp;

/// <summary>常駐（ClamshellWatcher.exe）を起動する。</summary>
internal static class ResidentProcess
{
    private const string TaskName = "ClamshellWatcher";

    /// <summary>
    /// 常駐を起動する。
    ///
    /// まずタスク（MSI / install.ps1 が登録する）を実行する。タスクは「最上位の特権」で動くので、
    /// 管理者なら UAC の確認なしに昇格して起動できる。タスクが無ければ、隣の exe を直接起動する
    /// （その場合は昇格しない）。
    /// </summary>
    /// <returns>起動を頼めたら true。実際に動き出すまでには少しかかる。</returns>
    public static bool Start()
    {
        if (AppCommands.IsRunning()) return true;

        try
        {
            using var task = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Run /TN {TaskName}")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });

            if (task is not null && task.WaitForExit(5000) && task.ExitCode == 0)
            {
                Logger.Info("設定ウィンドウから常駐をタスク経由で起動しました");
                return true;
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"タスクを実行できませんでした: {ex.Message}");
        }

        var exe = Path.Combine(AppContext.BaseDirectory, "ClamshellWatcher.exe");
        if (!File.Exists(exe))
        {
            Logger.Error($"常駐の実行ファイルが見つかりません: {exe}");
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })?.Dispose();
            Logger.Info("設定ウィンドウから常駐を直接起動しました");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error($"常駐を起動できませんでした: {ex.Message}");
            return false;
        }
    }
}
