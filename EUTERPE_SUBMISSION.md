# Euterpe Hub submission sheet — Level 12 Filter 0.4.0

Copy the relevant section into the corresponding Euterpe Hub field. Do not paste the Chinese text into an English field.

## Fields to set

| Field | Value |
|---|---|
| Name | Level 12 Filter |
| Version | 0.4.0 |
| Author | miaonei |
| DLL file | Level12Filter.dll |
| Target game version | 6.9.0 |
| MelonLoader version | 0.7.3 |
| Library dependencies | none (clear the old dependency entry; MelonLoader is the loader, not a library dependency) |
| Config file path | `UserData/Level12Filter/Level12Filter.cfg` |
| Source repository | https://github.com/tokidosayamiao/MuseDash-Level12Filter |
| Incompatibilities | none confirmed; the Harmony patch scope and the known jump-notice limitation are described below |

## English mod description

Adds a standalone Lv.12 filter to Muse Dash song select. A chart qualifies when any difficulty slot is native level 12, has an Euterpe displayed rating of 12.x, has an Euterpe predicted rating that rounds to 12.x at Euterpe's one-decimal display precision, or has a hidden rating override of 12.x.

Toggle with Insert (configurable) or the top-left button; the filter stays on until manually turned off. It works with native tags, search and assisted filters. While filtering, it preserves the current and previously selected chart and any Euterpe jump target, replays the active native view builder so turning the filter off restores the tag and search results, keeps the game's Random card so a single result does not make the wheel disappear, and stays reachable if the wheel is hidden. New or hot-reloaded custom charts are picked up while the game runs. Config: `UserData/Level12Filter/Level12Filter.cfg`. Requires MelonLoader 0.7.3; there are no library dependencies.

Euterpe compatibility: the mod captures Euterpe jump targets from MelonLoader log callbacks, adds targets outside Lv.12 to the current view, and selects them through the game's own selection API. Single-player and multiplayer room jumps use this path. Known limitation: Euterpe performs its first jump validation before the mod receives the target, so Euterpe may log one refusal and briefly show its notice; the mod then selects the target itself. This fallback depends on Euterpe's current `Adapter/Charts/Jump` / `uid=` log text. The mod reads only local Euterpe metadata, does not modify Euterpe files, and does not read or write game saves.

Short description: Lv.12 filter for Muse Dash with native tag/search compatibility, live chart refresh, and Euterpe jump support.

## English update log

0.4.0 (review update)

- Euterpe compatibility: jump targets are captured from MelonLoader's public log callbacks, added to the current view, and selected with the game's own selection API. The native game jump hook remains installed. Current/previously selected charts and jump targets are retained, so targets are not reset to the first entry.
- View restoration: the mod records the active native list builder and arguments and replays it when toggling, refreshing metadata, or adding a target. Turning Lv.12 off restores categories/search results.
- Single-result and empty views: the Random placeholder is preserved; a single real result gets the placeholder back when needed. The button and hotkey depend on the stage being interactive, not on wheel visibility, and a hint explains how to turn the filter off when the wheel is hidden.
- Hot reload: new or modified manifests are detected while running; polling continues while the wheel is hidden by an empty Lv.12 view.
- Predicted ratings are compared after one-decimal half-even rounding, matching Euterpe's displayed precision.
- Release metadata: MelonLoader 0.7.3, no library dependencies, config path `UserData/Level12Filter/Level12Filter.cfg`, English text in English fields.

End-to-end checks (Windows, Muse Dash 6.9.0, MelonLoader 0.7.3, Euterpe Mod 1.1.4, 762 official + 342 custom entries):

- Startup: 6/6 stage-list hooks; no exceptions; 81 charts qualified (15 official / 66 custom). Rounding adds three boundary charts with predicted values 11.97, 11.98 and 11.99.
- Native tag view: 1163 entries -> Lv.12 on 83 -> off 1163. Search result: 2 entries including the Random card -> Lv.12 on 2 -> off 2.
- One-entry result: the Random card is retained and the wheel stays visible. Empty result: the mode can still be turned off with the button or hotkey.
- Live Euterpe multiplayer room session (rounds 15-19, Lv.12 on): targets `2233-5810` (11.5/11.7), `2233-2485` (11.6), `2233-2463` (11.8) and `2233-5981` (11.7) were captured from Euterpe's `Adapter/Charts/Jump` log and selected; none is Lv.12. Rounds continued.
- Cross-category target: current selection `29-5`, target `2233-2463` selected and retained after later list rebuilds.
- Live chart additions: custom chart count changed 341 -> 342 -> 343 and the list rebuilt.
- Known limitation: Euterpe's first jump validation still produces a refusal notice before the mod receives the target; the target is then selected without a second click. Euterpe log-format changes can affect the fallback.
- The multiplayer, cross-category and live-update measurements were taken with the review-candidate build (0.3.6) that has the same jump-capture/refresh code; 0.4.0 was re-checked for startup, 6/6 hooks, 81-chart qualification and list restoration.

## Chinese mod description

给 Muse Dash 选歌界面加一个独立的 Lv.12 筛选：任一难度槽位为原生 12 级，或 Euterpe 显示定数为 12.x，或预测定数按一位小数显示精度舍入后为 12.x，或隐藏定数为 12.x，均会纳入。默认 `Insert` 或左上角按钮开关，模式手动关闭。支持原版标签、搜索和辅助筛选；关闭时恢复原来的标签/搜索视图；保留原版随机占位卡，避免单条结果导致轮盘隐藏；轮盘被隐藏时按钮和快捷键仍然可用。运行中会识别新下载或热重载的谱面。配置文件：`UserData/Level12Filter/Level12Filter.cfg`；需要 MelonLoader 0.7.3，没有库依赖。

Euterpe 兼容性：从 MelonLoader 日志回调捕获 Euterpe 的跳转目标，对范围外目标补入当前列表并用游戏选歌接口选中；单人和联机房间跳转共用此路径。已知限制：Euterpe 的第一次跳转检查早于模组得知目标，因此可能记录一次拒绝并闪一次提示，随后由模组直接选中目标。该后备逻辑依赖 Euterpe 当前的 `Adapter/Charts/Jump` / `uid=` 日志文本。模组只读取本地 Euterpe 元数据，不修改 Euterpe 文件，不读取或写入游戏存档。

## 中文更新日志

0.4.0（审核修复）

- Euterpe 兼容：通过 MelonLoader 公开日志回调捕获跳转目标，补入当前列表并调用游戏选歌接口选中；保留原生跳转 hook。保留当前/重建前选中项和跳转目标，避免目标被改回第一首。
- 状态恢复：记录最近一次原生列表构建方法及参数，在切换筛选、刷新定数、补入目标时重放同一个入口；关闭筛选可恢复原有分类和搜索结果。
- 单条/空结果：保留随机占位卡，单条真实结果时必要时补回；按钮/快捷键不依赖轮盘可见性，空结果时会显示关闭提示。
- 热更新：运行中检测 `manifest.epk` 变化；轮盘因空结果隐藏时仍继续轮询。
- 预测定数先按一位小数（四舍六入五成双）舍入，再判断是否属于 12.x。
- 发布资料：MelonLoader 0.7.3；无库依赖；配置文件路径 `UserData/Level12Filter/Level12Filter.cfg`；英文栏使用英文。

端到端检查（Windows，Muse Dash 6.9.0，MelonLoader 0.7.3，Euterpe Mod 1.1.4，762 个官方条目 + 342 个自制条目）：

- 启动：6/6 选歌列表 hook；无异常；匹配 81 首（官方 15 / 自制 66），舍入增加 3 首边界谱（预测 11.97、11.98、11.99）。
- 原生标签视图：1163 → Lv.12 开 83 → 关 1163；搜索视图：2（含随机卡）→ 开 2 → 关 2。
- 单条结果：保留随机卡，轮盘保持显示；空结果时按钮/快捷键仍能关闭模式。
- Euterpe 联机房间实测（第 15–19 轮，Lv.12 开）：`2233-5810`（11.5/11.7）、`2233-2485`（11.6）、`2233-2463`（11.8）、`2233-5981`（11.7）从 `Adapter/Charts/Jump` 捕获并选中，均非 12 级，后续轮次正常。
- 跨分类目标：当前选中 `29-5`，目标 `2233-2463` 被选中，后续列表重建仍保持选中。
- 运行中更新：自制谱条目数 341 → 342 → 343，筛选列表随之重建。
- 已知限制：Euterpe 第一次跳转检查仍会先留下 `jump refused` / 提示，随后目标由模组选中；其日志格式变化可能影响后备路径。
- 联机、跨分类和运行中更新数据来自 0.3.6 候选版本的相同跳转/刷新代码；0.4.0 重新实测了启动、6/6 hook、81 首识别和列表恢复。

## 给审核的简短回复（可选）

审核意见已处理：0.4.0 从 MelonLoader 日志回调捕获 Euterpe 跳转目标，并保留当前选中、重建前选中和跳转目标；联机房间中跳到范围外已安装谱面时，目标会被加入并选中，不再被改回第一首。关闭筛选现在会重放最近一次原生列表构建入口，恢复标签/搜索视图；保留原版随机占位卡，修复单条结果时轮盘被隐藏的问题，并让按钮/Insert 不依赖轮盘可见性。运行中会继续轮询新下载/热重载的 `manifest.epk`。预测定数按 Euterpe 的一位小数显示精度（半偶入）舍入后判断。发布资料已按审阅要求设置：MelonLoader 0.7.3、无库依赖、配置文件路径 `UserData/Level12Filter/Level12Filter.cfg`、英文栏为英文。已知限制已写入描述和更新日志：Euterpe 首次跳转检查仍可能先报一次拒绝/提示，随后目标由模组直接选中。
