# Changelog

## 0.4.0 — review update

### Compatibility and behavior fixes

- **Euterpe jump targets.** Euterpe validates a jump before the game's jump method runs. The mod now captures the target from MelonLoader's public log callbacks (`Adapter/Charts/Jump`, `uid=...`), adds it to the current Lv.12 view, and selects it with `PnlStage.ChangeMusic` + `FancyScrollView.ScrollToDataIndex`. The game-native `PnlStage.SelectAllTagAndJumpToAssginIndex` hook remains installed for direct game jumps.
- **Selection state.** The mod no longer auto-selects the first matching chart. It retains the current selection, the selection from before the rebuild, and a requested jump target, so Euterpe's target is not replaced by the first list entry.
- **Native view restoration.** The mod records the most recent native list builder call and its arguments: `RefreshStageMusicInfoByDiffAndCondition`, `RefreshStageMusicInfoByDiff`, `RefreshStageMusicInfoBySearch`, and the three `RefreshStageDisplayMusics` overloads. Re-applying or turning off Lv.12 replays the same builder, restoring the active tag/category/search view instead of rebuilding an "all songs" view.
- **Single-result and empty views.** The game's Random placeholder is preserved; if a single real result would otherwise remain without that placeholder, the known `?` entry is restored when it exists. The Lv.12 button and hotkey now depend on the stage being interactive, not on the wheel being visible. A hint explains how to turn the filter off when the wheel is hidden by an empty result set.
- **Hot reload and live charts.** The metadata watcher detects new or modified `manifest.epk` files (size/mtime) and input chart-table changes. While the wheel is hidden by an empty Lv.12 view, polling continues so a newly downloaded or hot-reloaded chart can make the wheel reappear without a manual toggle.
- **Predicted rating precision.** Euterpe displays ratings at one decimal place by default for song select/preparation. The mod checks `predicted_rating` after formatting it at the same one-decimal half-even precision, so boundary values such as 11.97/11.98/11.99 are handled consistently with the displayed value. Displayed ratings and hidden overrides remain separate checks.
- **Release metadata.** Version bumped to 0.4.0. Target environment: Muse Dash 6.9.0, MelonLoader 0.7.3, Euterpe Mod 1.1.4. The config path is `UserData/Level12Filter/Level12Filter.cfg`. The mod has no library dependencies (MelonLoader is the loader and is not a dependency).

### End-to-end results

Environment: Windows, Muse Dash 6.9.0, MelonLoader 0.7.3, Euterpe Mod 1.1.4; 762 official entries and 342 custom chart entries.

| Scenario | Result |
|---|---|
| Startup / hooks (0.4.0) | `hooks installed: 6/6`; native jump hook and MelonLoader log capture installed; 1105 entries scanned without exceptions. |
| Qualification (0.4.0) | 81 charts qualified (15 official / 66 custom). Rounding predicted ratings to the displayed one-decimal value added three boundary charts: predicted 11.97, 11.98 and 11.99. |
| List restoration | Native tag/difficulty view: 1163 entries -> Lv.12 on 83 -> off 1163. Search `Our Wrenally`: native 2 entries (chart + Random) -> Lv.12 on 2 -> off 2. |
| Single / empty result | A one-entry result kept the native Random card and the wheel stayed visible. With only the Random card (no Lv.12 match), the button/hotkey still turned the mode off. |
| Euterpe multiplayer room jump | In a live multiplayer room session around rounds 15-19, with Lv.12 enabled, jump targets `uid=2233-5810` (WAVE PUNCH, ratings 11.5/11.7), `uid=2233-2485` (KINGWORLD, 11.6), `uid=2233-2463` (Scramble TANO*C, 11.8) and `uid=2233-5981` (11.7) were captured from Euterpe's `Adapter/Charts/Jump` log, added and selected. None of them is Lv.12. Other rounds continued normally. |
| Cross-category target | Current selection `29-5`; target `uid=2233-2463` in the custom category was added and selected; subsequent list rebuilds kept it selected instead of jumping to the first entry. |
| Live update | Custom-chart count changed 341 -> 342 -> 343 during a running session, and the qualification/list rebuilt. 0.4.0 also polls while the wheel is hidden by an empty Lv.12 view. |
| Rounding check | Euterpe's `decimals` option is on by default for song select and preparation, and Euterpe displays ratings with one decimal place. The mod applies the same half-even one-decimal rounding to `predicted_rating` before deciding whether it belongs to Lv.12. |

The multiplayer-room, cross-category and live-update measurements were taken with the review candidate build (0.3.6) that contains the same jump-capture and metadata-refresh code; 0.4.0 was re-checked for startup, 6/6 hooks, 81-chart qualification and list restoration. Counts depend on the local chart library.

### Known limitations

- Euterpe's own first jump validation still runs before the mod receives the target, so Euterpe can log a `jump refused` line and briefly show its own notice before the mod selects the target. The target is then selected without a second click.
- Jump-target capture depends on MelonLoader's log callbacks and Euterpe's current `Adapter/Charts/Jump` / `uid=` text. The native game jump hook covers direct game jumps, but if Euterpe changes its log format the log-based fallback may stop working.
- Harmony patches cover the six stage-list builders and `PnlStage.SelectAllTagAndJumpToAssginIndex`. Sorting or list-rewriting mods were not tested exhaustively.
- Lv.12 is an independent filter. The native 1-11 difficulty strip shows its previous value while Lv.12 is on; other native filters (tags, search, assisted filters) still apply.
- The native Random card is intentionally retained so the base wheel behaves normally; it is not counted as a Lv.12 chart.
