using System.Text.Json;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Settings;

namespace ClamshellWatcher.Core;

/// <summary>
/// 常駐の今の状態（%ProgramData%\ClamshellWatcher\status.json）。
///
/// 常駐が変化のたびに書き、設定ウィンドウが読んで表示する。
/// 蓋や電源の状態は常駐が受け取った通知でしか分からないので、設定ウィンドウが自分では調べられない。
///
/// 表示用の文字ではなく値を書く。表示する側（設定ウィンドウ）が、その時点の言語で名前にする（StatusText）。
/// </summary>
internal sealed class StatusSnapshot
{
    private static readonly string FilePath = DataDirectory.File("status.json");

    public DateTime UpdatedAt { get; set; }

    /// <summary>書いた常駐のプロセス ID。設定ウィンドウが、古いファイルかどうかを見分けるのに使う。</summary>
    public int ProcessId { get; set; }

    public bool Paused { get; set; }

    /// <summary>外部ディスプレイがあるか。判定できなければ null。</summary>
    public bool? ExternalDisplay { get; set; }

    public PowerSource Power { get; set; }

    public LidState Lid { get; set; }

    /// <summary>電源接続時にカバーを閉じたときの動作（今の値）。</summary>
    public uint? CurrentAction { get; set; }

    /// <summary>既存の設定（baseline）。</summary>
    public uint? Baseline { get; set; }

    public bool AccessDenied { get; set; }

    public List<MonitorInfo> ExternalMonitors { get; set; } = [];

    /// <summary>NumLock について、どの設定に従ったか。まだ決めていなければ null。</summary>
    public NumLockSourceKind? NumLockSourceKind { get; set; }

    /// <summary>従った設定のモニターや組み合わせの名前。</summary>
    public string NumLockSourceName { get; set; } = string.Empty;

    public NumLockAction NumLockAction { get; set; }

    /// <summary>どの設定に従ったかの説明（表示する側の言語で作る）。まだ決めていなければ null。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? NumLockSource =>
        NumLockSourceKind is { } kind ? NumLockResolver.Describe(kind, NumLockSourceName) : null;

    /// <summary>最後に確かめた NumLock の状態。分からなければ null。</summary>
    public bool? NumLockOn { get; set; }

    /// <summary>サインイン時に起動するタスクが有効か。タスクが無い・読めなければ null。</summary>
    public bool? AutoStartEnabled { get; set; }

    public void Write()
    {
        try
        {
            DataDirectory.Ensure();

            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json.Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.Warn($"status.json を書けませんでした: {ex.Message}");
        }
    }

    public static StatusSnapshot? Read()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<StatusSnapshot>(File.ReadAllText(FilePath), Json.Options)
                : null;
        }
        catch (Exception)
        {
            // 書き換えの途中などで読めないことがある。次の変化で読み直す。
            return null;
        }
    }

    public static string FileName => Path.GetFileName(FilePath);
}
