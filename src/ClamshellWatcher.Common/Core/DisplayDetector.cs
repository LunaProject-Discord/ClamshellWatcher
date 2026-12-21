using System.Runtime.InteropServices;
using ClamshellWatcher.Diagnostics;
using ClamshellWatcher.Interop;
using ClamshellWatcher.Resources;

namespace ClamshellWatcher.Core;

/// <summary>
/// 表示中の外部モニター 1 台。
/// </summary>
/// <param name="Id">
/// モニターのデバイスパス（DISPLAYCONFIG_TARGET_DEVICE_NAME.monitorDevicePath）。モニターの個体の ID として使う。
/// つなぐポートやドックが変わると変わることがあるので、その場合は <paramref name="ModelKey"/> で見分ける。
/// </param>
/// <param name="ModelKey">型番（デバイスパスの DISPLAY#〜# の部分。例: GSM5B7F）。同じ型番のモニターは区別できない。</param>
/// <param name="Name">表示名（EDID の名前。例: LG HDR 4K）。</param>
/// <param name="IsPrimary">メインディスプレイか。</param>
internal sealed record MonitorInfo(string Id, string ModelKey, string Name, bool IsPrimary);

/// <summary>ある時点の画面構成。</summary>
/// <param name="ExternalMonitors">表示中の外部モニター。メインディスプレイが先頭、あとは表示経路の順。</param>
internal sealed record DisplaySnapshot(IReadOnlyList<MonitorInfo> ExternalMonitors)
{
    public bool HasExternal => ExternalMonitors.Count > 0;
}

/// <summary>
/// 表示中の外部モニターを QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS) で調べる。
///
/// 出力方式（outputTechnology）が内蔵パネルを表す 3 種
/// （INTERNAL / DISPLAYPORT_EMBEDDED / UDI_EMBEDDED）以外の表示経路を外部モニターとする。
/// 蓋の設定（外部ディスプレイがあるか）と NumLock の設定（どのモニターの組み合わせか）は、
/// どちらもこの結果から決める。
/// </summary>
internal sealed class DisplayDetector
{
    /// <summary>構成が変わる途中で数が増えると ERROR_INSUFFICIENT_BUFFER になる。取り直す回数の上限。</summary>
    private const int MaxAttempts = 5;

    private readonly string? _layoutError = DisplayConfig.VerifyLayout();

    /// <summary>直前に記録した構成。変わったときだけログに書くために持つ。</summary>
    private string? _lastSummary;

    /// <returns>判定できなければ null。</returns>
    public DisplaySnapshot? Detect()
    {
        if (_layoutError is not null)
        {
            Logger.Error(_layoutError);
            return null;
        }

        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var error = DisplayConfig.GetDisplayConfigBufferSizes(
                DisplayConfig.QDC_ONLY_ACTIVE_PATHS, out var pathCount, out var modeCount);

            if (error != DisplayConfig.ERROR_SUCCESS)
            {
                Logger.ApiError("GetDisplayConfigBufferSizes", error);
                return null;
            }

            var paths = new DisplayConfig.DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DisplayConfig.DISPLAYCONFIG_MODE_INFO[modeCount];

            error = DisplayConfig.QueryDisplayConfig(
                DisplayConfig.QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, 0);

            if (error == DisplayConfig.ERROR_INSUFFICIENT_BUFFER) continue;

            if (error != DisplayConfig.ERROR_SUCCESS)
            {
                Logger.ApiError("QueryDisplayConfig", error);
                return null;
            }

            return Evaluate(paths.AsSpan(0, (int)pathCount), modes.AsSpan(0, (int)modeCount));
        }

        Logger.Error($"QueryDisplayConfig が {MaxAttempts} 回続けて ERROR_INSUFFICIENT_BUFFER を返しました");
        return null;
    }

    private DisplaySnapshot Evaluate(
        ReadOnlySpan<DisplayConfig.DISPLAYCONFIG_PATH_INFO> paths,
        ReadOnlySpan<DisplayConfig.DISPLAYCONFIG_MODE_INFO> modes)
    {
        var external = new List<MonitorInfo>();
        var technologies = new List<string>(paths.Length);

        foreach (var path in paths)
        {
            var technology = path.targetInfo.outputTechnology;
            technologies.Add(DisplayConfig.OutputTechnologyName(technology));

            if (IsInternal(technology)) continue;

            external.Add(Describe(path, IsPrimary(path, modes)));
        }

        // メインディスプレイを先頭にする。NumLock の設定を探すときに、メインを優先するため。
        var ordered = external.OrderByDescending(monitor => monitor.IsPrimary).ToList();

        // 他の端末で誤判定したときに追えるよう、構成が変わったら出力方式とモニターを残す。
        var monitors = string.Join(", ", ordered.Select(m => $"{m.Name}{(m.IsPrimary ? "（メイン）" : "")} {m.Id}"));
        var summary =
            $"アクティブなパス {paths.Length} 本 [{string.Join(", ", technologies)}] → " +
            (ordered.Count > 0 ? $"外部ディスプレイあり [{monitors}]" : "外部ディスプレイなし");

        if (summary != _lastSummary)
        {
            Logger.Info(summary);
            _lastSummary = summary;
        }

        return new DisplaySnapshot(ordered);
    }

    /// <summary>表示元のモードの位置が (0, 0) ならメインディスプレイ。</summary>
    private static bool IsPrimary(
        in DisplayConfig.DISPLAYCONFIG_PATH_INFO path,
        ReadOnlySpan<DisplayConfig.DISPLAYCONFIG_MODE_INFO> modes)
    {
        var index = path.sourceInfo.modeInfoIdx;
        if (index == DisplayConfig.PATH_MODE_IDX_INVALID || index >= modes.Length) return false;

        var mode = modes[(int)index];
        return mode.infoType == DisplayConfig.MODE_INFO_TYPE_SOURCE
               && mode.sourcePositionX == 0
               && mode.sourcePositionY == 0;
    }

    private static MonitorInfo Describe(in DisplayConfig.DISPLAYCONFIG_PATH_INFO path, bool isPrimary)
    {
        var request = new DisplayConfig.DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            header = new DisplayConfig.DISPLAYCONFIG_DEVICE_INFO_HEADER
            {
                type = DisplayConfig.DEVICE_INFO_GET_TARGET_NAME,
                size = (uint)Marshal.SizeOf<DisplayConfig.DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                adapterId = path.targetInfo.adapterId,
                id = path.targetInfo.id,
            },
            monitorFriendlyDeviceName = string.Empty,
            monitorDevicePath = string.Empty,
        };

        var error = DisplayConfig.DisplayConfigGetDeviceInfo(ref request);
        if (error != DisplayConfig.ERROR_SUCCESS)
        {
            // 名前が取れなくても外部モニターであることは変わらない。表示経路の番号で代わりの ID を作る。
            Logger.ApiError("DisplayConfigGetDeviceInfo(GET_TARGET_NAME)", error);

            var fallback = $"target:{path.targetInfo.adapterId.HighPart:X8}{path.targetInfo.adapterId.LowPart:X8}:{path.targetInfo.id}";
            return new MonitorInfo(fallback, fallback, Strings.Monitor_Unnamed, isPrimary);
        }

        var modelKey = ModelKeyFrom(request);
        var name = string.IsNullOrWhiteSpace(request.monitorFriendlyDeviceName)
            ? string.Format(Strings.Monitor_UnnamedWithModel, modelKey)
            : request.monitorFriendlyDeviceName.Trim();

        var id = string.IsNullOrWhiteSpace(request.monitorDevicePath) ? modelKey : request.monitorDevicePath;

        return new MonitorInfo(id, modelKey, name, isPrimary);
    }

    /// <summary>
    /// デバイスパス \\?\DISPLAY#GSM5B7F#... の 2 つ目の区切りが型番（PnP の製造元 3 文字＋製品コード）。
    /// 取れなければ EDID の値から作る。
    /// </summary>
    private static string ModelKeyFrom(in DisplayConfig.DISPLAYCONFIG_TARGET_DEVICE_NAME name)
    {
        var parts = (name.monitorDevicePath ?? string.Empty).Split('#');
        if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1])) return parts[1].ToUpperInvariant();

        return $"{name.edidManufactureId:X4}{name.edidProductCodeId:X4}";
    }

    private static bool IsInternal(uint technology) => technology
        is DisplayConfig.OUTPUT_TECHNOLOGY_INTERNAL
        or DisplayConfig.OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED
        or DisplayConfig.OUTPUT_TECHNOLOGY_UDI_EMBEDDED;
}
