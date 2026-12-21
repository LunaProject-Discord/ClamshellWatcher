using System.Diagnostics;
using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClamshellWatcher.SettingsApp.Pages;

/// <summary>バージョン情報、ソースコード、ログ・設定の置き場所。</summary>
public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();

        AppCard.Description = string.Format(Strings.About_Version, AppVersion());
        RepositoryCard.Description = string.Format(Strings.About_SourceCodeDescription, RepositoryName, "GNU LGPL 2.1");

        LogsCard.Description = Logger.Directory;
        DataCard.Description = DataDirectory.Path;
    }

    /// <summary>
    /// 表示するバージョン（TouchKeyboard と同じ書き方）。src\Directory.Build.props の Version から決まる
    /// 実行ファイルのバージョン。常駐のログ（起動 v…）と MSI の版も同じ値から取るので一致する。
    /// </summary>
    private static string AppVersion() =>
        typeof(AboutPage).Assembly.GetName().Version?.ToString() ?? Strings.Common_Unknown;

    private const string RepositoryName = "LunaProject-Discord/ClamshellWatcher";
    private const string RepositoryUrl = "https://github.com/" + RepositoryName;

    private void OpenRepository_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(RepositoryUrl) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Logger.Error($"リポジトリを開けませんでした: {ex.Message}");
        }
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenFolder(Logger.Directory);

    private void OpenData_Click(object sender, RoutedEventArgs e) => OpenFolder(DataDirectory.Path);

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Logger.Error($"フォルダを開けませんでした: {path} {ex.Message}");
        }
    }
}
