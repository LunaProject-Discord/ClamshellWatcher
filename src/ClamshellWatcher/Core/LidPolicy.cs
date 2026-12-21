using System.Runtime.InteropServices;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;

namespace ClamshellWatcher.Core;

/// <summary>
/// 電源プランの「電源に接続時、カバーを閉じたときの動作」（AC の LIDACTION）を読み書きする。
/// バッテリー駆動時（DC）の値には一切触れない。
/// </summary>
internal static class LidPolicy
{
    /// <summary>アクティブな電源プランの GUID。</summary>
    /// <returns>0 なら成功。それ以外は Win32 のエラーコード。</returns>
    public static uint TryGetActiveScheme(out Guid scheme)
    {
        scheme = Guid.Empty;

        var error = PowrProf.PowerGetActiveScheme(0, out var pointer);
        if (error != PowrProf.ERROR_SUCCESS) return error;

        try
        {
            scheme = Marshal.PtrToStructure<Guid>(pointer);
            return PowrProf.ERROR_SUCCESS;
        }
        finally
        {
            PowrProf.LocalFree(pointer);
        }
    }

    /// <returns>0 なら成功。それ以外は Win32 のエラーコード。</returns>
    public static uint TryReadAc(Guid scheme, out uint value)
    {
        var subgroup = PowrProf.GUID_SYSTEM_BUTTON_SUBGROUP;
        var setting = PowrProf.GUID_LIDCLOSE_ACTION;

        return PowrProf.PowerReadACValueIndex(0, ref scheme, ref subgroup, ref setting, out value);
    }

    /// <summary>DC（バッテリー駆動時）の LIDACTION を読む。書く手段は持たない。</summary>
    /// <returns>0 なら成功。それ以外は Win32 のエラーコード。</returns>
    public static uint TryReadDc(Guid scheme, out uint value)
    {
        var subgroup = PowrProf.GUID_SYSTEM_BUTTON_SUBGROUP;
        var setting = PowrProf.GUID_LIDCLOSE_ACTION;

        return PowrProf.PowerReadDCValueIndex(0, ref scheme, ref subgroup, ref setting, out value);
    }

    /// <summary>
    /// AC の LIDACTION を書く。今の値と同じなら何もしない。
    /// </summary>
    /// <param name="activate">
    /// 書いたプランがアクティブなら true。アクティブなプランは PowerSetActiveScheme を
    /// 呼び直すまで新しい値が効かない。アクティブでないプランに呼ぶと、そのプランへ
    /// 切り替わってしまうので false にする。
    /// </param>
    /// <returns>0 なら成功（書かなかった場合を含む）。それ以外は Win32 のエラーコード。</returns>
    public static uint TryWriteAc(Guid scheme, uint value, bool activate)
    {
        var error = TryReadAc(scheme, out var current);
        if (error == PowrProf.ERROR_SUCCESS && current == value) return PowrProf.ERROR_SUCCESS;

        var subgroup = PowrProf.GUID_SYSTEM_BUTTON_SUBGROUP;
        var setting = PowrProf.GUID_LIDCLOSE_ACTION;

        error = PowrProf.PowerWriteACValueIndex(0, ref scheme, ref subgroup, ref setting, value);
        if (error != PowrProf.ERROR_SUCCESS)
        {
            Logger.ApiError("PowerWriteACValueIndex", error, $"scheme={scheme} value={value}");
            return error;
        }

        if (activate)
        {
            error = PowrProf.PowerSetActiveScheme(0, ref scheme);
            if (error != PowrProf.ERROR_SUCCESS)
            {
                Logger.ApiError("PowerSetActiveScheme", error, $"scheme={scheme}");
                return error;
            }
        }

        Logger.Info($"LIDACTION(AC) を変更 scheme={scheme} {LidAction.Name(current)} → {LidAction.Name(value)}");
        return PowrProf.ERROR_SUCCESS;
    }
}
