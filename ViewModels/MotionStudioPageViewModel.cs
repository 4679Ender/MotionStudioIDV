using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using neo_bpsys_wpf.Core.Abstractions.Services;
using neo_bpsys_wpf.Core.Models.FrontedLayout;
using neo_bpsys_wpf.Core.Models.FrontedLayout.Behaviors;
using neo_bpsys_wpf.Core.Services.FrontedLayout;
using neo_bpsys_wpf.MotionStudio.Models;
using neo_bpsys_wpf.MotionStudio.Services;

namespace neo_bpsys_wpf.MotionStudio.ViewModels;

/// <summary>
/// 动效工坊主页面：窗口 → 控件 → 时机 → 预设 → 滑杆 → 应用。
/// </summary>
public partial class MotionStudioPageViewModel : ObservableObject
{
    /// <summary>只有这两个事件会驱动 Transition 图（宿主只为它们排转场请求）。</summary>
    private static readonly string[] TransitionEvents = ["Selection.CharacterPick", "Selection.CharacterSwap"];

    private readonly IFrontedWindowRegistry _windowRegistry;
    private readonly IFrontedLayoutService _layoutService;
    private readonly IFrontedBehaviorService _behaviorService;
    private readonly IFrontedWindowService _windowService;
    private readonly IFrontedEventBus _eventBus;
    private readonly FrontedBehaviorEventCatalog _eventCatalog;
    private readonly BehaviorBackupService _backupService;
    private readonly BehaviorParamsStore _paramsStore;
    private readonly MotionGraphBuilder _graphBuilder;

    private FrontedWindowConfig? _windowConfig;
    private FrontedBehaviorDocument? _document;
    private string? _layoutPath;
    private bool _initialized;
    private bool _suppressEventReset;

    public MotionStudioPageViewModel(
        IFrontedWindowRegistry windowRegistry,
        IFrontedLayoutService layoutService,
        IFrontedBehaviorService behaviorService,
        IFrontedWindowService windowService,
        IFrontedEventBus eventBus,
        FrontedBehaviorEventCatalog eventCatalog,
        BehaviorBackupService backupService,
        BehaviorParamsStore paramsStore,
        MotionGraphBuilder graphBuilder)
    {
        _windowRegistry = windowRegistry;
        _layoutService = layoutService;
        _behaviorService = behaviorService;
        _windowService = windowService;
        _eventBus = eventBus;
        _eventCatalog = eventCatalog;
        _backupService = backupService;
        _paramsStore = paramsStore;
        _graphBuilder = graphBuilder;

        Presets = new ObservableCollection<PresetItem>(MotionGraphBuilder.Presets);
        SelectedPreset = Presets.FirstOrDefault();
    }

    public ObservableCollection<WindowItem> Windows { get; } = [];
    public ObservableCollection<ControlItem> Controls { get; } = [];
    public ObservableCollection<EventItem> Events { get; } = [];
    public ObservableCollection<PresetItem> Presets { get; }
    public ObservableCollection<BehaviorItem> Behaviors { get; } = [];
    public ObservableCollection<BackupEntry> Backups { get; } = [];

    public IReadOnlyList<string> EasingChoices => EasingOptions.All;
    public IReadOnlyList<string> DirectionChoices => DirectionOptions.All;
    public string[] CampChoices { get; } = ["任意", "求生者", "监管者"];
    public string[] SlotChoices { get; } = ["任意", "1号位", "2号位", "3号位", "4号位"];

    [ObservableProperty]
    private WindowItem? _selectedWindow;

    [ObservableProperty]
    private ControlItem? _selectedControl;

    [ObservableProperty]
    private EventItem? _selectedEvent;

    [ObservableProperty]
    private PresetItem? _selectedPreset;

    [ObservableProperty]
    private BehaviorItem? _selectedBehavior;

    [ObservableProperty]
    private BackupEntry? _selectedBackup;

    [ObservableProperty]
    private int _durationMs = 400;

    [ObservableProperty]
    private double _distancePx = 120;

    [ObservableProperty]
    private double _fromScale = 0.82;

    [ObservableProperty]
    private string _easing = "CubicOut";

    [ObservableProperty]
    private string _direction = "Left";

    /// <summary>位移/缩放类预设是否同时叠加淡入。</summary>
    [ObservableProperty]
    private bool _includeFade = true;

    [ObservableProperty]
    private string _camp = "任意";

    [ObservableProperty]
    private string _slot = "任意";

    [ObservableProperty]
    private string _behaviorName = "";

    [ObservableProperty]
    private string _statusMessage = "选择窗口与控件后即可套用动效。";

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>当前是否在编辑列表里选中的那条动效（应用即覆盖它）。</summary>
    [ObservableProperty]
    private bool _isEditingExisting;

    /// <summary>正在编辑的那条动效的原始名字；改名后用它把旧条目删掉。</summary>
    private string? _editingOriginalName;

    /// <summary>正在编辑的那条动效的 ID。按 ID 覆盖才不会因为改名而多出一条。</summary>
    private Guid? _editingBehaviorId;

    /// <summary>刚应用完重选列表项时，不要用图反推覆盖掉用户刚填的参数。</summary>
    private bool _suppressBehaviorLoad;

    /// <summary>当前控件是否还没有行为锚点，需要在写入时补一个。</summary>
    public bool SelectedControlNeedsGuid => SelectedControl?.NeedsBehaviorGuid == true;

    /// <summary>首次加载：窗口列表。</summary>
    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }
        _initialized = true;

        Windows.Clear();
        foreach (var registration in _windowRegistry.GetV3LayoutWindows())
        {
            Windows.Add(new WindowItem(registration.Id, registration.DisplayName));
        }

        if (Windows.Count > 0)
        {
            SelectedWindow = Windows[0];
            await LoadWindowAsync();
        }
    }

    partial void OnSelectedWindowChanged(WindowItem? value)
    {
        _ = LoadWindowAsync();
    }

    partial void OnSelectedControlChanged(ControlItem? value)
    {
        OnPropertyChanged(nameof(SelectedControlNeedsGuid));
        RecommendEvent();
        RefreshBehaviors();
    }

    partial void OnSelectedEventChanged(EventItem? value)
    {
        if (_suppressEventReset)
        {
            return;
        }

        // 事件变化时把过滤条件重置回「任意」，避免留下不存在的 payload 路径。
        Camp = "任意";
        Slot = "任意";
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        await LoadWindowAsync();
    }

    private async Task LoadWindowAsync()
    {
        if (SelectedWindow is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var windowId = SelectedWindow.Id;
            var loadResult = await _layoutService.LoadWindowConfigWithMetadataAsync(windowId);
            _windowConfig = loadResult.Config;
            _layoutPath = loadResult.Path;
            _document = await _behaviorService.LoadDocumentAsync(windowId);

            Controls.Clear();
            foreach (var (key, control) in _windowConfig.ControlLayout.Controls)
            {
                Controls.Add(new ControlItem
                {
                    Key = key,
                    DisplayName = key,
                    ControlType = control.ControlType,
                    BehaviorGuid = control.BehaviorGuid
                });
            }

            // 行为文档里声明过的动画部件也作为可动画目标暴露出来。
            foreach (var set in _document.ControlBehaviorSets)
            {
                foreach (var part in set.AnimationParts)
                {
                    Controls.Add(new ControlItem
                    {
                        Key = $"{set.DisplayName}/{part.Name}",
                        DisplayName = $"{set.DisplayName} · {part.Name}",
                        ControlType = part.Kind.ToString(),
                        BehaviorGuid = set.BehaviorGuid,
                        PartName = part.Name
                    });
                }
            }

            Events.Clear();
            foreach (var descriptor in _eventCatalog.Events)
            {
                Events.Add(new EventItem
                {
                    EventType = descriptor.EventType,
                    DisplayName = string.IsNullOrWhiteSpace(descriptor.DisplayName)
                        ? descriptor.EventType
                        : descriptor.DisplayName,
                    Category = string.IsNullOrWhiteSpace(descriptor.CategoryDisplayName)
                        ? descriptor.Category
                        : descriptor.CategoryDisplayName,
                    PayloadPaths = descriptor.PayloadFields?.Select(f => f.Path).ToArray() ?? []
                });
            }

            Backups.Clear();
            foreach (var entry in _backupService.List(windowId))
            {
                Backups.Add(entry);
            }

            SelectedControl = Controls.FirstOrDefault();
            RecommendEvent();
            RefreshBehaviors();
            StatusMessage = $"已载入 {SelectedWindow.DisplayName}：{Controls.Count} 个可动目标，{Events.Count} 个可用触发事件。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"载入失败：{ex.GetType().Name} {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>按控件名推荐触发事件：Ban 位推荐 CharacterBanned，Pick 位推荐 CharacterPick。</summary>
    private void RecommendEvent()
    {
        if (Events.Count == 0)
        {
            return;
        }

        var key = SelectedControl?.Key ?? string.Empty;
        string? target = null;
        if (key.Contains("Ban", StringComparison.OrdinalIgnoreCase))
        {
            target = "Selection.CharacterBanned";
        }
        else if (key.Contains("Pick", StringComparison.OrdinalIgnoreCase))
        {
            target = "Selection.CharacterPick";
        }

        foreach (var item in Events)
        {
            item.IsRecommended = target is not null && item.EventType == target;
        }

        var recommended = Events.FirstOrDefault(e => e.IsRecommended);
        if (recommended is null)
        {
            return;
        }

        // 刷新列表显示（推荐标记）后定位到推荐项。
        var snapshot = Events.ToArray();
        Events.Clear();
        foreach (var item in snapshot.OrderByDescending(e => e.IsRecommended))
        {
            Events.Add(item);
        }

        _suppressEventReset = true;
        SelectedEvent = recommended;
        _suppressEventReset = false;
    }

    /// <summary>选中已有动效时，把它的预设、时机和参数回填到编辑区。</summary>
    partial void OnSelectedBehaviorChanged(BehaviorItem? value)
    {
        if (_suppressBehaviorLoad || value?.Behavior is null)
        {
            return;
        }

        LoadBehaviorIntoEditor(value);
    }

    /// <summary>把一条已有动效拆回「预设 + 参数 + 时机」。</summary>
    private void LoadBehaviorIntoEditor(BehaviorItem item)
    {
        var behavior = item.Behavior;
        _editingOriginalName = behavior.Name;
        _editingBehaviorId = behavior.BehaviorId;
        IsEditingExisting = true;
        BehaviorName = behavior.Name;

        var eventType = behavior.Kind switch
        {
            FrontedBehaviorKind.Transition => behavior.TransitionTrigger?.EventType,
            FrontedBehaviorKind.Loop => behavior.StartTrigger?.EventType,
            _ => behavior.Trigger?.EventType
        };

        if (!string.IsNullOrWhiteSpace(eventType))
        {
            var match = Events.FirstOrDefault(e => e.EventType == eventType);
            if (match is not null)
            {
                _suppressEventReset = true;
                SelectedEvent = match;
                _suppressEventReset = false;
            }
        }

        var presetId = InferPresetId(behavior);

        // 插件自己写过的动效，参数快照才是权威；宿主图上的数值是编译产物（比如时长被拆成两半），反推会失真。
        var stored = SelectedWindow is null || SelectedControl is null
            ? null
            : _paramsStore.Find(SelectedWindow.Id, SelectedControl.BehaviorGuid, behavior.Name);

        if (stored is not null)
        {
            presetId = string.IsNullOrWhiteSpace(stored.PresetId) ? presetId : stored.PresetId;
            DurationMs = stored.DurationMs;
            DistancePx = stored.DistancePx;
            FromScale = stored.FromScale;
            if (EasingOptions.All.Contains(stored.Easing))
            {
                Easing = stored.Easing;
            }

            if (DirectionOptions.All.Contains(stored.Direction))
            {
                Direction = stored.Direction;
            }

            IncludeFade = stored.IncludeFade;
        }

        if (presetId is not null)
        {
            var preset = Presets.FirstOrDefault(p => p.Id == presetId);
            if (preset is not null)
            {
                SelectedPreset = preset;
            }
        }

        if (stored is not null)
        {
            StatusMessage = $"已载入「{behavior.Name}」的原始参数：改完点应用会覆盖这一条。";
            return;
        }

        var animates = AllNodes(behavior)
            .Where(n => n.NodeType == "action.animateProperty")
            .ToArray();

        var first = animates.FirstOrDefault(n => PropText(n, "PropertyName") == "Opacity") ?? animates.FirstOrDefault();
        if (first is not null)
        {
            if (int.TryParse(PropText(first, "DurationMs"), out var duration))
            {
                DurationMs = duration;
            }

            var easing = PropText(first, "Easing");
            if (!string.IsNullOrWhiteSpace(easing) && EasingOptions.All.Contains(easing))
            {
                Easing = easing;
            }
        }

        var offset = animates.FirstOrDefault(n =>
            PropText(n, "PropertyName") is "VisualOffsetX" or "VisualOffsetY");
        if (offset is not null && double.TryParse(PropText(offset, "From"), out var from))
        {
            DistancePx = Math.Abs(from);
            Direction = PropText(offset, "PropertyName") == "VisualOffsetX"
                ? (from < 0 ? "Left" : "Right")
                : (from < 0 ? "Down" : "Up");
        }

        var scale = animates.FirstOrDefault(n => PropText(n, "PropertyName") == "ScaleX")
            ?? animates.FirstOrDefault(n => PropText(n, "PropertyName") == "ScaleY");
        if (scale is not null && double.TryParse(PropText(scale, "From"), out var scaleFrom))
        {
            FromScale = Math.Clamp(scaleFrom, 0.05, 3);
        }

        // 有位移动画却没有透明度动画 → 说明这条是「纯滑入/纯弹入」。
        if (animates.Length > 0)
        {
            IncludeFade = animates.Any(n => PropText(n, "PropertyName") == "Opacity");
        }

        StatusMessage = $"已载入「{behavior.Name}」：改完参数点应用会覆盖这一条。";
    }

    /// <summary>按图结构反推这是哪个预设。名字不可靠（改名/换预设后仍是旧前缀），只看节点。</summary>
    private static string? InferPresetId(FrontedBehavior behavior)
    {
        var nodes = AllNodes(behavior).ToArray();
        var hasRotation = nodes.Any(n => PropText(n, "PropertyName") == "Rotation");
        var hasOffset = nodes.Any(n => PropText(n, "PropertyName") is "VisualOffsetX" or "VisualOffsetY");
        var hasScale = nodes.Any(n => PropText(n, "PropertyName") is "ScaleX" or "ScaleY");
        var clipNodes = nodes
            .Where(n => PropText(n, "PropertyName")?.StartsWith("ClipInset", StringComparison.Ordinal) == true)
            .ToArray();
        var hasClip = clipNodes.Length > 0;
        var clipOutward = clipNodes.Any(n =>
        {
            var to = PropText(n, "To");
            return to is not null && to.Contains('%');
        });
        var opacityAnimates = nodes
            .Where(n => n.NodeType == "action.animateProperty" && PropText(n, "PropertyName") == "Opacity")
            .ToArray();
        var isExit = behavior.ExitGraph.Nodes.Count > 0;

        return behavior.Kind switch
        {
            FrontedBehaviorKind.Loop => hasScale ? "heartbeat-loop" : "breathe-loop",
            FrontedBehaviorKind.Transition => hasClip
                ? (isExit ? "wipe-out" : "wipe-in")
                : hasRotation ? "spin-in"
                : hasScale ? (isExit ? "zoom-out" : "pop-in")
                : hasOffset ? "slide-in"
                : isExit ? "fade-out"
                : "fade-in",
            _ => hasClip ? (clipOutward ? "wipe-out-once" : "wipe-in-once")
                : hasRotation ? (opacityAnimates.Length == 0 ? "shake-once" : "spin-once")
                : hasScale ? "pop-once"
                : hasOffset ? "slide-in-once"
                : opacityAnimates.Length >= 4 ? "blink-twice"
                : opacityAnimates.Length >= 2 ? "pulse-once"
                : "fade-in-once"
        };
    }

    /// <summary>把名字里的旧预设前缀换成当前预设，避免「名字说淡入、图其实是滑入」。</summary>
    private string NormalizePresetPrefix(string name)
    {
        if (SelectedPreset is null || string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        // 已经带当前预设前缀就直接返回，否则会被更短的前缀（如「淡入」之于「淡入（单次）」）二次替换。
        if (name.StartsWith(SelectedPreset.DisplayName, StringComparison.Ordinal))
        {
            return name;
        }

        foreach (var preset in Presets.OrderByDescending(p => p.DisplayName.Length))
        {
            if (preset.Id == SelectedPreset.Id
                || !name.StartsWith(preset.DisplayName, StringComparison.Ordinal))
            {
                continue;
            }

            return SelectedPreset.DisplayName + name[preset.DisplayName.Length..];
        }

        return name;
    }

    private static IEnumerable<FrontedNode> AllNodes(FrontedBehavior behavior) =>
        behavior.Graph.Nodes
            .Concat(behavior.EnterGraph.Nodes)
            .Concat(behavior.StartGraph.Nodes)
            .Concat(behavior.LoopGraph.Nodes)
            .Concat(behavior.StopGraph.Nodes)
            .Concat(behavior.ExitGraph.Nodes);

    private static string? PropText(FrontedNode node, string key) =>
        node.Properties.TryGetValue(key, out var value) ? value.ToString() : null;

    private void ClearEditingState()
    {
        _editingOriginalName = null;
        _editingBehaviorId = null;
        IsEditingExisting = false;
        BehaviorName = string.Empty;
        SelectedBehavior = null;
    }

    /// <summary>新建一条动效（清空编辑区，避免覆盖上面选中的那条）。</summary>
    [RelayCommand]
    private void NewBehavior()
    {
        ClearEditingState();
        StatusMessage = "已切到新建模式：这次应用会新增一条动效。";
    }

    private void RefreshBehaviors()
    {
        Behaviors.Clear();
        if (_document is null || SelectedControl is null || SelectedControl.BehaviorGuid == Guid.Empty)
        {
            return;
        }

        var set = _document.FindSet(SelectedControl.BehaviorGuid);
        if (set is null)
        {
            return;
        }

        foreach (var behavior in set.Behaviors)
        {
            Behaviors.Add(new BehaviorItem
            {
                Behavior = behavior,
                Name = behavior.Name,
                KindText = behavior.Kind switch
                {
                    FrontedBehaviorKind.Transition => "转场",
                    FrontedBehaviorKind.Loop => "循环",
                    _ => "单次"
                },
                Summary = $"节点 {CountNodes(behavior)} 个"
            });
        }
    }

    private static int CountNodes(FrontedBehavior behavior) =>
        behavior.Graph.Nodes.Count + behavior.StartGraph.Nodes.Count + behavior.LoopGraph.Nodes.Count
        + behavior.StopGraph.Nodes.Count + behavior.ExitGraph.Nodes.Count + behavior.EnterGraph.Nodes.Count;

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (SelectedWindow is null || SelectedControl is null || SelectedEvent is null || SelectedPreset is null)
        {
            StatusMessage = "请先选好窗口、控件、触发时机和动效。";
            return;
        }

        // 宿主的转场请求只由「选人 / 换位」两类业务动作发起，其它事件根本不会驱动 Transition 图。
        if (SelectedPreset.Kind == FrontedBehaviorKind.Transition && !TransitionEvents.Contains(SelectedEvent.EventType))
        {
            StatusMessage =
                $"「{SelectedPreset.DisplayName}」是转场动效，只能配 {string.Join(" / ", TransitionEvents)}；" +
                $"当前选的 {SelectedEvent.EventType} 不会触发它。禁选场景请改用「闪一下」「抖一下」这类单次动效。";
            return;
        }

        IsBusy = true;
        try
        {
            var windowId = SelectedWindow.Id;
            var control = SelectedControl;

            // 1) 控件没有行为锚点时先补一个，否则宿主保存时会把行为集当成空集丢弃。
            var guidAssigned = false;
            if (control.BehaviorGuid == Guid.Empty)
            {
                var config = _windowConfig?.ControlLayout.Controls.GetValueOrDefault(control.Key);
                if (config is null)
                {
                    StatusMessage = "找不到该控件在布局里的配置，无法补发行为锚点。";
                    return;
                }

                _backupService.SaveFile(windowId, _layoutPath ?? string.Empty);
                var newGuid = FrontedBehaviorGuidHelper.NewGuid();
                config.BehaviorGuid = newGuid;
                await _layoutService.SaveWindowConfigAsync(windowId, _windowConfig!);
                control.BehaviorGuid = newGuid;
                guidAssigned = true;
                OnPropertyChanged(nameof(SelectedControlNeedsGuid));
            }

            // 2) 生成并写入行为。
            var document = _document ??= await _behaviorService.LoadDocumentAsync(windowId);
            document.WindowType ??= windowId;

            var trigger = BuildTrigger();
            var name = string.IsNullOrWhiteSpace(BehaviorName)
                ? $"{SelectedPreset.DisplayName}-{DateTime.Now:HHmmss}"
                : BehaviorName.Trim();

            name = NormalizePresetPrefix(name);

            var behavior = _graphBuilder.Build(
                SelectedPreset.Id,
                new MotionParameters
                {
                    DurationMs = DurationMs,
                    DistancePx = DistancePx,
                    FromScale = FromScale,
                    Easing = Easing,
                    Direction = Direction,
                    IncludeFade = IncludeFade
                },
                trigger,
                name,
                control.Target);

            var set = document.GetOrCreateSet(control.BehaviorGuid, control.DisplayName);
            set.DisplayName = string.IsNullOrWhiteSpace(set.DisplayName) ? control.DisplayName : set.DisplayName;

            // 覆盖一律按 BehaviorId 认人：名字会随预设前缀变，靠名字匹配会漏掉旧条目、变成两条叠加。
            if (IsEditingExisting && _editingBehaviorId is { } editId)
            {
                var target = set.Behaviors.FirstOrDefault(b => b.BehaviorId == editId);
                if (target is not null)
                {
                    set.Behaviors.Remove(target);
                    behavior.BehaviorId = editId;
                }
            }

            var replaced = set.Behaviors.FirstOrDefault(b => b.Name == name);
            if (replaced is not null)
            {
                set.Behaviors.Remove(replaced);
                behavior.BehaviorId = replaced.BehaviorId;
            }

            // 编辑时改了名字：把原名那条一起删掉，避免新旧两条并存。
            if (IsEditingExisting
                && !string.IsNullOrWhiteSpace(_editingOriginalName)
                && _editingOriginalName != name)
            {
                foreach (var stale in set.Behaviors.Where(b => b.Name == _editingOriginalName).ToArray())
                {
                    set.Behaviors.Remove(stale);
                }
            }

            set.Behaviors.Add(behavior);

            var backupPath = _backupService.Save(document);
            await _behaviorService.SaveDocumentAsync(document);

            Backups.Clear();
            foreach (var entry in _backupService.List(windowId))
            {
                Backups.Add(entry);
            }

            // 3) 回读校验：确认宿主的保存没有把它丢掉（行为锚点为空时会静默丢弃）。
            var persisted = await _behaviorService.LoadDocumentAsync(windowId);
            var savedSet = persisted.FindSet(control.BehaviorGuid);
            var saved = savedSet?.Behaviors.Any(b => b.Name == name) == true;
            _document = persisted;

            _windowService.MarkWindowLayoutDirty(windowId);

            // 已打开的前台窗口在 attach 时就快照了行为集，不会自动看到新写入的动效。
            // 重新加载布局会走 Detach → Attach，从而用新文档重新挂载（无需重启软件）。
            try
            {
                await _windowService.ReloadFrontedLayoutsAsync();
            }
            catch (Exception ex)
            {
                StatusMessage = $"动效已写入，但让前台窗口重新挂载时出错：{ex.Message}。关闭并重新打开该窗口即可生效。";
            }

            RefreshBehaviors();

            // 记下这次的权威参数，下次选中这条时按原样回填（而不是从图反推）。
            _paramsStore.Save(windowId, control.BehaviorGuid, name, new BehaviorParamsStore.Entry
            {
                PresetId = SelectedPreset.Id,
                DurationMs = DurationMs,
                DistancePx = DistancePx,
                FromScale = FromScale,
                Easing = Easing,
                Direction = Direction,
                IncludeFade = IncludeFade,
                EventType = SelectedEvent.EventType
            });

            // 改名后把旧名字那条参数快照清掉。
            if (!string.IsNullOrWhiteSpace(_editingOriginalName) && _editingOriginalName != name)
            {
                _paramsStore.Remove(windowId, control.BehaviorGuid, _editingOriginalName);
            }

            // 写完继续保持在「编辑这一条」的状态，方便反复调参。
            _editingOriginalName = name;
            _editingBehaviorId = behavior.BehaviorId;
            IsEditingExisting = true;
            var applied = Behaviors.FirstOrDefault(b => b.Name == name);
            if (applied is not null)
            {
                _suppressBehaviorLoad = true;
                SelectedBehavior = applied;
                _suppressBehaviorLoad = false;
            }

            if (saved)
            {
                StatusMessage =
                    $"已写入「{name}」（{SelectedPreset.DisplayName} / {SelectedEvent.EventType}）" +
                    (guidAssigned ? $"，并为控件补发了行为锚点 {control.BehaviorGuid}。" : "。") +
                    $"备份：{Path.GetFileName(backupPath)}";
            }
            else
            {
                StatusMessage = "保存后回读不到这条动效，说明宿主把该行为集丢弃了。请把这段文字发我，我继续排。";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"写入失败：{ex.GetType().Name} {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task PreviewAsync()
    {
        if (SelectedWindow is null || SelectedEvent is null || SelectedPreset is null)
        {
            return;
        }

        if (SelectedPreset.Kind == FrontedBehaviorKind.Transition)
        {
            StatusMessage = "转场类动效由 BP 业务动作驱动（点选角色 / 换位），发布测试事件不会触发。请到 BP 页面真实操作一次。";
            return;
        }

        IsBusy = true;
        try
        {
            var payload = new Dictionary<string, object?>();
            if (SelectedEvent.PayloadPaths.Contains("Event.Camp") && Camp != "任意")
            {
                payload["Camp"] = Camp == "求生者" ? "Sur" : "Hun";
            }

            var slotPath = SlotPath();
            if (slotPath is not null && Slot != "任意")
            {
                payload[slotPath.Replace("Event.", string.Empty)] = SlotChoices.ToList().IndexOf(Slot) - 1;
            }

            _eventBus.Publish(new FrontedBehaviorEvent
            {
                EventType = SelectedEvent.EventType,
                WindowType = SelectedWindow.Id,
                WindowId = SelectedWindow.Id,
                Payload = payload,
                Source = "MotionStudio",
                IsPreview = true
            });

            await Task.CompletedTask;
            StatusMessage = $"已向「{SelectedWindow.DisplayName}」发布预览事件 {SelectedEvent.EventType}。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"预览失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteBehaviorAsync()
    {
        // 注意：任何 async 命令的异常都会直接抛到 Dispatcher，导致整个宿主闪退，所以必须自己兜住。
        if (_document is null || SelectedBehavior is null || SelectedWindow is null || SelectedControl is null)
        {
            return;
        }

        var name = SelectedBehavior.Name;
        var windowId = SelectedWindow.Id;
        var behavior = SelectedBehavior.Behavior;
        IsBusy = true;
        try
        {
            var set = _document.FindSet(SelectedControl.BehaviorGuid);
            if (set is null || behavior is null)
            {
                StatusMessage = "这条动效找不到对应的行为集，可能已被删除。";
                return;
            }

            set.Behaviors.Remove(behavior);
            _backupService.Save(_document);
            await _behaviorService.SaveDocumentAsync(_document);
            _paramsStore.Remove(windowId, SelectedControl.BehaviorGuid, name);

            if (_editingOriginalName == name)
            {
                ClearEditingState();
            }

            _windowService.MarkWindowLayoutDirty(windowId);
            try
            {
                await _windowService.ReloadFrontedLayoutsAsync();
            }
            catch
            {
                // 窗口没开着时重新挂载会失败，属正常情况。
            }

            RefreshBehaviors();
            StatusMessage = $"已删除动效「{name}」。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"删除失败：{ex.GetType().Name} {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreBackupAsync()
    {
        if (SelectedBackup is null || SelectedWindow is null)
        {
            return;
        }

        var restored = _backupService.Load(SelectedBackup);
        if (restored is null)
        {
            StatusMessage = "备份文件读取失败。";
            return;
        }

        IsBusy = true;
        try
        {
            // 还原前再存一份当前状态，避免「还原错方向」。
            if (_document is not null)
            {
                _backupService.Save(_document);
            }

            await _behaviorService.SaveDocumentAsync(restored);
            _document = restored;
            _windowService.MarkWindowLayoutDirty(SelectedWindow.Id);
            RefreshBehaviors();
            StatusMessage = $"已还原到 {SelectedBackup.Time.LocalDateTime:MM-dd HH:mm:ss} 的版本。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"还原失败：{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>槽位过滤对应的 payload 路径：禁选是 Event.Index，选人是 Event.PlayerIndex。</summary>
    private string? SlotPath()
    {
        if (SelectedEvent is null)
        {
            return null;
        }

        if (SelectedEvent.PayloadPaths.Contains("Event.Index"))
        {
            return "Event.Index";
        }

        return SelectedEvent.PayloadPaths.Contains("Event.PlayerIndex") ? "Event.PlayerIndex" : null;
    }

    private TriggerDescriptor BuildTrigger()
    {
        var trigger = new TriggerDescriptor { EventType = SelectedEvent!.EventType };

        if (SelectedEvent.PayloadPaths.Contains("Event.Camp") && Camp != "任意")
        {
            trigger.Filters.Add(new TriggerFilter
            {
                Left = "Event.Camp",
                Operator = TriggerFilterOperator.Equals,
                Right = Camp == "求生者" ? "Sur" : "Hun",
                RightValueKind = TriggerFilterValueKind.Literal
            });
        }

        var slotPath = SlotPath();
        if (slotPath is not null && Slot != "任意")
        {
            trigger.Filters.Add(new TriggerFilter
            {
                Left = slotPath,
                Operator = TriggerFilterOperator.Equals,
                Right = (SlotChoices.ToList().IndexOf(Slot) - 1).ToString(),
                RightValueKind = TriggerFilterValueKind.Literal
            });
        }

        return trigger;
    }
}