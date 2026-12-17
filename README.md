# Level 12 Filter

Muse Dash mod that adds a working **Lv.12** filter to song select.

[![Euterpe](https://img.shields.io/badge/Euterpe-available-ff4fb8)](https://euterpe-org.com/)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3-informational)](https://melonwiki.xyz/)

> 给喵斯快跑（Muse Dash，Euterpe 环境）的选歌界面加一个独立的 **Lv.12 筛选**。

原版难度选择器只有 1–11，强行写入 12 会被游戏立刻弹回 11。这个模组不去改那个滚动条，而是在选歌界面左上角加一个 **Lv.12** 按钮（默认快捷键 `Insert`），按一下只留 Lv.12 的曲子，再按一下恢复。原版 1–11 筛选照常工作，两个模式互不影响。

| | |
|---|---|
| 默认快捷键 | `Insert`（任意 Unity KeyCode 都行，填 `None` 关闭） |
| 配置文件 | `UserData/Level12Filter/Level12Filter.cfg` |
| 依赖 | MelonLoader 0.7.3（Il2Cpp） |
| 判定依据 | 谱面等级 12 / Euterpe 定数 12.x / Euterpe 预测定数 12.x |

## 安装

Euterpe 桌面端：在模组页点下载即可。平台按单 DLL 形式下载并把 `Level12Filter.dll` 放进 `<Muse Dash>/Mods/` 根目录，**不需要 `manifest.json`**。

手动安装：把 `Level12Filter.dll` 直接放进

```text
<Muse Dash>/Mods/
```

这是 MelonLoader 0.7.3 实测可用的布局：散装 DLL 放在 `Mods/` 根目录会被自动加载；**不要放进 `Mods/Level12Filter/` 这类自建子目录**。MelonLoader 对子目录有额外的 manifest 要求（`Loader.cfg` 里的 `disable_subfolder_manifest`，对应 `--melonloader.nosfmanifest`），单 DLL 子目录不会被扫描到。本模组按单 DLL 发布，因此按上面的根目录方式安装即可。

启动游戏，日志里应该出现：

```text
hooks installed: 4/4 stage-list builders
injected Lv.12 bucket: songs=<你本地匹配的数量>
```

`hooks installed: 4/4` 表示四个选歌列表入口都已挂上；`songs=` 后面的数字是本机当前匹配到的曲目数，会随本地曲库和 Euterpe 谱面变化。

> 仓库的 `dist/Level12Filter/manifest.json` 仅为可选的子目录安装保留；标准安装和 Euterpe 单 DLL 安装使用不到它。发行 zip 只包含 DLL。

## 用法

进入选歌界面后：

- 按快捷键（默认 `Insert`，按钮上会显示当前键位），或点画面左上角的 **Lv.12** 按钮：列表切到 Lv.12 筛选。
- 再按一次快捷键 / 再点一次按钮：恢复原版难度筛选。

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
3. Euterpe 预测定数在 12.0–12.9。

数据全部来自本地已存在的 Euterpe 数据，**只读、不写回**：

- 官方定数：按“最后修改时间最新”的规则，从下面五份存在的表里选一份读取：
  - `UserData/Euterpe/cache/roboko-table.json`
  - `UserData/Euterpe/roboko-table.json`
  - `UserData/Euterpe/cache/vanilla-table.json`
  - `UserData/Euterpe/vanilla-table.json`
  -   - `UserData/BetterSort/md-source.json`（装了 BetterSort 时的兼容回退）
- 自制谱：`Euterpe_Charts/Online/**/manifest.epk` 和 `Euterpe_Charts/Offline/**/manifest.epk` 里的 `rating` 与 `predicted_rating`。

具体数量取决于你本地装了哪些谱，所以数字会和别人不一样。

## 本模组做了什么文件操作

本模组不联网、不下载、不执行外部程序，也不读写游戏存档。

### 读取

| 路径 | 用途 | 方式 |
|---|---|---|
| `Euterpe_Charts/Online/**/manifest.epk` | 自制谱的 `rating`、`predicted_rating` | `File.ReadAllBytes`，只读 |
| `Euterpe_Charts/Offline/**/manifest.epk` | 离线自制谱的同上字段 | `File.ReadAllBytes`，只读 |
| `UserData/Euterpe/cache/roboko-table.json` | 官方定数表（Euterpe 当前缓存） | `File.ReadAllText`，只读 |
| `UserData/Euterpe/roboko-table.json` | 旧版 Euterpe 官方定数表兼容 | `File.ReadAllText`，只读 |
| `UserData/Euterpe/cache/vanilla-table.json` | 官方定数表兼容 | `File.ReadAllText`，只读 |
| `UserData/Euterpe/vanilla-table.json` | 官方定数表兼容 | `File.ReadAllText`，只读 |
| `UserData/Level12Filter/Level12Filter.cfg` | 本模组自己的快捷键配置 | 首次运行创建；之后读取并热重载 |

官方定数表有多份时，只读取 `LastWriteTimeUtc` 最新的一份，不会合并，也不会修改它们。

### 写入

- 仅在本模组自己的 `UserData/Level12Filter/Level12Filter.cfg` **不存在时**，创建一份带默认值 `ToggleKey = Insert` 的配置。
- 之后这个文件只被读取，不会被本模组覆盖；你手动改键后，文件内容由你保留。
- 不会写入 `Euterpe_Charts/`、`UserData/Euterpe/`、游戏存档、成绩文件，也不会修改游戏本体文件（`MuseDash.exe`、`GameAssembly.dll`、MelonLoader 等）。`UserData/Level12Filter/Level12Filter.cfg` 是唯一由本模组自行创建的文件。
- 日志通过 MelonLoader 的常规日志通道输出，由加载器写入 `MelonLoader/Latest.log`；这不是本模组直接写文件。

### 运行时内存操作

- 启动时读取上述 Euterpe 数据到内存；Euterpe 数据更新后不会改写磁盘上的任何文件。
- 在游戏内存中向 `DBMusicTag.m_AllDiffInfo` 添加一个合成的 Lv.12 难度桶（不删除原有数据）。
- 通过 Harmony 挂在 4 个选歌列表重建方法上（`RefreshStageDisplayMusics` 的 3 个重载 + `RefreshStageMusicInfoByDiffAndCondition`）。
- 只有当你开启 Lv.12 筛选时，才在列表重建期间临时把难度范围设为 1–12；原方法返回后立即恢复原值，然后把 `m_StageShowMusicUids` 过滤为符合 Lv.12 条件的曲目（去重）。
- 如果当前选中的歌曲被筛掉，会调用游戏自带的 `PnlStage.ChangeMusic` 选中列表内第一首合规曲目。
- 不会修改判定、输入、音频、分数、排行、上传内容、谱面文件、Euterpe 缓存或存档。

### 明确不做的事

- 不发起 HTTP/WebSocket 请求，不下载谱面、模组、字体或更新。
- 不读取、不写入、不上传 `UserData/Euterpe/scores.json`、Euterpe 的存档版本文件或其他游戏存档数据。
- 不修改 Euterpe 的任何文件，也不修改游戏本体文件；唯一自行创建/读取的是本模组配置 `UserData/Level12Filter/Level12Filter.cfg`。
- 不添加独立进程、服务、计划任务或开机启动项。
- 不使用除 MelonLoader / Harmony 之外的注入或 hook 机制。

## 已知限制

- 游戏原版的难度选择器只有 1–11，强行写入 12 会被立即弹回 11。本模组不改这个滚动条，用独立的快捷键 / 左上角按钮做筛选。
- 原版难度筛选面板里的歌曲预览仍按 1–11 的逻辑显示；面板开着时按快捷键，需要关掉面板（或点 OK）才能看到主列表的 12 级结果。
- 原版 1–11 筛选不受影响。
- 需要 MelonLoader 0.7.3 及 Euterpe 环境。
- Harmony 挂在选歌列表重建的方法上（`RefreshStageDisplayMusics` / `RefreshStageMusicInfoByDiffAndCondition`），与同样改写选歌列表的排序 / 筛选类模组可能存在冲突，未逐一测试。

## 从源码构建

```powershell
dotnet build .\src\Level12Filter.Mod\Level12Filter.Mod.csproj -c Release `
  -p:MuseDashPath="<你的 Muse Dash 安装目录>"
```

产物输出到 `dist/Level12Filter/`。

## License

MIT，见 [LICENSE](LICENSE)。
