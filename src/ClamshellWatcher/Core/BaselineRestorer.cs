using ClamshellWatcher.Diagnostics;
using static ClamshellWatcher.Interop.PowrProf;

namespace ClamshellWatcher.Core;

/// <summary>
/// 上書き中の電源プランをすべて利用者の設定（baseline）に戻す。
///
/// 終了時のほか、アンインストーラーから呼ぶ --restore でも使う。
/// あちらは SYSTEM として常駐の準備なしに動くので、メッセージループにもスレッドにも依存させない。
/// </summary>
internal static class BaselineRestorer
{
    /// <returns>戻せなかったプランがあれば false。</returns>
    public static bool RestoreAll(BaselineStore store)
    {
        var activeError = LidPolicy.TryGetActiveScheme(out var active);
        if (activeError != ERROR_SUCCESS) Logger.ApiError("PowerGetActiveScheme", activeError);

        var ok = true;

        foreach (var (scheme, state) in store.All().ToList())
        {
            if (!state.Overridden) continue;

            // アクティブでないプランに PowerSetActiveScheme を呼ぶと、そのプランへ切り替わってしまう。
            var error = LidPolicy.TryWriteAc(scheme, state.Baseline, activate: scheme == active);
            if (error == ERROR_SUCCESS)
            {
                store.Set(scheme, state with { Overridden = false });
                Logger.Info($"既存の設定に戻しました scheme={scheme} {LidAction.Name(state.Baseline)}");
            }
            else
            {
                ok = false;
            }
        }

        return ok;
    }
}
