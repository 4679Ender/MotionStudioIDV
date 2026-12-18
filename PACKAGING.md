# 动效工坊 Motion Studio —— 打包与发布指南

适用宿主：neo-bpsys-wpf 3.x（插件 API `3.0.0.0`）

---

## 1. 一行命令出包

```powershell
cd C:\Users\4679Ender\Doubao\chats\2026-12-18\new-chat\MotionStudio
dotnet publish .\neo-bpsys-wpf.MotionStudio.csproj -c Release -p:CreateZip=true
```

产物：`MotionStudio\build\neo-bpsys-wpf.MotionStudio.zip`

`-p:CreateZip=true` 是宿主 PluginSdk 提供的打包开关，它只做三件事：把 publish 目录里**除宿主依赖之外**的文件整理成包、校验根目录必须有 `manifest.yml`（缺失会报 `BPSDK0001`）、压缩成 zip。宿主自带的 `neo-bpsys-wpf.Core` / `WPF-UI` / `CommunityToolkit` 之类**故意不进包**——装到别人机器上时直接用宿主自带的版本，否则会出现同一类型在两个程序集里、DI 解析失败的经典问题。

当前包（v1.0.0.0）内容：

| 文件 | 作用 |
| --- | --- |
| `manifest.yml` | 插件身份证，安装器第一眼读它 |
| `neo-bpsys-wpf.MotionStudio.dll` | 插件本体 |
| `neo-bpsys-wpf.MotionStudio.pdb` | 调试符号，出问题看堆栈用（可删，但建议留） |
| `neo-bpsys-wpf.MotionStudio.deps.json` | 依赖描述，SDK 自动带 |
| `icon.png` | 市场卡片与插件列表图标 |

体积约 150 KB——如果你打出来的包有几 MB，说明依赖闭包没排除干净，检查是否误加了 `Private="true"` 的 ProjectReference。

---

## 2. 改版本号再打包

发布新版本时按顺序改两处，务必保持一致：

1. `manifest.yml` 的 `version`（四段式，如 `1.1.0.0`）
2. 宿主市场靠 `version` 判断「可更新」，`apiVersion` **不要动**（它表示你依赖的宿主 API 版本，现在是 `3.0.0.0`）

插件页会拿这两个值做兼容性检查：`apiVersion` 高于宿主 → 拒绝安装。

---

## 3. 发给别人用（三种方式，从轻到重）

**A. 直接发 zip（今天就能用）**

对方在软件里打开【插件】页 → 「从文件安装插件」→ 选 zip → 重启宿主。安装器会解析 manifest、做 API 兼容性检查，把内容放进 `%APPDATA%\neo-bpsys-wpf\Plugins\top.igal.bpsys.MotionStudio`；如果该 id 已存在旧版本，会先挪到 `Plugins\.new\{id}` 等下次启动替换。

**B. GitHub 仓库 + Releases（推荐，也是上市场的前置条件）**

- 建公开仓库（例如 `neo-bpsys-wpf.MotionStudio`），把 `MotionStudio` 目录内容推上去
- 打 tag（如 `v1.0.0.0`），在 Release 里附加 `neo-bpsys-wpf.MotionStudio.zip`
- Release 的下载直链就是市场索引用到的 `downloadURL`
- 仓库根放 `README.md`（截图 + 预设清单 + 兼容性说明）和 `LICENSE`

**C. 上架官方插件市场**

市场索引是 `PLFJY/neo-bpsys.PluginMarket` 仓库里的 `PluginIndex.json`，结构是「插件 id → 条目」。仓库里已给你写好 `market-entry.json`，把 `<你的GitHub用户名>` 替换掉即可：

```json
{
  "top.igal.bpsys.MotionStudio": {
    "id": "top.igal.bpsys.MotionStudio",
    "name": "动效工坊 Motion Studio",
    "description": "用预设和滑杆代替节点图……",
    "version": "1.0.0.0",
    "apiVersion": "3.0.0.0",
    "author": "IGAL",
    "icon": "https://raw.githubusercontent.com/<用户名>/<仓库>/main/icon.png",
    "readme": "https://raw.githubusercontent.com/<用户名>/<仓库>/main/README.md",
    "url": "https://github.com/<用户名>/<仓库>",
    "downloadURL": "https://github.com/<用户名>/<仓库>/releases/download/v1.0.0.0/neo-bpsys-wpf.MotionStudio.zip",
    "sha256": "2b1296334dfcd12904b504eb6a220ceeacdffd7ee87f77bb2fdb53d5fe567ee9"
  }
}
```

要点：

- `icon` / `readme` 用 **raw 直链**，不要用 GitHub 的 blob 页面链接
- `sha256` 是 zip 的哈希，宿主下载后会校验；换了包就必须重算：`(Get-FileHash .\build\neo-bpsys-wpf.MotionStudio.zip -Algorithm SHA256).Hash.ToLower()`
- 提交方式：Fork 该索引仓库 → 在 `PluginIndex.json` 里加入你的条目（保持缩进与字段顺序一致）→ 提 PR；或者把条目和 zip 一起发给作者 PLFJY
- 联系作者：GitHub Issue / PR（`PLFJY/neo-bpsys-wpf`）、QQ 交流群 <https://qm.qq.com/q/uqoK5tMtJQ>、Discord、官网 <https://bpsys.plfjy.top/>

---

## 4. 发布前必须处理的三件事

**许可证。** 宿主是 GPL-3.0。你的插件通过 ProjectReference 引用宿主 PluginSdk 与 Core 类型，属于与 GPL 程序结合的衍生作品，分发时必须同样以 GPL-3.0 提供源码。仓库已放入宿主同款 `LICENSE` 文件，仓库里也要把源码一起公开——**只发 zip 不发源码，是不合规的**。

**国际化。** 宿主有中/英/日三套资源（`Locales\.resx`），你的界面目前是中文硬编码。中文用户占绝大多数，可以先上；要覆盖海外用户，再把文案抽到 `.resx`。

**README 正文。** 市场卡片的详情就是 `readme` 指向的 Markdown。至少写清：这是什么、解决什么痛点（预设+滑杆 vs 节点图）、19 个预设清单与参数含义、哪些事件能驱动动效（禁选只能 OneShot/Loop，转场只有 Pick/Swap）、卸载与回滚方式（`behavior-params.json` 与备份目录）。

---

## 5. 更新与回滚

- 用户侧更新：市场检测到更高 `version` → 下载新 zip → 旧目录挪到 `Plugins\.new\{id}` → 重启生效
- 动效数据回滚：`%APPDATA%\neo-bpsys-wpf\PluginConfigs\top.igal.bpsys.MotionStudio\Backups\<窗口>\*.json` 保留最近 40 份，直接复制回去即可
- 插件整体卸载：删掉 `Plugins\top.igal.bpsys.MotionStudio` 目录，重启；已写入布局包的动效会保留（它们是宿主数据，不是插件数据），需要的话先在插件里删干净