using ClamshellWatcher.Core;
using ClamshellWatcher.Resources;

namespace ClamshellWatcher.Settings;

/// <summary>NumLock の設定のうち、どれに従ったか。</summary>
internal enum NumLockSourceKind
{
    /// <summary>外部モニターをつないでいないときの設定。</summary>
    Disconnected,

    /// <summary>今の組み合わせの設定。</summary>
    Combination,

    /// <summary>モニター単体の設定（デバイスパスで一致）。</summary>
    Monitor,

    /// <summary>モニター単体の設定（型番で一致）。</summary>
    MonitorModel,

    /// <summary>外部モニターをつないでいるときの既定値。</summary>
    ConnectedDefault,
}

/// <summary>どの設定に従うことになったか。</summary>
/// <param name="Action">従う値。</param>
/// <param name="Kind">どの設定か。</param>
/// <param name="Name">モニターや組み合わせの名前（<paramref name="Kind"/> が Combination / Monitor / MonitorModel のとき）。</param>
internal sealed record NumLockDecision(NumLockAction Action, NumLockSourceKind Kind, string Name = "")
{
    /// <summary>どこから来たか（ログと設定ウィンドウに出す説明）。その時点の言語で作る。</summary>
    public string Source => NumLockResolver.Describe(Kind, Name);
}

/// <summary>
/// 今の接続先に対して、NumLock の設定のどれに従うかを決める。
///
///   未接続                 → 未接続時の設定
///   接続中                 → 1. 組み合わせの設定
///                            2. モニター単体の設定（メインディスプレイを優先し、あとは表示経路の順）
///                            3. 接続時の既定値
///
/// どの段でも、まずデバイスパス（ID）で探し、見つからなければ型番で探す。
/// ID はつなぐポートやドックで変わることがあるため。
/// </summary>
internal static class NumLockResolver
{
    public static NumLockDecision Resolve(NumLockSettings settings, IReadOnlyList<MonitorInfo> monitors)
    {
        if (monitors.Count == 0)
        {
            return new NumLockDecision(settings.Disconnected, NumLockSourceKind.Disconnected);
        }

        var combination =
            settings.Combinations.FirstOrDefault(rule => SameSet(rule.Monitors.Select(m => m.Id), monitors.Select(m => m.Id)))
            ?? settings.Combinations.FirstOrDefault(rule => SameSet(rule.Monitors.Select(m => m.ModelKey), monitors.Select(m => m.ModelKey)));

        if (combination is not null)
        {
            return Connected(combination.Action, NumLockSourceKind.Combination, combination.DisplayName);
        }

        // monitors はメインディスプレイが先頭に並んでいる（DisplayDetector）。
        foreach (var monitor in monitors)
        {
            var rule = settings.Monitors.FirstOrDefault(r => r.Id == monitor.Id);
            if (rule is not null) return Connected(rule.Action, NumLockSourceKind.Monitor, monitor.Name);
        }

        foreach (var monitor in monitors)
        {
            var rule = settings.Monitors.FirstOrDefault(r => r.ModelKey == monitor.ModelKey);
            if (rule is not null) return Connected(rule.Action, NumLockSourceKind.MonitorModel, monitor.Name);
        }

        return Connected(settings.ConnectedDefault, NumLockSourceKind.ConnectedDefault, string.Empty);
    }

    /// <summary>今の接続先を表すキー。これが変わったときだけ NumLock を切り替える。</summary>
    public static string ConnectionKey(IReadOnlyList<MonitorInfo> monitors) =>
        string.Join("|", monitors.Select(m => m.Id).Order(StringComparer.Ordinal));

    /// <summary>「接続前に戻す」は未接続時にしか意味がない。接続中に出てきたら変えない扱いにする。</summary>
    private static NumLockDecision Connected(NumLockAction action, NumLockSourceKind kind, string name) =>
        new(action == NumLockAction.Restore ? NumLockAction.Keep : action, kind, name);

    /// <summary>重複を含めて同じ集まりか（同じ型番のモニターを 2 台つないだ場合も区別する）。</summary>
    private static bool SameSet(IEnumerable<string> left, IEnumerable<string> right)
    {
        var a = left.Order(StringComparer.Ordinal).ToList();
        var b = right.Order(StringComparer.Ordinal).ToList();
        return a.Count > 0 && a.SequenceEqual(b, StringComparer.Ordinal);
    }

    /// <summary>どの設定に従ったかの説明。</summary>
    public static string Describe(NumLockSourceKind kind, string name) => kind switch
    {
        NumLockSourceKind.Disconnected => Strings.NumLockSource_Disconnected,
        NumLockSourceKind.Combination => string.Format(Strings.NumLockSource_Combination, name),
        NumLockSourceKind.Monitor => string.Format(Strings.NumLockSource_Monitor, name),
        NumLockSourceKind.MonitorModel => string.Format(Strings.NumLockSource_MonitorModel, name),
        _ => Strings.NumLockSource_ConnectedDefault,
    };

    public static string Name(NumLockAction action) => action switch
    {
        NumLockAction.On => Strings.Common_On,
        NumLockAction.Off => Strings.Common_Off,
        NumLockAction.Restore => Strings.NumLock_Restore,
        _ => Strings.NumLock_Keep,
    };
}
