# Level 12 Filter

Muse Dash mod that adds a working **Lv.12** filter to song select.

[![Euterpe](https://img.shields.io/badge/Euterpe-available-ff4fb8)](https://euterpe-org.com/)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3-informational)](https://melonwiki.xyz/)

[English summary / Euterpe Hub submission text](EUTERPE_SUBMISSION.md) · [Changelog / E2E results](CHANGELOG.md)

> 给喵斯快跑（Muse Dash，Euterpe 环境）的选歌界面加一个独立的 **Lv.12 筛选**。

原版难度选择器只有 1–11，强行写入 12 会被游戏立刻弹回 11。这个模组不去改那个滚动条，而是在选歌界面左上角加一个 **Lv.12** 按钮（默认快捷键 `Insert`），按一下筛成 Lv.12 的曲子，再按一下恢复。筛选中会保留当前选中曲目、重建前选中曲目和 Euterpe 跳转目标（避免目标被挤掉），并保留原版随机占位卡（避免“只剩一首时原版轮盘被当成空列表隐藏”）；当前选中/重建前选中/跳转目标会在后续重建中按需清理。关闭筛选时会重新执行当前原版列表入口，恢复原有标签、搜索和列表视图。原版 1–11 筛选照常工作，两个模式互不影响。

| | |
|---|---|
| 默认快捷键 | `Insert`（任意 Unity KeyCode 都行，填 `None` 关闭） |
| 配置文件 | `UserData/Level12Filter/Level12Filter.cfg` |
| 加载器 | MelonLoader 0.7.3（Il2Cpp） |
| 模组依赖 | 无 |
| 判定依据 | 谱面等级 12 / Euterpe 定数 12.x / Euterpe 预测定数按显示精度舍入后为 12.x / 隐藏定数 12.x |

## 安装

Euterpe 桌面端：在模组页点下载即可。平台按单 DLL 形式下载并把 `Level12Filter.dll` 放进 `<Muse Dash>/Mods/` 根目录，**不需要 `manifest.json`**。

手动安装：把 `Level12Filter.dll` 直接放进

```text
<Muse Dash>/Mods/
```

这是 MelonLoader 0.7.3 实测可用的布局：散装 DLL 放在 `Mods/` 根目录会被自动加载；**不要放进 `Mods/Level12Filter/` 这类自建子目录**。MelonLoader 对子目录有额外的 manifest 要求（`Loader.cfg` 里的 `disable_subfolder_manifest`，对应 `--melonloader.nosfmanifest`），单 DLL 子目录不会被扫描到。本模组按单 DLL 发布，因此按上面的根目录方式安装即可。

启动游戏，日志里应该出现：

```text
hooks installed: 6/6 stage-list builders
jump hook installed: PnlStage.SelectAllTagAndJumpToAssginIndex
Euterpe jump log capture installed via MelonLoader log callbacks
injected Lv.12 bucket: songs=<你本地匹配的数量>
```

`hooks installed: 6/6` 表示六个选歌列表入口都已挂上（`RefreshStageMusicInfoByDiffAndCondition`、`RefreshStageMusicInfoByDiff`、`RefreshStageMusicInfoBySearch`，以及 `RefreshStageDisplayMusics` 的三个重载）；`jump hook installed` 表示游戏原生跳转入口已挂上；`Euterpe jump log capture installed` 表示 Euterpe 的跳转目标捕获已启用；`songs=` 后面的数字是本机当前匹配到的曲目数，会随本地曲库和 Euterpe 谱面变化。

> 仓库的 `dist/Level12Filter/manifest.json` 仅为可选的子目录安装保留；标准安装和 Euterpe 单 DLL 安装使用不到它。发行 zip 只包含 DLL。

## 用法

进入选歌界面后：

- 按快捷键（默认 `Insert`，按钮上会显示当前键位），或点画面左上角的 **Lv.12** 按钮：列表切到 Lv.12 筛选。
- 再按一次快捷键 / 再点一次按钮：恢复原版难度筛选。
- 打完一首歌回到选歌界面时，Lv.12 筛选仍保持开启；关闭游戏进程后会恢复关闭状态。

Lv.12 筛选与其他原版筛选是叠加关系：歌曲标签、搜索，以及“辅助筛选”的未通关 / 未 Full Combo / 未取得 S 评级等条件仍然生效。例如“辅助筛选”选中“未通关”时，已经通关的 12 级曲目不会出现在列表里（此时请把辅助筛选切到“全部”）。

筛选列表会保留原版随机占位卡（`?`）；当前选中曲目、重建前选中曲目和 Euterpe 跳转目标也可能临时出现在列表里。如果当前标签/搜索条件下没有可显示的 12 级曲目，原版游戏可能隐藏选曲轮盘；此时左上角 **Lv.12** 按钮和快捷键仍然可用，画面上会显示一条提示，告诉你如何关闭筛选。关闭筛选时会重新执行当前原版列表入口，恢复原有标签、搜索和列表视图。

使用 Euterpe 的跳转功能打开不在 Lv.12 范围内的曲目时，模组会从 Euterpe 的跳转日志里识别目标 UID，把目标临时加进当前列表，并直接调用游戏选曲入口选中、滚动到该目标；跳转完成后 Lv.12 状态仍保持开启，不需要先手动关闭筛选。Euterpe 自己会在模组得知目标前先检查一次并判定失败，所以界面上可能看到一次它的“无法打开”提示；随后目标仍会被补入并打开，不需要再点第二次。

## 改快捷键

配置文件：

```text
UserData/Level12Filter/Level12Filter.cfg
```

内容示例：

```ini
# ToggleKey: any Unity KeyCode name
ToggleKey = F2
```

可以填 `Insert`、`F2`、`F3`、`F5`、`F10`、`Home`、`End`、`PageUp` 等任意 Unity KeyCode 名称；填 `None` 关闭快捷键（左上角按钮仍然可用）。

保存后约半秒内自动生效，**不需要重启游戏**。（安装或更新本模组后的第一次加载仍需重启一次。）

默认键是从 `F4` 改成 `Insert` 的，避免和其他模组 / 快捷键冲突。

## 纳入条件

满足以下任意一条，就纳入 Lv.12 筛选：

1. 谱面自身等级为 12；
2. Euterpe 显示的定数（谱师定数 / 官方定数表）在 12.0–12.9；
3. Euterpe 预测定数按 Euterpe 的显示精度（一位小数、四舍六入五成双）舍入后在 12.0–12.9；
4. 隐藏难度的 `hide_rating_override` 在 12.0–12.9。

萌新、高手、大触、隐藏四个难度槽位（`map1`–`map4`）都会参与判断，任意一个槽位满足上面条件，就会把该曲目纳入；自制谱中额外的难度槽位也会被扫描。

> 舍入说明：`predicted_rating` 可能带两位小数，而 Euterpe 界面按一位小数显示。模组先按一位小数舍入 `predicted_rating`，再判断是否为 12.x，避免“显示为 12.0、原始值 11.97”这类边界谱面被漏掉；本次测试环境下因此新增了堕楽の園（11.97）、Ad astra per aspera（11.98）、野哈飞舞（11.99）三首。定数和隐藏定数同样按 12.0–12.9 判断，不把 13.0 当作 12 级。

运行中下载新谱或 Euterpe 热重载已有谱面后不需要重启游戏：模组每秒检查一次 `manifest.epk` 的大小和修改时间，变化时自动重读并重建 Lv.12 列表；切换一次筛选也会立即强刷。

数据全部来自本地已存在的 Euterpe 数据，**只读、不写回**：

- 官方定数：按“最后修改时间最新”的规则，从下面四份存在的表里选一份读取：
  - `UserData/Euterpe/cache/roboko-table.json`
  - `UserData/Euterpe/roboko-table.json`
  - `UserData/Euterpe/cache/vanilla-table.json`
  - `UserData/Euterpe/vanilla-table.json`
- 自制谱：`Euterpe_Charts/Online/**/manifest.epk` 和 `Euterpe_Charts/Offline/**/manifest.epk` 里的 `rating`、`predicted_rating`，以及歌曲级的隐藏定数 `hide_rating_override`。

本次测试环境（2026-12-24）里，官方 762 个条目和 342 个 Euterpe 自制谱条目合计匹配 **81 首**（官方 15 / Euterpe 自制谱 66）；数量取决于你本地装了哪些谱，所以数字会和别人不一样。

## 本模组做了什么文件操作

这一节是给审核员看的。本模组不联网、不下载、不执行外部程序，也不读写游戏存档。

### 读取

| 路径 | 用途 | 方式 |
|---|---|---|
| `Euterpe_Charts/Online/**/manifest.epk` | 自制谱的 `rating`、`predicted_rating`、`hide_rating_override` | `File.ReadAllBytes`，只读 |
| `Euterpe_Charts/Offline/**/manifest.epk` | 离线自制谱的同上字段 | `File.ReadAllBytes`，只读 |
| `UserData/Euterpe/cache/roboko-table.json` | 官方定数表（Euterpe 当前缓存） | `File.ReadAllText`，只读 |
| `UserData/Euterpe/roboko-table.json` | 旧版 Euterpe 官方定数表兼容 | `File.ReadAllText`，只读 |
| `UserData/Euterpe/cache/vanilla-table.json` | 官方定数表兼容 | `File.ReadAllText`，只读 |
| `UserData/Euterpe/vanilla-table.json` | 官方定数表兼容 | `File.ReadAllText`，只读 |
| `UserData/Level12Filter/Level12Filter.cfg` | 本模组自己的快捷键配置 | 首次运行创建；之后读取并热重载 |

官方定数表有多份时，只读取 `LastWriteTimeUtc` 最新的一份，不会合并，也不会修改它们。

运行期间，模组会每秒检查上述 `manifest.epk` 与定数表的文件大小/修改时间（只读）；只有变化时才重新读取内容，用于发现新下载的谱面。

### 写入

- 仅在本模组自己的 `UserData/Level12Filter/Level12Filter.cfg` **不存在时**，创建一份带默认值 `ToggleKey = Insert` 的配置。
- 之后这个文件只被读取，不会被本模组覆盖；你手动改键后，文件内容由你保留。
- 不会写入 `Euterpe_Charts/`、`UserData/Euterpe/`、游戏存档、成绩文件，也不会修改游戏本体文件（`MuseDash.exe`、`GameAssembly.dll`、MelonLoader 等）。`UserData/Level12Filter/Level12Filter.cfg` 是唯一由本模组自行创建的文件。
- 日志通过 MelonLoader 的常规日志通道输出，由加载器写入 `MelonLoader/Logs/` 下的本次运行日志文件；这不是本模组直接写文件。Euterpe 的跳转目标捕获只订阅 MelonLoader 的日志回调事件，不读取日志文件。

### 运行时内存操作

- 启动时以及运行中检测到文件变化时，读取上述 Euterpe 数据到内存；Euterpe 数据更新后不会改写磁盘上的任何文件。
- 在游戏内存中向 `DBMusicTag.m_AllDiffInfo` 添加一个合成的 Lv.12 难度桶（不删除原有数据）。Euterpe 同步谱面时可能清空这个合成桶，模组会从自己的 UID 列表重新生成。
- 通过 Harmony 挂在 6 个选歌列表重建方法上：`RefreshStageMusicInfoByDiffAndCondition`、`RefreshStageMusicInfoByDiff`、`RefreshStageMusicInfoBySearch`、`RefreshStageDisplayMusics(int)`、`RefreshStageDisplayMusics(List<string>, bool)`、`RefreshStageDisplayMusics(List<string>, int, bool)`。每个入口都会记录最近一次调用的类型和参数（显式 UID 列表会复制保存）；开启/关闭筛选、刷新定数和补入跳转目标时，重放同一个原版入口，因此原来的标签、分类、搜索不会被替换成“全部”，关闭筛选时也会恢复原来的搜索结果。
- 通过 Harmony 挂在 `PnlStage.SelectAllTagAndJumpToAssginIndex(string uid)` 上，用于捕获游戏原生的按 UID 跳转目标。
- 订阅 MelonLoader 的公开日志回调（`MsgDrawingCallbackHandler` / `WarningCallbackHandler` / `ErrorCallbackHandler`），只解析 `Euterpe` 日志中包含 `Adapter/Charts/Jump` 的文本，从中提取目标 UID；不修改 Euterpe 的内部状态、文件或配置。单人和联机房间的跳转都走同一组日志回调。
- 捕获到跳转目标后，把目标临时加入列表，通过 `PnlStage.ChangeMusic(index)` 选中并用 `FancyScrollView.ScrollToDataIndex(index, 0f, false)` 滚动到对应位置，使 Euterpe 第一次跳转被拒绝后目标仍能打开。
- 只有当你开启 Lv.12 筛选时，才在列表重建期间临时把难度范围放宽到游戏内部的完整范围；原方法返回后立即恢复原值，然后把 `m_StageShowMusicUids` 过滤为符合 Lv.12 条件的曲目。过滤会去重，保留原版随机/空占位卡、当前选中曲目、重建前选中曲目和跳转目标。
- 原版轮盘需要保留随机占位卡：如果原生列表里已有 `?`，模组不会删除它；如果过滤后只剩一首真实曲目且原生列表没有占位卡，模组会把已知的 `?` 随机卡补回去，避免原版把单曲结果判为空列表。这里只在可以确认 `?` 存在于本地曲库数据时才补。
- 不会自动切换到第一首合规曲目：当前选中的歌曲（即使不在 Lv.12 范围内）会保留在列表里，避免把 Euterpe 的跳转目标抢走。切到其他曲目后它才会被筛掉。
- Lv.12 按钮和快捷键只要原版选歌界面处于可交互状态就可用，不依赖选曲轮盘是否显示；如果筛选结果为空、原版隐藏了轮盘，按钮和快捷键仍能关闭筛选，画面上会显示一条说明提示。
- 如果游戏或 Euterpe 通过 `PnlStage.SelectAllTagAndJumpToAssginIndex` 请求跳转到某个 UID，该目标也会临时加入列表。
- 打完歌后 Lv.12 状态保持在内存中，不会自动关闭；只有再次按快捷键/点按钮才会关闭（或退出游戏进程）。
- 不会修改判定、输入、音频、分数、排行、上传内容、谱面文件、Euterpe 缓存或存档。

### 明确不做的事

- 不发起 HTTP/WebSocket 请求，不下载谱面、模组、字体或更新。
- 不读取、不写入、不上传 `UserData/Euterpe/scores.json`、Euterpe 的存档版本文件或其他游戏存档数据。
- 不修改 Euterpe 的任何文件，也不修改游戏本体文件；本模组只额外创建自己的配置文件 `UserData/Level12Filter/Level12Filter.cfg`，并按上面的清单读取 Euterpe 数据文件。
- 不添加独立进程、服务、计划任务或开机启动项。
- 不使用除 MelonLoader / Harmony 之外的注入或 hook 机制。

## Euterpe 兼容性与测试记录

测试环境：Windows，Muse Dash 6.9.0，MelonLoader 0.7.3，Euterpe Mod 1.1.4；本机曲库为 762 个官方条目 + 342 个 Euterpe 自制谱条目。

| 场景 | 结果 |
|---|---|
| 启动与挂载 | 最终版 0.4.0 日志为 `hooks installed: 6/6`、原生跳转 hook 与 Euterpe 日志回调均已安装；识别 1105 个条目不报错。 |
| 定数识别 | 匹配 81 首（官方 15 / 自制 66）。按一位小数舍入 `predicted_rating` 后新增 3 首边界谱：堕楽の園（11.97）、Ad astra per aspera（11.98）、野哈飞舞（11.99）。 |
| 列表状态恢复 | 原生标签/难度视图 1163 首 → 开启 Lv.12 83 首 → 关闭后恢复 1163 首；搜索 `Our Wrenally` 原生 2 首（自制谱 + 随机卡）→ 开启 2 首 → 关闭 2 首。 |
| 单条/空结果 | 仅一条真实结果时保留原版随机卡，轮盘保持显示；空结果（只有随机卡）时 Lv.12 按钮/快捷键仍能把模式关掉。界面另外加了关闭提示。 |
| Euterpe 联机房间跳转 | 在 Euterpe 联机房间连续第 15–19 轮的会话中，Lv.12 开启时把 `uid=2233-5810`（WAVE PUNCH，11.5/11.7）、`2233-2485`（KINGWORLD，11.6）、`2233-2463`（Scramble TANO*C，11.8）、`2233-5981`（11.7）从 Euterpe 的 `Adapter/Charts/Jump` 日志捕获并选中；这些都不是 12 级目标。模式保持开启，后续联机轮次正常进行。 |
| 跨分类/曲包目标 | 例：当前选中 `29-5`、目标 `2233-2463` 在自定义分类中；目标被加入并选中，后续列表重建仍以该目标为选中项，没有被改回第一首。 |
| 热更新 | 运行中 Euterpe 自制谱条目数从 341 → 342 → 343，匹配/列表随文件变化重建；0.4.0 在轮盘因空/单条结果隐藏时也会继续轮询文件变化，避免下载后必须手动刷新。 |
| 舍入核对 | Euterpe 的 `decimals` 设置在选歌和准备界面默认开启；Euterpe 的评分显示为一位小数，模组对 `predicted_rating` 采用相同的一位小数舍入再判定。 |

上表的联机房间和运行中更新记录来自审查候选版本（0.3.6）的实际游戏日志；后续 0.4.0 保留同一套跳转捕获/文件轮询代码，并在启动、挂载、81 首识别和列表恢复场景重新实测。上面所有数据均来自本机，换成别人的曲库后数字会变。

## 已知限制

- 游戏原版的难度选择器只有 1–11，强行写入 12 会被立即弹回 11。本模组不改这个滚动条，用独立的快捷键 / 左上角按钮做筛选。
- 原版难度筛选面板里的歌曲预览仍按 1–11 的逻辑显示；面板开着时按快捷键，需要关掉面板（或点 OK）才能看到主列表的 12 级结果。
- 原版 1–11 筛选不受影响；但原版的其他筛选（标签、搜索、辅助筛选）仍会叠加在 Lv.12 筛选上。Lv.12 模式开启时，顶部原版难度条会保留你原来选择的值（例如仍显示 `Lv.8~10`），但筛选实际会先取完整难度范围再过滤；这是独立筛选按钮的设计，不是替原版难度条写入 12。
- 为了兼容 Euterpe 跳转和单条结果轮盘，筛选列表会保留原版随机占位卡（`?`），并可能短暂出现当前选中 / 重建前选中 / 跳转目标的非 Lv.12 曲目；一旦切到别的曲目就会消失。随机卡本身不是 12 级曲目，也不会被计入 81 首匹配数。
- 如果当前标签/搜索条件下没有 12 级曲目，原版游戏仍可能隐藏选曲轮盘；此时会显示关闭提示，左上角按钮和快捷键仍然可用，但不会凭空生成可玩的 12 级曲目。
- Euterpe 的第一次跳转检查早于模组获知目标的时间，因此这次检查仍会失败，Euterpe 日志会留下一条 `jump refused`，界面上也可能闪一次它的提示；随后模组会直接选中目标。要连这次失败也避免，需要更早接入 Euterpe 的 UI/跳转请求，目前尚未实现。
- 需要 MelonLoader 0.7.3 及 Euterpe 环境。
- Harmony 挂在 6 个选歌列表重建方法（`RefreshStageMusicInfoByDiffAndCondition`、`RefreshStageMusicInfoByDiff`、`RefreshStageMusicInfoBySearch`、`RefreshStageDisplayMusics` 的 3 个重载）和 `PnlStage.SelectAllTagAndJumpToAssginIndex` 上，与同样改写选歌列表的排序 / 筛选类模组可能存在冲突，未逐一测试。
- Euterpe 跳转目标的捕获依赖 MelonLoader 的日志回调事件以及 Euterpe 日志中的 `Adapter/Charts/Jump`、`uid=` 文本；Euterpe 若改动该日志文本，跳转目标捕获可能失效，但筛选本身不受影响。
- 捕获到目标后直接调用 `PnlStage.ChangeMusic` / `FancyScrollView.ScrollToDataIndex` 选中它；如果 Euterpe 自己又晚一步尝试跳转，它仍会检查当前列表，目标已在列表中，通常会正常完成。

## 从源码构建

```powershell
dotnet build .\src\Level12Filter.Mod\Level12Filter.Mod.csproj -c Release `
  -p:MuseDashPath="<你的 Muse Dash 安装目录>"
```

产物输出到 `dist/Level12Filter/`。

## License

MIT，见 [LICENSE](LICENSE)。
