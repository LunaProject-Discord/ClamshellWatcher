using System.Text.Json;
using System.Text.Json.Serialization;
using ClamshellWatcher.Core;
using ClamshellWatcher.Diagnostics;

namespace ClamshellWatcher.Settings;

/// <summary>NumLock をどうするか。</summary>
internal enum NumLockAction
{
    /// <summary>変えない。</summary>
    Keep,

    On,
    Off,

    /// <summary>外部モニターをつなぐ前の状態に戻す。未接続時の設定でだけ使う。</summary>
    Restore,
}

/// <summary>設定の中でモニターを指すもの。</summary>
internal class MonitorRef
{
    /// <summary><see cref="MonitorInfo.Id"/>（デバイスパス）。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary><see cref="MonitorInfo.ModelKey"/>（型番）。ID が変わったときの手がかり。</summary>
    public string ModelKey { get; set; } = string.Empty;

    /// <summary>設定ウィンドウに出す名前。判定には使わない。</summary>
    public string Name { get; set; } = string.Empty;

    public static MonitorRef From(MonitorInfo monitor) =>
        new() { Id = monitor.Id, ModelKey = monitor.ModelKey, Name = monitor.Name };
}

/// <summary>モニター単体の設定。</summary>
internal sealed class MonitorRule : MonitorRef
{
    public NumLockAction Action { get; set; }
}

/// <summary>モニターの組み合わせの設定。2 台以上のときに使う。</summary>
internal sealed class CombinationRule
{
    public List<MonitorRef> Monitors { get; set; } = [];

    public NumLockAction Action { get; set; }

    [JsonIgnore]
    public string DisplayName => string.Join(" + ", Monitors.Select(m => m.Name));
}

internal sealed class NumLockSettings
{
    /// <summary>外部モニターがつながっていて、組み合わせにもモニター単体にも設定がないとき。</summary>
    public NumLockAction ConnectedDefault { get; set; } = NumLockAction.Keep;

    /// <summary>外部モニターがつながっていないとき。</summary>
    public NumLockAction Disconnected { get; set; } = NumLockAction.Keep;

    public List<CombinationRule> Combinations { get; set; } = [];

    public List<MonitorRule> Monitors { get; set; } = [];
}

/// <summary>
/// 利用者の設定（%ProgramData%\ClamshellWatcher\settings.json）。
/// 設定ウィンドウが書き、常駐は起動時と ReloadSettings の指示で読み直す。
/// </summary>
internal sealed class AppSettings
{
    private static readonly string FilePath = DataDirectory.File("settings.json");

    /// <summary>表示の言語（ja / en など）。空なら Windows の表示言語。</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>外部ディスプレイがある間、蓋を閉じたときの動作を「何もしない」にするか。</summary>
    public bool LidControlEnabled { get; set; } = true;

    /// <summary>
    /// 接続先に合わせて NumLock を切り替えるか。
    /// 既定は有効だが、設定（既定値はどちらも「変えない」）を変えるまでは何も起きない。
    /// </summary>
    public bool NumLockEnabled { get; set; } = true;

    public NumLockSettings NumLock { get; set; } = new();

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json.Options) ?? new AppSettings();
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"settings.json を読めませんでした。既定値で動きます: {ex.Message}");
        }

        return new AppSettings();
    }

    /// <summary>一時ファイルに書いてから置き換える。</summary>
    /// <returns>保存できたら true。</returns>
    public bool Save()
    {
        try
        {
            DataDirectory.Ensure();

            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Json.Options));
            File.Move(temp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error($"settings.json を保存できませんでした: {ex.Message}");
            return false;
        }
    }
}

/// <summary>JSON の書式。settings.json と status.json で共通。</summary>
internal static class Json
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
