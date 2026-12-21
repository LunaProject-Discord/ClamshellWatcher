using ClamshellWatcher.Resources;

namespace ClamshellWatcher.Core;

internal enum PowerSource
{
    Unknown,
    Ac,
    Battery,

    /// <summary>UPS などの短時間の電源（PoHot）。</summary>
    ShortTerm,
}

internal enum LidState
{
    /// <summary>蓋の通知がまだ届いていない。蓋の無い端末ではずっとこのまま。</summary>
    Unknown,
    Open,
    Closed,
}

/// <summary>
/// 状態の表示名。status.json には値だけを書き、表示する側（設定ウィンドウ・通知）が
/// その時点の言語で名前にする。常駐と設定ウィンドウで言語が違っても食い違わない。
/// </summary>
internal static class StatusText
{
    public static string Power(PowerSource value) => value switch
    {
        PowerSource.Ac => Strings.Power_Ac,
        PowerSource.Battery => Strings.Power_Battery,
        PowerSource.ShortTerm => Strings.Power_ShortTerm,
        _ => Strings.Common_Unknown,
    };

    public static string Lid(LidState value) => value switch
    {
        LidState.Open => Strings.Lid_Open,
        LidState.Closed => Strings.Lid_Closed,
        _ => Strings.Common_Unknown,
    };

    /// <summary>外部ディスプレイがあるか。</summary>
    public static string External(bool? value) => value switch
    {
        true => Strings.Common_Yes,
        false => Strings.Common_No,
        null => Strings.Common_Unknown,
    };

    /// <summary>NumLock などの ON / OFF。</summary>
    public static string OnOff(bool? value) => value switch
    {
        true => Strings.Common_On,
        false => Strings.Common_Off,
        null => Strings.Common_Unknown,
    };

    /// <summary>モニターの表示名。メインディスプレイなら印を付ける。</summary>
    public static string Monitor(MonitorInfo monitor) =>
        monitor.IsPrimary ? string.Format(Strings.Monitor_Primary, monitor.Name) : monitor.Name;
}
