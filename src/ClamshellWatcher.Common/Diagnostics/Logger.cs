using System.Text;

namespace ClamshellWatcher.Diagnostics;

/// <summary>
/// 日付ごとのログファイル（%LOCALAPPDATA%\ClamshellWatcher\logs\yyyy-MM-dd.log）。
///
/// 書くのは状態の変化と API のエラーだけ。判定のたびに書くと、
/// 他の端末で誤判定を追うときに肝心の行が埋もれる。
/// </summary>
internal static class Logger
{
    private static readonly object Gate = new();

    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClamshellWatcher", "logs");

    public static void Info(string message) => Write("INFO ", message);

    public static void Warn(string message) => Write("WARN ", message);

    public static void Error(string message) => Write("ERROR", message);

    /// <summary>Win32 のエラーコードを添えて書く。</summary>
    public static void ApiError(string api, long code, string? detail = null)
    {
        var text = new System.ComponentModel.Win32Exception(unchecked((int)code)).Message;
        Write("ERROR", $"{api} 失敗 code={code} (0x{code:X8}) {text}{(detail is null ? "" : " " + detail)}");
    }

    private static void Write(string level, string message)
    {
        try
        {
            var now = DateTime.Now;
            var line = $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";

            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                File.AppendAllText(Path.Combine(Directory, $"{now:yyyy-MM-dd}.log"), line, Encoding.UTF8);
            }
        }
        catch (Exception)
        {
            // ログが書けなくても本体の動作は止めない。
        }
    }
}
