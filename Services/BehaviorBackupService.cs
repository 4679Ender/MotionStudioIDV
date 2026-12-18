using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;

namespace neo_bpsys_wpf.MotionStudio.Services;

/// <summary>一条备份记录。</summary>
public sealed record BackupEntry(string Path, DateTimeOffset Time, string WindowType)
{
    public string Display => $"{Time.LocalDateTime:MM-dd HH:mm:ss} · {WindowType}";
}

/// <summary>
/// 行为文档的本地快照。写活动包之前先留一份，出事可以一键还原。
/// </summary>
public sealed class BehaviorBackupService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _root;

    public BehaviorBackupService(string root)
    {
        _root = root;
        Directory.CreateDirectory(_root);
    }

    public string Save(FrontedBehaviorDocument document)
    {
        var windowType = string.IsNullOrWhiteSpace(document.WindowType) ? "unknown" : document.WindowType!;
        var folder = Path.Combine(_root, windowType);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(document, Options));

        // 只保留最近 40 份，避免长期堆垃圾。
        foreach (var stale in new DirectoryInfo(folder).GetFiles("*.json")
                     .OrderByDescending(f => f.CreationTimeUtc).Skip(40))
        {
            try { stale.Delete(); } catch { /* 忽略清理失败 */ }
        }

        return path;
    }

    /// <summary>直接快照一个磁盘文件（用于首次写入布局包前的布局文件备份）。</summary>
    public string? SaveFile(string windowType, string sourcePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            {
                return null;
            }

            var folder = Path.Combine(_root, windowType);
            Directory.CreateDirectory(folder);
            var name = Path.GetFileNameWithoutExtension(sourcePath);
            var path = Path.Combine(folder, $"{name}-layout-{DateTime.Now:yyyyMMdd-HHmmss-fff}{Path.GetExtension(sourcePath)}");
            File.Copy(sourcePath, path, overwrite: false);
            return path;
        }
        catch
        {
            return null;
        }
    }

    public IReadOnlyList<BackupEntry> List(string windowType)
    {
        var folder = Path.Combine(_root, windowType);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return new DirectoryInfo(folder).GetFiles("*.json")
            .OrderByDescending(f => f.CreationTimeUtc)
            .Select(f => new BackupEntry(f.FullName, f.CreationTimeUtc, windowType))
            .ToArray();
    }

    public FrontedBehaviorDocument? Load(BackupEntry entry)
    {
        try
        {
            return JsonSerializer.Deserialize<FrontedBehaviorDocument>(
                File.ReadAllText(entry.Path), Options);
        }
        catch
        {
            return null;
        }
    }
}