using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;

namespace neo_bpsys_wpf.MotionStudio.Models;

/// <summary>前台窗口条目。</summary>
public sealed record WindowItem(string Id, string DisplayName)
{
    public override string ToString() => DisplayName;
}

/// <summary>控件条目（普通控件或动画部件）。</summary>
public sealed class ControlItem
{
    public required string Key { get; init; }
    public required string DisplayName { get; init; }
    public required string ControlType { get; init; }

    /// <summary>控件的行为锚点，允许在写入时补发。</summary>
    public Guid BehaviorGuid { get; set; }

    public string? PartName { get; init; }

    /// <summary>活动布局包里这个控件是否还没有行为锚点。没有锚点时宿主会丢弃行为集。</summary>
    public bool NeedsBehaviorGuid => BehaviorGuid == Guid.Empty;

    /// <summary>写入节点 Target 的引用字符串。</summary>
    public string Target => PartName is null ? "Self" : $"part:{BehaviorGuid}:{PartName}";

    public string Badge => PartName is not null
        ? $"部件 · {PartName}"
        : NeedsBehaviorGuid
            ? $"{ControlType} · 无行为锚点（写入时自动补）"
            : ControlType;

    public override string ToString() => DisplayName;
}

/// <summary>触发事件条目。</summary>
public sealed class EventItem
{
    public required string EventType { get; init; }
    public required string DisplayName { get; init; }
    public string Category { get; init; } = string.Empty;
    public IReadOnlyList<string> PayloadPaths { get; init; } = [];

    /// <summary>被当前控件名推荐（例如 Ban 位推荐 CharacterBanned）。</summary>
    public bool IsRecommended { get; set; }

    /// <summary>只有选人/换位事件会驱动 Transition 图。</summary>
    public bool SupportsTransition =>
        EventType is "Selection.CharacterPick" or "Selection.CharacterSwap";

    public string Title => IsRecommended
        ? $"⭐ {DisplayName}（推荐）"
        : $"{Category} · {DisplayName}".TrimStart(' ', '·');

    public override string ToString() => Title;
}

/// <summary>已存在的行为条目。</summary>
public sealed class BehaviorItem
{
    public required FrontedBehavior Behavior { get; init; }
    public required string Name { get; init; }
    public required string KindText { get; init; }
    public required string Summary { get; init; }

    public override string ToString() => $"{Name} · {KindText}";
}

/// <summary>动效预设。</summary>
public sealed class PresetItem
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required FrontedBehaviorKind Kind { get; init; }
    public required string Hint { get; init; }
    public bool SupportsDirection { get; init; }
    public bool IsLoop => Kind == FrontedBehaviorKind.Loop;

    public override string ToString() => DisplayName;
}

/// <summary>滑杆参数集合。</summary>
public sealed class MotionParameters
{
    /// <summary>动画时长（毫秒）。</summary>
    public int DurationMs { get; set; } = 400;

    /// <summary>入场位移距离（像素）。</summary>
    public double DistancePx { get; set; } = 120;

    /// <summary>弹入起始缩放比例。</summary>
    public double FromScale { get; set; } = 0.82;

    /// <summary>缓动名称，取值受宿主支持：Linear / SineInOut / CubicOut / CubicIn / CubicInOut / BackOut。</summary>
    public string Easing { get; set; } = "CubicOut";

    /// <summary>滑入方向：Left / Right / Up / Down。</summary>
    public string Direction { get; set; } = "Left";

    /// <summary>位移/缩放类预设是否同时叠加淡入（关掉就是纯位移，不会再有透明度变化）。</summary>
    public bool IncludeFade { get; set; } = true;
}

/// <summary>可选缓动。</summary>
public static class EasingOptions
{
    public static readonly IReadOnlyList<string> All =
    [
        "CubicOut", "BackOut", "SineInOut", "CubicInOut", "CubicIn", "Linear"
    ];
}

/// <summary>可选方向。</summary>
public static class DirectionOptions
{
    public static readonly IReadOnlyList<string> All = ["Left", "Right", "Up", "Down"];

    public static string ToDisplay(string direction) => direction switch
    {
        "Left" => "从左滑入",
        "Right" => "从右滑入",
        "Up" => "从下浮上",
        "Down" => "从上下落",
        _ => direction
    };
}