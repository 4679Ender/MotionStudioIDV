using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging.Abstractions;
using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;
using neo_bpsys_wpf.Core.Services.FrontedLayout;
using neo_bpsys_wpf.MotionStudio.Models;
using neo_bpsys_wpf.MotionStudio.Services;

// 不启动 WPF，只验证「预设 → 节点图」的编译结果是否自洽。
// 用法：
//   dotnet run                 → 结构自检 + 打印 slide-in 的 JSON
//   dotnet run -- save-repro   → 在临时副本上完整复现一次「载入 → 追加 → 保存」，打印真实异常与落盘路径

if (args.Length > 0 && args[0] == "save-repro")
{
    return SaveRepro.Run();
}

var builder = new MotionGraphBuilder();
var options = new JsonSerializerOptions
{
    WriteIndented = true,
    Converters = { new JsonStringEnumConverter() }
};

var trigger = new TriggerDescriptor
{
    EventType = "Selection.CharacterBanned",
    Filters =
    [
        new TriggerFilter
        {
            Left = "Event.Camp",
            Operator = TriggerFilterOperator.Equals,
            Right = "Hun",
            RightValueKind = TriggerFilterValueKind.Literal
        }
    ]
};

var failures = 0;

foreach (var preset in MotionGraphBuilder.Presets)
{
    var behavior = builder.Build(
        preset.Id,
        new MotionParameters { DurationMs = 420, DistancePx = 140, FromScale = 0.8, Easing = "CubicOut", Direction = "Left" },
        trigger,
        preset.DisplayName,
        "Self");

    foreach (var (name, graph) in Graphs(behavior))
    {
        if (graph.Nodes.Count == 0)
        {
            continue;
        }

        var starts = graph.Nodes.Count(n => n.NodeType == "flow.start");
        var ends = graph.Nodes.Count(n => n.NodeType == "flow.end");
        var dangling = graph.Nodes.Where(n => n.NodeType != "flow.end" && graph.GetOutgoing(n.NodeId).Count == 0).ToArray();
        var unreachable = graph.Nodes.Where(n => n.NodeType != "flow.start" && graph.GetIncoming(n.NodeId).Count == 0).ToArray();

        var ok = starts == 1 && ends == 1 && dangling.Length == 0 && unreachable.Length == 0;
        if (!ok)
        {
            failures++;
        }

        Console.WriteLine($"[{(ok ? "OK  " : "FAIL")}] {preset.Id,-14} {name,-11} nodes={graph.Nodes.Count,2} conns={graph.Connections.Count,2} start={starts} end={ends} dangling={dangling.Length} unreachable={unreachable.Length}");
    }
}

var sample = builder.Build(
    "slide-in",
    new MotionParameters { DurationMs = 420, DistancePx = 140, Easing = "CubicOut", Direction = "Left" },
    trigger,
    "选人卡滑入",
    "Self");

Console.WriteLine();
Console.WriteLine("== slide-in 生成的进入图 JSON ==");
Console.WriteLine(JsonSerializer.Serialize(new { sample.Name, sample.Kind, Enter = sample.EnterGraph }, options));
Console.WriteLine();
Console.WriteLine(failures == 0 ? "全部预设图结构自洽。" : $"有 {failures} 个图结构有问题。");
return failures == 0 ? 0 : 1;

static IEnumerable<(string Name, FrontedNodeGraph Graph)> Graphs(FrontedBehavior b)
{
    yield return ("Graph", b.Graph);
    yield return ("StartGraph", b.StartGraph);
    yield return ("LoopGraph", b.LoopGraph);
    yield return ("StopGraph", b.StopGraph);
    yield return ("ExitGraph", b.ExitGraph);
    yield return ("EnterGraph", b.EnterGraph);
}

/// <summary>在临时副本上复现「写入活动布局包」，用于定位真实运行时的异常。</summary>
internal static class SaveRepro
{
    public static int Run()
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "neo-bpsys-wpf");
        var realRoot = Path.Combine(appData, "FrontedLayoutPackages");
        var builtInLayouts = @"C:\Program Files\neo-bpsys-wpf\Resources\FrontedLayouts";

        var tempRoot = Path.Combine(Path.GetTempPath(), "bpsys-repro-" + Guid.NewGuid().ToString("N")[..8]);
        CopyDirectory(realRoot, tempRoot);

        var activeJson = File.ReadAllText(Path.Combine(tempRoot, "active-package.json"));
        Console.WriteLine($"活动包状态：{activeJson.Replace("\r", " ").Replace("\n", " ")}");
        Console.WriteLine($"临时根目录：{tempRoot}");

        var manager = new FrontedLayoutPackageManager(tempRoot, builtInLayouts);
        var service = new FrontedBehaviorService(
            new FrontedUserLayoutStore(Path.Combine(tempRoot, "local-user-layouts")),
            manager,
            NullLogger<FrontedBehaviorService>.Instance);

        try
        {
            var document = service.LoadDocumentAsync("BpWindow").GetAwaiter().GetResult();
            Console.WriteLine($"载入成功：sets={document.ControlBehaviorSets.Count}");

            var set = document.GetOrCreateSet(Guid.Parse("11111111-2222-3333-4444-555555555555"), "HunBanCurrent0");
            var behavior = new MotionGraphBuilder().Build(
                "fade-in",
                new MotionParameters(),
                new TriggerDescriptor { EventType = "Selection.CharacterBanned" },
                "repro-fade-in",
                "Self");
            set.Behaviors.Add(behavior);

            service.SaveDocumentAsync(document).GetAwaiter().GetResult();
            Console.WriteLine($"保存成功：sets={document.ControlBehaviorSets.Count}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"!!! 抛出 {ex.GetType().FullName}: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            return 1;
        }

        var written = Path.Combine(tempRoot, "converted-v2-bf4b65a53bf513e5", "FrontedBehaviors", "BpWindow.behaviors.json");
        Console.WriteLine($"写入文件存在：{File.Exists(written)}");
        if (File.Exists(written))
        {
            var text = File.ReadAllText(written);
            Console.WriteLine($"文件大小：{text.Length}，包含 repro-fade-in：{text.Contains("repro-fade-in")}");
        }

        // 二次载入，确认能读回（若这里抛异常，说明落盘 JSON 无法被宿主反序列化）
        try
        {
            var reloaded = service.LoadDocumentAsync("BpWindow").GetAwaiter().GetResult();
            Console.WriteLine($"二次载入：sets={reloaded.ControlBehaviorSets.Count}，找到 repro={reloaded.ControlBehaviorSets.Any(s => s.Behaviors.Any(b => b.Name == "repro-fade-in"))}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"!!! 二次载入失败 {ex.GetType().FullName}: {ex.Message}");
            return 1;
        }

        try { Directory.Delete(tempRoot, true); } catch { }
        return 0;
    }

    private static void CopyDirectory(string source, string target)
    {
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(dir.Replace(source, target));
        }
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var dest = file.Replace(source, target);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, true);
        }
    }
}