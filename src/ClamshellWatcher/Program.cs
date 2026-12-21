using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Resources;
using ClamshellWatcher.Settings;

namespace ClamshellWatcher;

/// <summary>
/// 入口。
///
///   引数なし                常駐する。すでに動いていれば、動いている方に状態を通知させて終わる
///   --pause / --resume      一時停止 / 再開する（動作中のアプリへ指示を送る）
///   --toggle                一時停止と再開を切り替える
///   --status                状態を通知で出させる
///   --exit                  蓋の設定を戻して終了させる
///   --restore               上書き中の設定を戻すだけで終わる（アンインストーラーが SYSTEM として呼ぶ。
///                           そこには対話できるデスクトップが無いので、常駐の準備は一切しない）
/// </summary>
internal static class Program
{
    /// <summary>
    /// STA にする。メッセージループを回すスレッドで、トースト通知（WinRT）も呼ぶため。
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        // 通知・ジャンプリストの言語。設定（settings.json）で選んだ言語、空なら Windows の表示言語。
        Localization.Apply(AppSettings.Load().Language);

        if (args.Any(arg => string.Equals(arg, "--restore", StringComparison.OrdinalIgnoreCase)))
        {
            return Restore();
        }

        if (args.Select(AppCommands.Parse).FirstOrDefault(command => command is not null) is { } command)
        {
            return SendCommand(command);
        }

        return new ClamshellApp().Run();
    }

    /// <summary>
    /// 動作中のアプリへ指示を送る。結果の知らせは、受け取った側がトーストで出す。
    /// </summary>
    /// <returns>受け取られたら 0。動いていなければ 1。</returns>
    private static int SendCommand(AppCommand command)
    {
        if (AppCommands.Send(command)) return 0;

        Logger.Info($"コマンド {command} を送れませんでした（動作していない）");

        if (command != AppCommand.Exit)
        {
            Notifier.Show(Strings.Notify_NotRunningTitle, Strings.Notify_NotRunning);
        }

        return 1;
    }

    /// <summary>
    /// 上書き中の電源プランをすべて利用者の設定に戻して終わる。
    /// 常駐しているアプリが落ちていた場合でも、アンインストールで設定が残らないようにする。
    /// </summary>
    /// <returns>すべて戻せたら 0。</returns>
    private static int Restore()
    {
        Logger.Info("--restore: 既存の設定に戻します");

        var ok = BaselineRestorer.RestoreAll(BaselineStore.Load());

        Logger.Info(ok ? "--restore: 完了" : "--restore: 戻せなかったプランがあります");
        return ok ? 0 : 1;
    }
}
