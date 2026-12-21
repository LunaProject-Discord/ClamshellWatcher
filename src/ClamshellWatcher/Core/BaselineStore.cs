using System.Text.Json;
using System.Text.Json.Serialization;
using ClamshellWatcher.Diagnostics;

namespace ClamshellWatcher.Core;

/// <summary>
/// 利用者が自分で設定していた AC の LIDACTION（baseline）を、電源プランごとに覚えておく。
///
/// 置き場所は %ProgramData%\ClamshellWatcher\state.json。電源プランは端末全体の設定なので、
/// 覚えておく値も端末全体で 1 つにする。アンインストーラー（SYSTEM で動く）からも読める。
///
/// <see cref="SchemeState.Overridden"/> は「このアプリが 0（何もしない）を書いて上書き中か」。
/// 書く直前に true、戻した直後に false を保存する。途中で落ちても、次に起動したとき
/// （またはアンインストールのとき）にこれを見て元に戻せる。
/// </summary>
internal sealed class BaselineStore
{
    private static readonly string FilePath = DataDirectory.File("state.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private StateFile _state = new();

    /// <summary>一時停止中か。端末を再起動しても保つ。</summary>
    public bool Paused
    {
        get => _state.Paused;
        set
        {
            if (_state.Paused == value) return;
            _state.Paused = value;
            Save();
        }
    }

    public static BaselineStore Load()
    {
        var store = new BaselineStore();

        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                store._state = JsonSerializer.Deserialize<StateFile>(json, JsonOptions) ?? new StateFile();
            }
        }
        catch (Exception ex)
        {
            // 壊れていたら作り直す。baseline は今の設定から取り直すことになる。
            Logger.Error($"state.json を読めませんでした: {ex.Message}");
        }

        return store;
    }

    public SchemeState? Get(Guid scheme) =>
        _state.Schemes.TryGetValue(Key(scheme), out var entry) ? entry : null;

    public IEnumerable<(Guid Scheme, SchemeState State)> All() =>
        _state.Schemes
            .Select(pair => (Ok: Guid.TryParse(pair.Key, out var guid), Guid: guid, pair.Value))
            .Where(item => item.Ok)
            .Select(item => (item.Guid, item.Value));

    /// <summary>プランの状態を差し替えて、すぐに保存する。</summary>
    public void Set(Guid scheme, SchemeState state)
    {
        _state.Schemes[Key(scheme)] = state;
        Save();
    }

    private static string Key(Guid scheme) => scheme.ToString("D");

    /// <summary>
    /// 一時ファイルに書いてから置き換える。書いている途中で落ちても、前の内容が残る。
    /// </summary>
    private void Save()
    {
        try
        {
            DataDirectory.Ensure();

            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_state, JsonOptions));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.Error($"state.json を保存できませんでした: {ex.Message}");
        }
    }

    private sealed class StateFile
    {
        public bool Paused { get; set; }

        public Dictionary<string, SchemeState> Schemes { get; set; } = [];
    }
}

/// <summary>電源プラン 1 つぶんの記録。</summary>
internal sealed record SchemeState
{
    /// <summary>利用者が設定していた AC の LIDACTION。</summary>
    [JsonPropertyName("baseline")]
    public uint Baseline { get; init; }

    /// <summary>このアプリが 0（何もしない）を書いて上書き中か。</summary>
    [JsonPropertyName("overridden")]
    public bool Overridden { get; init; }
}
