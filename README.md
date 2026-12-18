# 动效工坊 · Motion Studio

[neo-bpsys-wpf](https://github.com/PLFJY/neo-bpsys-wpf) 的前台动效插件。用「选对象 → 选时机 → 选效果 → 拉几根滑杆」代替节点图，为 BP 前台窗口控件生成视觉动画。

生成的产物就是宿主原生的 `FrontedNodeGraph`，写进活动布局包的 `*.behaviors.json`，因此与内置 Designer 完全互通：新手在这里一键成型，进阶用户在 Designer 里打开同一份行为继续手调，不存在两套格式、也不会有第二个动画运行时。

- 插件 ID：`top.igal.bpsys.MotionStudio`
- 兼容宿主：neo-bpsys-wpf 3.x（插件 API `3.0.0.0`）
- 许可证：GPL-3.0（与宿主一致）

## 为什么做这个插件

宿主内置的 Designer 是完整的节点图编辑器，能力强，但门槛在「你得先理解运行时模型」：什么是行为集、什么叫 OneShot / Loop / Transition、为什么这个属性不能动画……对只想给「禁选头像来一下滑入」的赛事组来说，学习成本远大于收益。

Motion Studio 把这些收敛成 19 个预设：选控件、选事件、选预设、拉滑杆，写入后立即生效。所有参数（时长、位移、缩放、缓动、方向、是否叠加淡入）都在同一屏。

## 安装

**方式一（推荐）**：在宿主里打开【插件】页 → 插件市场 → 搜索「动效工坊」→ 安装 → 重启宿主。

**方式二**：下载 Release 里的 `neo-bpsys-wpf.MotionStudio.zip`，在【插件】页点「从文件安装插件」选它 → 重启宿主。

安装位置：`%APPDATA%\neo-bpsys-wpf\Plugins\top.igal.bpsys.MotionStudio`。

## 快速上手

1. 左侧选窗口（BP 窗口、地图窗口等）和控件（如「当前禁选监管者 1」）
2. 中间选触发时机（控件名含 Ban/Pick 时，插件会把对应事件置顶推荐）
3. 选一个预设，拉滑杆调时长/位移/缓动/方向
4. 点「写入并应用」，动效立刻生效，不用重启

> 转场类动效不能靠事件总线预览，要去真实的 BP 流程里看（点选角色、禁选角色）。

## 预设

| 类别 | 预设 |
| --- | --- |
| 入场（转场） | 淡入、滑入（四向）、弹入、卷帘出现（四向）、旋转进入 |
| 退场（转场） | 淡出、卷帘收起（四向）、缩小消失 |
| 单次（OneShot） | 淡入、滑入、弹一下、旋一下、卷帘出现/收起、闪两下、抖一下 |
| 循环（Loop） | 呼吸、心跳 |

参数：时长（ms）、位移（px）、起始/终点缩放、缓动（`Linear / SineInOut / CubicOut / CubicIn / CubicInOut / BackOut`）、方向、是否叠加淡入。

**卷帘**用的是 `ClipInsetLeft/Top/Right/Bottom`（支持百分比）：从某侧裁掉 100% 等于只剩一条边，裁切量收到 0 即从该方向展开。

## 关于覆盖与回滚

- 编辑已有动效按 `BehaviorId`（稳定 Guid）覆盖，不会叠加出新的一条
- 参数快照单独存在 `%APPDATA%\neo-bpsys-wpf\PluginConfigs\top.igal.bpsys.MotionStudio\behavior-params.json`，因为「400ms 闪一下」在图上会被拆成两段 200ms，从图反推必然失真
- 每次写入前自动快照到同目录 `Backups\<窗口>\`，保留最近 40 份，页面内可一键还原

## 已知限制

- **只编视觉属性**：透明度、可见性、位移、裁剪内边距、缩放、旋转、高斯模糊、颜色、宽高、字号、描边。业务逻辑不在范围内。
- **转场只能由 `Selection.CharacterPick` / `Selection.CharacterSwap` 驱动**，禁选（`Selection.CharacterBanned`）只能做单次或循环——这是宿主行为，不是插件限制。
- **循环预设只写开始触发**，需要停止时去 Designer 补 `StopTriggers`。
- **插件不能热加载**，插件自身升级后需重启宿主（改完动效不用）。

## 从源码构建

需要 .NET 10 SDK，以及宿主源码（插件引用 `neo-bpsys-wpf.Core` 与 `neo-bpsys-wpf.PluginSdk`）：

```powershell
git clone https://github.com/PLFJY/neo-bpsys-wpf.git ..\refs\neo-bpsys-wpf

dotnet publish .\neo-bpsys-wpf.MotionStudio.csproj -c Release -p:CreateZip=true
# 产物：build\neo-bpsys-wpf.MotionStudio.zip
```

宿主源码不在默认位置时，用 `-p:BpsysRepoDir=D:\path\to\neo-bpsys-wpf\` 覆盖。

本地调试部署（直接写进用户插件目录并可选重启）：

```powershell
pwsh -File .\deploy.ps1
pwsh -File .\deploy-and-restart.ps1
```

**不要**部署到 `C:\Program Files\neo-bpsys-wpf\Plugins`，那里会被自动更新器整包覆盖。

## 结构

```
manifest.yml                       插件清单（apiVersion 3.0.0.0）
Plugin.cs                          DI 注册：页面 + 预设编译器 + 备份 + 参数快照
Models/PresetModels.cs             UI 数据模型
Services/MotionGraphBuilder.cs     预设 → FrontedNodeGraph 编译器（核心）
Services/BehaviorParamsStore.cs    参数快照（覆盖与回填的权威来源）
Services/BehaviorBackupService.cs  行为文档快照 / 还原
ViewModels/MotionStudioPageViewModel.cs
Views/MotionStudioPage.xaml        三栏：窗口控件 / 时机预设参数 / 已有动效与备份
tools/GraphPreview/                无 UI 自检：校验每个预设的图结构闭合
```

## 自检

```powershell
cd tools\GraphPreview
dotnet run        # 校验全部 19 个预设的图结构
dotnet run -- save-repro   # 在临时副本上跑完整写入链路，不碰真实数据
```

## 许可证

[GPL-3.0](LICENSE)。本插件通过引用宿主 PluginSdk 与 Core 类型与其结合，分发时同样以 GPL-3.0 提供源码。