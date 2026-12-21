namespace ClamshellWatcher.SettingsApp.Pages;

/// <summary>ページで共通に使う小物。</summary>
internal static class Card
{
    /// <summary>
    /// SettingsCard の説明を出さないときの値。
    /// Description は null 非許容の object として宣言されているが、null を入れると説明の行ごと消える。
    /// </summary>
    public static readonly object NoDescription = null!;
}
