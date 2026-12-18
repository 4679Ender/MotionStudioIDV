using System.IO;
using System.Text.Json;
using neo_bpsys_wpf.MotionStudio.Models;

namespace neo_bpsys_wpf.MotionStudio.Services;

/// <summary>
/// 记录插件写过的每条动效的原始参数。
/// 宿主的 <c>FrontedNodeGraph</c> 只是编译产物，「时长 400 的闪一下」在图上被拆成两段 200ms，
/// 单靠反推无法无损还原，所以这里以 side-car JSON 保存一份权威参数。
/// </summary>
public sealed class BehaviorParamsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _path;
    private readonly Dictionary<string, Entry> _map = new(StringComparer.Ordinal);

    public BehaviorParamsStore(string folder)
    {
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "behavior-params.json");
        Load();
    }

    /// <summary>一条动效的权威参数快照。</summary>
    public sealed class Entry
    {
        public string PresetId { get; set; } = string.Empty;
        public int DurationMs { get; set; } = 400;
        public double DistancePx { get; set; } = 120;
        public double FromScale { get; set; } = 0.82;
        public string Easing { get; set; } = "CubicOut";
        public string Direction { get; set; } = "Left";
        public bool IncludeFade { get; set; } = true;
        public string EventType { get; set; } = string.Empty;
    }

    private static string Key(string windowId, Guid controlGuid, string behaviorName) =>
        $"{windowId}|{controlGuid:D}|{behaviorName}";

    public Entry? Find(string windowId, Guid controlGuid, string behaviorName) =>
        _map.TryGetValue(Key(windowId, controlGuid, behaviorName), out var entry) ? entry : null;

    public void Save(string windowId, Guid controlGuid, string behaviorName, Entry entry)
    {
        _map[Key(windowId, controlGuid, behaviorName)] = entry;
        Persist();
    }

    public void Remove(string windowId, Guid controlGuid, string behaviorName)
    {
        if (_map.Remove(Key(windowId, controlGuid, behaviorName)))
        {
            Persist();
        }
    }

    /// <summary>把某个控件的记录整体清掉（控件被删除或行为集重建时用）。</summary>
    public void RemoveControl(string windowId, Guid controlGuid)
    {
        var prefix = $"{windowId}|{controlGuid:D}|";
        var keys = _map.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (keys.Length == 0)
        {
            return;
        }

        foreach (var key in keys)
        {
            _map.Remove(key);
        }

        Persist();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<Dictionary<string, Entry>>(
                File.ReadAllText(_path), JsonOptions);
            if (loaded is null)
            {
                return;
            }

            foreach (var pair in loaded)
            {
                _map[pair.Key] = pair.Value;
            }
        }
        catch
        {
            // 参数快照损坏不影响主流程，忽略即可（会退化成按图反推）。
        }
    }

    private void Persist()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_map, JsonOptions));
        }
        catch
        {
            // 写不进去也不阻断动效写入。
        }
    }
}