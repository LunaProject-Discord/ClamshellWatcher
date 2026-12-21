using ClamshellWatcher.Resources;

namespace ClamshellWatcher.Core;

/// <summary>
/// LIDACTION（カバーを閉じたときの動作）の値。
/// https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/power-button-and-lid-settings-lid-switch-close-action
/// の Index の表のとおり。
/// </summary>
internal static class LidAction
{
    internal const uint DoNothing = 0;
    internal const uint Sleep = 1;
    internal const uint Hibernate = 2;
    internal const uint ShutDown = 3;

    internal static string Name(uint? value) => value switch
    {
        null => Strings.Common_Unknown,
        DoNothing => Strings.LidAction_DoNothing,
        Sleep => Strings.LidAction_Sleep,
        Hibernate => Strings.LidAction_Hibernate,
        ShutDown => Strings.LidAction_ShutDown,
        _ => string.Format(Strings.LidAction_Other, value),
    };
}
