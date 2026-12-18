using System.Globalization;
using System.Text.Json;
using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;
using neo_bpsys_wpf.MotionStudio.Models;

namespace neo_bpsys_wpf.MotionStudio.Services;

/// <summary>
/// 把「预设 + 参数」编译成宿主的 <see cref="FrontedNodeGraph"/>。
/// 生成的图与内置 Designer 手工连的图完全等价，两边可以互相编辑。
/// </summary>
public sealed class MotionGraphBuilder
{
    /// <summary>预设清单。</summary>
    public static IReadOnlyList<PresetItem> Presets { get; } =
    [
        new() { Id = "fade-in", DisplayName = "淡入", Kind = FrontedBehaviorKind.Transition, Hint = "内容出现时由透明渐显，最稳的默认选择。" },
        new() { Id = "slide-in", DisplayName = "滑入", Kind = FrontedBehaviorKind.Transition, Hint = "从一侧平移进入并同时渐显。", SupportsDirection = true },
        new() { Id = "pop-in", DisplayName = "弹入", Kind = FrontedBehaviorKind.Transition, Hint = "从小放大到原尺寸，带回弹感。" },
        new() { Id = "fade-out", DisplayName = "淡出（退出）", Kind = FrontedBehaviorKind.Transition, Hint = "写进退出图：新内容提交前先把旧内容淡出。" },
        new() { Id = "pulse-once", DisplayName = "闪一下", Kind = FrontedBehaviorKind.OneShot, Hint = "短暂变暗再恢复，用于提示。" },
        new() { Id = "blink-twice", DisplayName = "闪两下", Kind = FrontedBehaviorKind.OneShot, Hint = "连续两次明暗跳动，比闪一下更抓眼。" },
        new() { Id = "fade-in-once", DisplayName = "淡入（单次）", Kind = FrontedBehaviorKind.OneShot, Hint = "事件发生时把控件从透明拉到不透明。禁选位这类没有转场通道的控件用它。" },
        new() { Id = "slide-in-once", DisplayName = "滑入（单次）", Kind = FrontedBehaviorKind.OneShot, Hint = "事件发生时从一侧滑进来，带方向参数。" },
        new() { Id = "pop-once", DisplayName = "弹一下", Kind = FrontedBehaviorKind.OneShot, Hint = "从小放大回弹，单次触发。" },
        new() { Id = "spin-once", DisplayName = "旋一下", Kind = FrontedBehaviorKind.OneShot, Hint = "旋转一定角度回正，单次触发。" },
        new() { Id = "wipe-in-once", DisplayName = "卷帘出现（单次）", Kind = FrontedBehaviorKind.OneShot, Hint = "按方向从一边「拉开」显现，可配禁选这类语义事件。", SupportsDirection = true },
        new() { Id = "wipe-out-once", DisplayName = "卷帘收起（单次）", Kind = FrontedBehaviorKind.OneShot, Hint = "按方向从一边「卷走」隐藏。", SupportsDirection = true },
        new() { Id = "shake-once", DisplayName = "抖一下", Kind = FrontedBehaviorKind.OneShot, Hint = "左右轻晃，用于强调。" },
        new() { Id = "breathe-loop", DisplayName = "呼吸", Kind = FrontedBehaviorKind.Loop, Hint = "循环明暗呼吸，用于持续高亮。" },
        new() { Id = "heartbeat-loop", DisplayName = "心跳", Kind = FrontedBehaviorKind.Loop, Hint = "循环缩放脉冲，用于持续强调。" },
        new() { Id = "wipe-in", DisplayName = "卷帘出现", Kind = FrontedBehaviorKind.Transition, Hint = "内容出现时按方向展开显现。", SupportsDirection = true },
        new() { Id = "wipe-out", DisplayName = "卷帘收起", Kind = FrontedBehaviorKind.Transition, Hint = "写进退出图：提交前按方向卷走旧内容。", SupportsDirection = true },
        new() { Id = "spin-in", DisplayName = "旋转进入", Kind = FrontedBehaviorKind.Transition, Hint = "带角度旋入并渐显。" },
        new() { Id = "zoom-out", DisplayName = "缩小消失", Kind = FrontedBehaviorKind.Transition, Hint = "写进退出图：提交前缩小并淡出。" }
    ];

    /// <summary>按预设构造一个完整行为。</summary>
    public FrontedBehavior Build(string presetId, MotionParameters p, TriggerDescriptor trigger, string behaviorName, string target)
    {
        var behavior = new FrontedBehavior
        {
            Name = string.IsNullOrWhiteSpace(behaviorName) ? presetId : behaviorName,
            Enabled = true
        };

        var duration = Math.Clamp(p.DurationMs, 60, 5000);
        var easing = NormalizeEasing(p.Easing);

        switch (presetId)
        {
            case "fade-in":
                behavior.Kind = FrontedBehaviorKind.Transition;
                behavior.TransitionTrigger = trigger;
                behavior.EnterGraph = Chain(g =>
                [
                    Set(g, 220, 0, target, "Opacity", "0"),
                    Animate(g, 460, 0, target, "Opacity", "0", "1", duration, easing)
                ]);
                break;

            case "slide-in":
                behavior.Kind = FrontedBehaviorKind.Transition;
                behavior.TransitionTrigger = trigger;
                behavior.EnterGraph = Chain(g =>
                {
                    var (property, from) = OffsetFor(p.Direction, p.DistancePx);
                    var nodes = new List<FrontedNode>
                    {
                        Animate(g, 460, 0, target, property, from, "0", duration, easing)
                    };
                    if (p.IncludeFade)
                    {
                        nodes.Insert(0, Set(g, 220, 0, target, "Opacity", "0"));
                        nodes.Add(Animate(g, 700, 0, target, "Opacity", "0", "1", duration, easing));
                    }

                    return nodes.ToArray();
                });
                break;

            case "pop-in":
                behavior.Kind = FrontedBehaviorKind.Transition;
                behavior.TransitionTrigger = trigger;
                if (p.IncludeFade)
                {
                    behavior.EnterGraph = Parallel(g =>
                    [
                        [
                            Set(g, 240, -140, target, "Opacity", "0"),
                            Animate(g, 480, -140, target, "Opacity", "0", "1", duration, easing)
                        ],
                        [
                            Animate(g, 240, 140, target, "ScaleX", Scale(p.FromScale), "1", duration, "BackOut"),
                            Animate(g, 480, 140, target, "ScaleY", Scale(p.FromScale), "1", duration, "BackOut")
                        ]
                    ]);
                }
                else
                {
                    behavior.EnterGraph = Parallel(g =>
                    [
                        [
                            Animate(g, 240, 0, target, "ScaleX", Scale(p.FromScale), "1", duration, "BackOut")
                        ],
                        [
                            Animate(g, 240, 120, target, "ScaleY", Scale(p.FromScale), "1", duration, "BackOut")
                        ]
                    ]);
                }

                break;

            case "fade-out":
                behavior.Kind = FrontedBehaviorKind.Transition;
                behavior.TransitionTrigger = trigger;
                behavior.ExitGraph = Chain(g =>
                [
                    Animate(g, 220, 0, target, "Opacity", "1", "0", duration, easing)
                ]);
                break;

            case "pulse-once":
                behavior.Kind = FrontedBehaviorKind.OneShot;
                behavior.Trigger = trigger;
                behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                behavior.Graph = Chain(g =>
                [
                    Animate(g, 220, 0, target, "Opacity", "1", "0.35", Math.Max(60, duration / 2), easing),
                    Animate(g, 460, 0, target, "Opacity", "0.35", "1", Math.Max(60, duration / 2), easing)
                ]);
                break;

            case "fade-in-once":
                behavior.Kind = FrontedBehaviorKind.OneShot;
                behavior.Trigger = trigger;
                behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                behavior.Graph = Chain(g =>
                [
                    Set(g, 220, 0, target, "Opacity", "0"),
                    Animate(g, 460, 0, target, "Opacity", "0", "1", duration, easing)
                ]);
                break;

            case "slide-in-once":
                behavior.Kind = FrontedBehaviorKind.OneShot;
                behavior.Trigger = trigger;
                behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                behavior.Graph = Chain(g =>
                {
                    var (property, from) = OffsetFor(p.Direction, p.DistancePx);
                    var nodes = new List<FrontedNode>
                    {
                        Animate(g, 420, 0, target, property, from, "0", duration, easing)
                    };
                    if (p.IncludeFade)
                    {
                        nodes.Insert(0, Set(g, 220, 0, target, "Opacity", "0"));
                        nodes.Add(Animate(g, 640, 0, target, "Opacity", "0", "1", duration, easing));
                    }

                    return nodes.ToArray();
                });
                break;

            case "blink-twice":
                behavior.Kind = FrontedBehaviorKind.OneShot;
                behavior.Trigger = trigger;
                behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                behavior.Graph = Chain(g =>
                {
                    var half = Math.Max(50, duration / 4);
                    return
                    [
                        Animate(g, 220, 0, target, "Opacity", "1", "0.25", half, easing),
                        Animate(g, 400, 0, target, "Opacity", "0.25", "1", half, easing),
                        Animate(g, 580, 0, target, "Opacity", "1", "0.25", half, easing),
                        Animate(g, 760, 0, target, "Opacity", "0.25", "1", half, easing)
                    ];
                });
                break;

            case "pop-once":
                behavior.Kind = FrontedBehaviorKind.OneShot;
                behavior.Trigger = trigger;
                behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                behavior.Graph = Parallel(g =>
                {
                    var from = Scale(p.FromScale);
                    if (!p.IncludeFade)
                    {
                        return
                        [
                            [Animate(g, 220, 0, target, "ScaleX", from, "1", duration, "BackOut")],
                            [Animate(g, 220, 120, target, "ScaleY", from, "1", duration, "BackOut")]
                        ];
                    }

                    return
                    [
                        [
                            Animate(g, 220, -140, target, "ScaleX", from, "1", duration, "BackOut"),
                            Animate(g, 460, -140, target, "ScaleY", from, "1", duration, "BackOut")
                        ],
                        [
                            Set(g, 220, 140, target, "Opacity", "0"),
                            Animate(g, 460, 140, target, "Opacity", "0", "1", duration, easing)
                        ]
                    ];
                });
                break;

            case "spin-once":
                behavior.Kind = FrontedBehaviorKind.OneShot;
                behavior.Trigger = trigger;
                behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                behavior.Graph = Chain(g =>
                [
                    Set(g, 200, 0, target, "Rotation", "-18"),
                    Set(g, 320, 0, target, "Opacity", "0"),
                    Animate(g, 520, 0, target, "Rotation", "-18", "0", duration, "BackOut"),
                    Animate(g, 700, 0, target, "Opacity", "0", "1", duration, easing)
                ]);
                break;

            case "wipe-in-once":
            case "wipe-in":
            {
                var (property, hidden) = WipeFor(p.Direction);
                behavior.Kind = presetId == "wipe-in"
                    ? FrontedBehaviorKind.Transition
                    : FrontedBehaviorKind.OneShot;
                if (behavior.Kind == FrontedBehaviorKind.Transition)
                {
                    behavior.TransitionTrigger = trigger;
                    behavior.EnterGraph = Chain(g =>
                    [
                        Set(g, 200, 0, target, property, hidden),
                        Animate(g, 420, 0, target, property, hidden, "0", duration, easing)
                    ]);
                }
                else
                {
                    behavior.Trigger = trigger;
                    behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                    behavior.Graph = Chain(g =>
                    [
                        Set(g, 200, 0, target, property, hidden),
                        Animate(g, 420, 0, target, property, hidden, "0", duration, easing)
                    ]);
                }

                break;
            }

            case "wipe-out-once":
            case "wipe-out":
            {
                var (property, hidden) = WipeFor(p.Direction);
                behavior.Kind = presetId == "wipe-out"
                    ? FrontedBehaviorKind.Transition
                    : FrontedBehaviorKind.OneShot;
                if (behavior.Kind == FrontedBehaviorKind.Transition)
                {
                    behavior.TransitionTrigger = trigger;
                    behavior.ExitGraph = Chain(g =>
                    [
                        Animate(g, 420, 0, target, property, "0", hidden, duration, easing)
                    ]);
                }
                else
                {
                    behavior.Trigger = trigger;
                    behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                    behavior.Graph = Chain(g =>
                    [
                        Animate(g, 420, 0, target, property, "0", hidden, duration, easing)
                    ]);
                }

                break;
            }

            case "spin-in":
                behavior.Kind = FrontedBehaviorKind.Transition;
                behavior.TransitionTrigger = trigger;
                behavior.EnterGraph = Chain(g =>
                [
                    Set(g, 200, 0, target, "Rotation", "-18"),
                    Set(g, 320, 0, target, "Opacity", "0"),
                    Animate(g, 520, 0, target, "Rotation", "-18", "0", duration, "BackOut"),
                    Animate(g, 700, 0, target, "Opacity", "0", "1", duration, easing)
                ]);
                break;

            case "zoom-out":
                behavior.Kind = FrontedBehaviorKind.Transition;
                behavior.TransitionTrigger = trigger;
                behavior.ExitGraph = Parallel(g =>
                [
                    [
                        Animate(g, 300, -120, target, "ScaleX", "1", Scale(p.FromScale), duration, easing),
                        Animate(g, 520, -120, target, "ScaleY", "1", Scale(p.FromScale), duration, easing)
                    ],
                    [
                        Animate(g, 300, 120, target, "Opacity", "1", "0", duration, easing)
                    ]
                ]);
                break;

            case "shake-once":
                behavior.Kind = FrontedBehaviorKind.OneShot;
                behavior.Trigger = trigger;
                behavior.ReentryPolicy = FrontedReentryPolicy.IgnoreIfRunning;
                behavior.Graph = Chain(g =>
                {
                    var quarter = Math.Max(50, duration / 4);
                    return
                    [
                        Animate(g, 220, 0, target, "Rotation", "0", "-4", quarter, "CubicOut"),
                        Animate(g, 460, 0, target, "Rotation", "-4", "4", quarter * 2, "SineInOut"),
                        Animate(g, 700, 0, target, "Rotation", "4", "0", quarter, "CubicInOut")
                    ];
                });
                break;

            case "heartbeat-loop":
                behavior.Kind = FrontedBehaviorKind.Loop;
                behavior.StartTrigger = trigger;
                behavior.StartGraph = Chain(g =>
                [
                    Set(g, 220, 0, target, "ScaleX", "1"),
                    Set(g, 340, 0, target, "ScaleY", "1")
                ]);
                behavior.LoopGraph = Parallel(g =>
                [
                    [
                        Animate(g, 300, -120, target, "ScaleX", "1", "1.06", duration, "SineInOut"),
                        Animate(g, 520, -120, target, "ScaleX", "1.06", "1", duration, "SineInOut")
                    ],
                    [
                        Animate(g, 300, 120, target, "ScaleY", "1", "1.06", duration, "SineInOut"),
                        Animate(g, 520, 120, target, "ScaleY", "1.06", "1", duration, "SineInOut")
                    ]
                ]);
                behavior.StopGraph = Chain(g =>
                [
                    Node(g, "action.resetProperty", 220, 0, target, ("PropertyName", "All"))
                ]);
                break;

            case "breathe-loop":
                behavior.Kind = FrontedBehaviorKind.Loop;
                behavior.StartTrigger = trigger;
                behavior.StartGraph = Chain(g =>
                [
                    Set(g, 220, 0, target, "Opacity", "1")
                ]);
                behavior.LoopGraph = Chain(g =>
                [
                    Animate(g, 220, 0, target, "Opacity", "1", "0.65", duration, "SineInOut"),
                    Animate(g, 460, 0, target, "Opacity", "0.65", "1", duration, "SineInOut")
                ]);
                behavior.StopGraph = Chain(g =>
                [
                    Node(g, "action.resetProperty", 220, 0, target, ("PropertyName", "All"))
                ]);
                break;

            default:
                throw new ArgumentException($"未知预设：{presetId}", nameof(presetId));
        }

        return behavior;
    }

    private static string NormalizeEasing(string easing) =>
        EasingOptions.All.Contains(easing) ? easing : "CubicOut";

    private static (string Property, string From) OffsetFor(string direction, double distance)
    {
        var d = Math.Abs(distance) < 1 ? 120 : Math.Round(distance, 0);
        return direction switch
        {
            "Right" => ("VisualOffsetX", Fmt(+d)),
            "Up" => ("VisualOffsetY", Fmt(+d)),
            "Down" => ("VisualOffsetY", Fmt(-d)),
            _ => ("VisualOffsetX", Fmt(-d))
        };
    }

    /// <summary>卷帘用哪条裁剪边 + 完全隐藏时的百分比值。</summary>
    /// <remarks>
    /// 裁剪遮挡的语义是「从该侧裁掉多少」：把右侧裁满 100% 就只剩左边一条线，
    /// 再把右侧裁切量收到 0，画面就是从左边一路展开到右边。
    /// </remarks>
    private static (string Property, string Hidden) WipeFor(string direction) =>
        direction switch
        {
            "Right" => ("ClipInsetLeft", "100%"),
            "Up" => ("ClipInsetBottom", "100%"),
            "Down" => ("ClipInsetTop", "100%"),
            _ => ("ClipInsetRight", "100%")
        };

    private static string Scale(double value) => Fmt(Math.Clamp(value, 0.05, 3));

    private static string Fmt(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>一条主线：start → 各动作 → end。</summary>
    private static FrontedNodeGraph Chain(Func<FrontedNodeGraph, FrontedNode[]> actions)
    {
        var graph = new FrontedNodeGraph();
        var start = Node(graph, "flow.start", 0, 0);
        var end = Node(graph, "flow.end", 1000, 0);
        var nodes = actions(graph);
        var previous = start;
        foreach (var node in nodes)
        {
            Link(graph, previous, "Out", node, "In");
            previous = node;
        }
        Link(graph, previous, "Out", end, "In");
        return graph;
    }

    /// <summary>多条分支并行，全部完成后汇合到 end。</summary>
    private static FrontedNodeGraph Parallel(Func<FrontedNodeGraph, FrontedNode[][]> buildBranches)
    {
        var graph = new FrontedNodeGraph();
        var start = Node(graph, "flow.start", 0, 0);
        var branches = buildBranches(graph);
        var parallel = Node(graph, "flow.parallel", 160, 0, ("BranchCount", branches.Length));
        var end = Node(graph, "flow.end", 1000, 0);
        Link(graph, start, "Out", parallel, "In");

        for (var i = 0; i < branches.Length; i++)
        {
            var branch = branches[i];
            if (branch.Length == 0)
            {
                continue;
            }

            Link(graph, parallel, $"Branch{i + 1}", branch[0], "In");
            for (var j = 0; j < branch.Length - 1; j++)
            {
                Link(graph, branch[j], "Out", branch[j + 1], "In");
            }
            Link(graph, branch[^1], "Out", end, "In");
        }

        return graph;
    }

    private static FrontedNode Node(FrontedNodeGraph graph, string nodeType, double x, double y, params (string Key, object? Value)[] props)
    {
        var node = new FrontedNode { NodeType = nodeType, X = x, Y = y };
        foreach (var (key, value) in props)
        {
            node.Properties[key] = ToElement(value);
        }
        graph.Nodes.Add(node);
        return node;
    }

    private static FrontedNode Node(FrontedNodeGraph graph, string nodeType, double x, double y, string target, params (string Key, object? Value)[] props)
    {
        var all = new List<(string Key, object? Value)> { ("Target", target), ("TargetLayer", "Auto") };
        all.AddRange(props);
        return Node(graph, nodeType, x, y, all.ToArray());
    }

    private static FrontedNode Set(FrontedNodeGraph graph, double x, double y, string target, string property, string value) =>
        Node(graph, "action.setProperty", x, y, target, ("PropertyName", property), ("Value", value));

    private static FrontedNode Animate(FrontedNodeGraph graph, double x, double y, string target,
        string property, string from, string to, int durationMs, string easing) =>
        Node(graph, "action.animateProperty", x, y, target,
            ("PropertyName", property), ("From", from), ("To", to),
            ("DurationMs", durationMs), ("Easing", easing), ("WaitForCompletion", true));

    private static void Link(FrontedNodeGraph graph, FrontedNode from, string fromPort, FrontedNode to, string toPort)
    {
        graph.Connections.Add(new FrontedNodeConnection
        {
            SourceNodeId = from.NodeId,
            SourcePort = fromPort,
            TargetNodeId = to.NodeId,
            TargetPort = toPort
        });
    }

    private static JsonElement ToElement(object? value) => value switch
    {
        null => JsonSerializer.SerializeToElement<string?>(null),
        JsonElement element => element,
        int i => JsonSerializer.SerializeToElement(i),
        double d => JsonSerializer.SerializeToElement(d),
        bool b => JsonSerializer.SerializeToElement(b),
        _ => JsonSerializer.SerializeToElement(value.ToString())
    };
}