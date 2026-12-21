using System.Globalization;
using ClamshellWatcher.Resources;

namespace ClamshellWatcher.Core;

/// <summary>
/// 表示の言語（ModernFlyouts の Localization と同じ作り）。
/// 設定（settings.json の language）で選んだ言語、空なら Windows の表示言語を使う。
/// 常駐と設定ウィンドウの両方が、起動時に <see cref="Apply"/> する。
/// </summary>
internal static class Localization
{
    /// <summary>
    /// 選べる言語。ModernFlyouts と同じ 30 言語。
    /// 英語は既定のリソース（Strings.resx）。ほかは Strings.〈言語〉.resx で、地域付きの名前は親の言語の訳を使う
    /// （en-US・en-GB → 既定、da-DK → da、zh-CN → zh-Hans、zh-TW → zh-Hant）。
    /// これ以外の言語の Windows では英語で表示する。
    /// </summary>
    public static IReadOnlyList<string> SupportedCultures { get; } =
    [
        "en-US", "en-GB", "af", "ar", "da-DK", "de", "el", "es", "fa", "fr", "he", "hi", "hu", "id", "is",
        "it", "ja", "ko", "ms", "nb", "nl", "pl", "pt", "ru", "sv", "tr", "uk", "vi", "zh-CN", "zh-TW",
    ];

    /// <summary>右から左に書く言語（アラビア語・ヘブライ語・ペルシア語）か。設定ウィンドウの向きに使う。</summary>
    public static bool IsRightToLeft => Current.TextInfo.IsRightToLeft;

    /// <summary>起動したときの Windows の表示言語。「システムの既定値」で使う。</summary>
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    public static CultureInfo Current { get; private set; } = SystemCulture;

    /// <param name="setting">settings.json の language。空なら Windows の表示言語。</param>
    public static void Apply(string? setting)
    {
        Current = Resolve(setting);

        CultureInfo.DefaultThreadCurrentUICulture = Current;
        CultureInfo.CurrentUICulture = Current;
        Strings.Culture = Current;
    }

    private static CultureInfo Resolve(string? setting)
    {
        if (!string.IsNullOrEmpty(setting))
        {
            try
            {
                return CultureInfo.GetCultureInfo(setting);
            }
            catch (CultureNotFoundException)
            {
                // 知らない言語名なら、システムの既定値にする。
            }
        }

        return SystemCulture;
    }

    /// <summary>「システムの既定値」と、選べる言語（それぞれの言語での名前。名前の順）。</summary>
    public static IReadOnlyList<(string Name, string Display)> GetChoices()
    {
        var choices = new List<(string, string)> { (string.Empty, Strings.Language_SystemDefault) };
        choices.AddRange(SupportedCultures
            .Select(name => (name, CultureInfo.GetCultureInfo(name).NativeName))
            .OrderBy(c => c.NativeName, StringComparer.CurrentCulture));
        return choices;
    }
}
