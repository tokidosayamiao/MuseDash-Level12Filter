using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using Il2CppAssets.Scripts.Database;
using Il2CppAssets.Scripts.UI.Panels;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using Il2CppList = Il2CppSystem.Collections.Generic.List<Il2CppAssets.Scripts.Database.MusicInfo>;

[assembly: MelonInfo(typeof(Level12Filter.Level12FilterMod), "Level 12 Filter", "0.3.0", "miaonei")]
[assembly: MelonGame("PeroPeroGames", "MuseDash")]

namespace Level12Filter;

/// <summary>
/// Gives Muse Dash's song list a working Lv.12 difficulty filter.
///
/// The native game only offers Lv.1-11 in its difficulty picker and the game
/// immediately clamps an attempt to set the range to Lv.12. This mod therefore
/// adds a synthetic Lv.12 bucket to the game's own difficulty data and applies a
/// separate, user-toggled Lv.12 filter at the point where the game rebuilds the
/// song list. The native Lv.1-11 filter continues to work unchanged.
///
/// A chart belongs to the Lv.12 bucket if any of these is true:
///   * its native chart level is 12;
///   * Euterpe displays its rating as 12.x;
///   * Euterpe's predicted rating is 12.x.
/// Official ratings come from Euterpe's local rating table (roboko-table.json),
/// custom-chart ratings come from Euterpe_Charts/{Online,Offline}/*/manifest.epk.
/// Nothing in Euterpe or the game save is modified.
/// </summary>
public sealed class Level12FilterMod : MelonMod
{
    public static Level12FilterMod? Instance { get; private set; }

    private EuterpeMetadata? _metadata;
    private Il2CppList? _qualifiedList;
    private readonly HashSet<string> _qualifiedUids = new(StringComparer.Ordinal);

    private string _gameRoot = string.Empty;
    private string _userDataDirectory = string.Empty;
    private string _scene = string.Empty;
    private string _configPath = string.Empty;
    private string _lastConfigStamp = string.Empty;
    private KeyCode _toggleKey = KeyCode.Insert;
    private string _toggleKeyName = "Insert";
    private float _nextConfigCheck;
    private int _lastAllMusicCount = -1;
    private int _lastQualifiedCount = -1;
    private int _lastLoggedTotal = -1;
    private int _lastLoggedQualified = -1;
    private bool _injected;
    private float _nextTick;
    private float _lastMetadataLoad = -100f;

    private string? _pendingSelectUid;
    private bool _applyingSelection;

    private bool _level12Mode;
    private bool _toggleRequested;
    private bool _songListVisible;
    private PnlStage? _stage;
    private PnlPreparation? _preparation;
    private GUIStyle? _buttonStyle;
    private float _buttonScale = -1f;

    private static int _patchDepth;
    private static bool _rangeChangedByMode;
    private static Vector2Int _savedRange;
    private static float _nextModeLog;
    private static int _modeFilterCalls;

    public override void OnInitializeMelon()
    {
        Instance = this;
        try
        {
            _userDataDirectory = MelonEnvironment.UserDataDirectory;
            _gameRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_userDataDirectory)) ?? string.Empty;
            _configPath = Path.Combine(_userDataDirectory, "Level12Filter", "Level12Filter.cfg");
            LoggerInstance.Msg($"ready v{Info.Version}; gameRoot={_gameRoot}");
            EnsureConfigAndLoadKey();
            InstallHooks();
            ReloadMetadata(force: true);
        }
        catch (Exception ex)
        {
            // The filter must never prevent the game from starting.
            LoggerInstance.Error("initialisation failed; the filter will stay idle: " + ex);
        }
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        _scene = sceneName;
        _stage = null;
        _preparation = null;
        _songListVisible = false;

        if (sceneName == "UISystem_PC" || sceneName == "UISystem_Mobile")
        {
            if (Time.realtimeSinceStartup - _lastMetadataLoad >= 2f)
            {
                ReloadMetadata(force: false);
            }
            _lastAllMusicCount = -1;
            return;
        }

        // The Lv.12 filter is only meaningful in song select.
        _level12Mode = false;
        _pendingSelectUid = null;
        _toggleRequested = false;
    }

    public override void OnUpdate()
    {
        try
        {
            if (Time.realtimeSinceStartup >= _nextConfigCheck)
            {
                _nextConfigCheck = Time.realtimeSinceStartup + 0.5f;
                ReloadKeyIfChanged();
            }

            UpdateSongListVisibility();

            if (_level12Mode && (_stage == null || !IsActive(_stage)))
            {
                _level12Mode = false;
                _pendingSelectUid = null;
            }

            var toggle = _toggleRequested;
            _toggleRequested = false;
            if (_songListVisible && _toggleKey != KeyCode.None && Input.GetKeyDown(_toggleKey))
            {
                toggle = true;
            }
            if (toggle && _songListVisible)
            {
                SetLevel12Mode(!_level12Mode);
            }

            HandlePendingSelection();

            if (_metadata == null || Time.realtimeSinceStartup < _nextTick) return;
            _nextTick = Time.realtimeSinceStartup + 1f;
            EnsureInjected();
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("update failed: " + ex);
        }
    }

    public override void OnGUI()
    {
        if (!_songListVisible) return;

        try
        {
            var scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 3f);
            if (_buttonStyle == null || Mathf.Abs(_buttonScale - scale) > 0.01f)
            {
                _buttonScale = scale;
                _buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = Mathf.Max(13, Mathf.RoundToInt(21f * scale)),
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                };
                _buttonStyle.normal.textColor = Color.white;
                _buttonStyle.hover.textColor = Color.white;
                _buttonStyle.active.textColor = Color.white;
            }

            var rect = new Rect(18f * scale, 118f * scale, 240f * scale, 46f * scale);
            var keyHint = _toggleKey == KeyCode.None ? string.Empty : $" [{_toggleKeyName}]";
            var label = (_level12Mode ? "Lv.12 ON" : "Lv.12") + keyHint;
            var previousColor = GUI.backgroundColor;
            GUI.backgroundColor = _level12Mode
                ? new Color(1f, 0.30f, 0.72f, 1f)
                : new Color(0.45f, 0.36f, 0.65f, 1f);
            if (GUI.Button(rect, label, _buttonStyle))
            {
                _toggleRequested = true;
            }
            GUI.backgroundColor = previousColor;
        }
        catch
        {
            // Never let UI drawing break the game.
        }
    }

    private void InstallHooks()
    {
        try
        {
            var managerType = typeof(MusicTagManager);
            var targets = new List<MethodBase>();

            foreach (var method in AccessTools.GetDeclaredMethods(managerType))
            {
                if (method != null && method.Name == nameof(MusicTagManager.RefreshStageMusicInfoByDiffAndCondition))
                {
                    targets.Add(method);
                }
            }

            var outerSignatures = new (string Name, Type[] Types)[]
            {
                (nameof(MusicTagManager.RefreshStageDisplayMusics), new[] { typeof(int) }),
                (nameof(MusicTagManager.RefreshStageDisplayMusics), new[] { typeof(Il2CppSystem.Collections.Generic.List<string>), typeof(bool) }),
                (nameof(MusicTagManager.RefreshStageDisplayMusics), new[] { typeof(Il2CppSystem.Collections.Generic.List<string>), typeof(int), typeof(bool) }),
            };
            foreach (var (name, types) in outerSignatures)
            {
                try
                {
                    var method = AccessTools.Method(managerType, name, types);
                    if (method != null) targets.Add(method);
                    else LoggerInstance.Warning($"hook target missing: {name}({string.Join(",", types.Select(t => t.Name))})");
                }
                catch (Exception ex)
                {
                    LoggerInstance.Warning($"hook target resolve failed ({name}): {ex.Message}");
                }
            }

            var prefix = new HarmonyMethod(typeof(Level12FilterMod).GetMethod(
                nameof(OnStageListBuildPrefix), BindingFlags.Static | BindingFlags.NonPublic));
            var postfix = new HarmonyMethod(typeof(Level12FilterMod).GetMethod(
                nameof(OnStageListBuildPostfix), BindingFlags.Static | BindingFlags.NonPublic));

            var patched = 0;
            foreach (var target in targets.Distinct())
            {
                try
                {
                    HarmonyInstance.Patch(target, prefix: prefix, postfix: postfix);
                    patched++;
                }
                catch (Exception ex)
                {
                    LoggerInstance.Warning($"hook install failed ({target.Name}): {ex.Message}");
                }
            }

            LoggerInstance.Msg($"hooks installed: {patched}/{targets.Distinct().Count()} stage-list builders");
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("hook installation failed: " + ex);
        }
    }

    /// <summary>
    /// While Lv.12 mode is on, run the game's own list builder against a full
    /// 1-12 range so all non-difficulty filters (pack, tags, search) still apply.
    /// The real native range is restored immediately after the builder returns.
    /// </summary>
    private static void OnStageListBuildPrefix(MusicTagManager __instance)
    {
        try
        {
            var self = Instance;
            if (self == null || !self._level12Mode || __instance == null) return;
            if (_patchDepth == 0)
            {
                var db = __instance.m_DbMusicTag;
                if (db == null) return;

                self.EnsureLevel12DataForFilter(__instance);
                _savedRange = db.m_DifficultyLevel;
                _rangeChangedByMode = _savedRange.x != 0 || _savedRange.y != 11;
                if (_rangeChangedByMode)
                {
                    db.m_DifficultyLevel = new Vector2Int(0, 11);
                }
            }
            _patchDepth++;
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Warning("level12 prefix failed: " + ex.Message);
        }
    }

    private static void OnStageListBuildPostfix(MusicTagManager __instance)
    {
        try
        {
            var self = Instance;
            if (self == null || _patchDepth <= 0) return;
            _patchDepth--;
            if (_patchDepth != 0) return;

            var db = __instance?.m_DbMusicTag;
            if (db != null && _rangeChangedByMode)
            {
                db.m_DifficultyLevel = _savedRange;
            }
            _rangeChangedByMode = false;

            if (self._level12Mode)
            {
                self.FilterStageListToLevel12(__instance);
            }
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Warning("level12 postfix failed: " + ex.Message);
        }
    }

    private void EnsureInjected()
    {
        var manager = MusicTagManager.instance;
        if (manager == null) return;
        var db = manager.m_DbMusicTag;
        if (db == null) return;

        var allMusic = db.m_AllMusicInfo;
        var allDiff = db.m_AllDiffInfo;
        if (allMusic == null || allDiff == null) return;

        if (_qualifiedList == null || _lastAllMusicCount != allMusic.Count)
        {
            BuildQualified(allMusic);
        }
        if (_qualifiedList == null) return;

        var existingCount = -1;
        try
        {
            if (allDiff.ContainsKey(12)) existingCount = allDiff[12]?.Count ?? 0;
        }
        catch
        {
            // Retry next tick if the game is mid-rebuild.
        }

        if (!_injected || existingCount != _qualifiedList.Count || _lastQualifiedCount != _qualifiedList.Count)
        {
            allDiff[12] = _qualifiedList;
            _lastQualifiedCount = _qualifiedList.Count;
            _injected = true;
            LoggerInstance.Msg($"injected Lv.12 bucket: songs={_qualifiedList.Count}");
        }
    }

    private void EnsureLevel12DataForFilter(MusicTagManager manager)
    {
        if (_metadata == null) return;
        var db = manager.m_DbMusicTag;
        if (db == null) return;
        var allMusic = db.m_AllMusicInfo;
        if (allMusic == null) return;

        if (_qualifiedList == null || allMusic.Count != _lastAllMusicCount)
        {
            BuildQualified(allMusic);
        }

        var allDiff = db.m_AllDiffInfo;
        if (allDiff == null || _qualifiedList == null) return;
        try
        {
            if (!allDiff.ContainsKey(12) || (allDiff[12]?.Count ?? -1) != _qualifiedList.Count)
            {
                allDiff[12] = _qualifiedList;
            }
        }
        catch
        {
            // Retry on the next rebuild.
        }
    }

    private void BuildQualified(Il2CppSystem.Collections.Generic.Dictionary<string, MusicInfo> allMusic)
    {
        var metadata = _metadata;
        if (metadata == null) return;

        var qualified = new List<MusicInfo>();
        var qualifiedUids = new HashSet<string>(StringComparer.Ordinal);
        var officialCount = 0;
        var customMatched = 0;
        var customUnmatched = 0;
        var native12 = 0;
        var officialDisplayed12 = 0;
        var customDisplayed12 = 0;
        var customPredicted12 = 0;
        var missingSamples = new List<string>();

        foreach (var pair in allMusic)
        {
            var info = pair.Value;
            if (info == null) continue;

            var uid = info.uid ?? string.Empty;
            var displayName = info.name ?? string.Empty;
            var isOfficial = metadata.HasOfficialRating(uid);

            var isNative12 = HasNativeLevel12(info);
            var isOfficial12 = false;
            var isCustomDisplayed12 = false;
            var isCustomPredicted12 = false;

            if (isOfficial)
            {
                officialCount++;
                isOfficial12 = metadata.HasOfficialLevel12(uid);
            }
            else
            {
                var chart = metadata.FindCustomChart(uid, displayName);
                if (chart != null)
                {
                    customMatched++;
                    foreach (var map in chart.Maps)
                    {
                        if (map.Displayed is { } displayed && EuterpeMetadata.IsLevel12(displayed)) isCustomDisplayed12 = true;
                        if (map.Predicted is { } predicted && EuterpeMetadata.IsLevel12(predicted)) isCustomPredicted12 = true;
                    }
                }
                else
                {
                    customUnmatched++;
                    if (missingSamples.Count < 5)
                    {
                        missingSamples.Add($"{uid}={displayName}");
                    }
                }
            }

            var qualifies = isNative12 || isOfficial12 || isCustomDisplayed12 || isCustomPredicted12;
            if (!qualifies) continue;

            if (isNative12) native12++;
            if (isOfficial12) officialDisplayed12++;
            if (isCustomDisplayed12) customDisplayed12++;
            if (isCustomPredicted12) customPredicted12++;

            if (qualifiedUids.Add(uid))
            {
                qualified.Add(info);
            }
        }

        var il2cppList = new Il2CppList();
        foreach (var info in qualified) il2cppList.Add(info);
        _qualifiedList = il2cppList;
        _qualifiedUids.Clear();
        foreach (var uid in qualifiedUids) _qualifiedUids.Add(uid);
        _lastAllMusicCount = allMusic.Count;

        if (allMusic.Count > 100 &&
            (allMusic.Count != _lastLoggedTotal || qualified.Count != _lastLoggedQualified))
        {
            _lastLoggedTotal = allMusic.Count;
            _lastLoggedQualified = qualified.Count;
            LoggerInstance.Msg($"qualification: total={allMusic.Count} official={officialCount} " +
                $"customMatched={customMatched} customUnmatched={customUnmatched} qualified={qualified.Count}");
            LoggerInstance.Msg($"qualification reasons: native12={native12} officialDisplayed12={officialDisplayed12} " +
                $"customDisplayed12={customDisplayed12} customPredicted12={customPredicted12}");
            if (customUnmatched > 0)
            {
                LoggerInstance.Msg("unmatched non-official samples: " + string.Join(", ", missingSamples));
            }
        }
    }

    private static bool HasNativeLevel12(MusicInfo info)
    {
        if (info.callBackDifficulty1 == 12 || info.callBackDifficulty2 == 12 ||
            info.callBackDifficulty3 == 12 || info.callBackDifficulty4 == 12 ||
            info.callBackDifficulty5 == 12)
        {
            return true;
        }

        return IsLevelString12(info.difficulty1) || IsLevelString12(info.difficulty2) ||
               IsLevelString12(info.difficulty3) || IsLevelString12(info.difficulty4) ||
               IsLevelString12(info.difficulty5);
    }

    private static bool IsLevelString12(string? value)
    {
        return EuterpeMetadata.TryNumber(value, out var number) && EuterpeMetadata.IsLevel12(number);
    }

    private void EnsureConfigAndLoadKey()
    {
        try
        {
            var directory = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!File.Exists(_configPath))
            {
                File.WriteAllText(_configPath,
                    "# Level 12 Filter\r\n" +
                    "# ToggleKey: any Unity KeyCode name, for example Insert, F2, F3, F5, F10, Home, End, PageUp.\r\n" +
                    "# Set it to None to disable the hotkey (the on-screen button always works).\r\n" +
                    "# Edits are picked up automatically within about half a second, without restarting.\r\n" +
                    "ToggleKey = Insert\r\n");
            }

            _lastConfigStamp = string.Empty;
            ApplyConfigFile(force: true);
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("hotkey config setup failed: " + ex.Message);
        }
    }

    /// <summary>
    /// Polled every half second. Only re-reads the tiny config file when its
    /// timestamp or length changes, so changing the key while the game is open
    /// needs no restart.
    /// </summary>
    private void ReloadKeyIfChanged()
    {
        try
        {
            if (!File.Exists(_configPath)) return;
            var info = new FileInfo(_configPath);
            var stamp = $"{info.LastWriteTimeUtc.Ticks}:{info.Length}";
            if (stamp == _lastConfigStamp) return;
            ApplyConfigFile(force: false, stamp);
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("hotkey config poll failed: " + ex.Message);
        }
    }

    private void ApplyConfigFile(bool force, string? knownStamp = null)
    {
        try
        {
            if (!File.Exists(_configPath)) return;
            var info = new FileInfo(_configPath);
            var stamp = knownStamp ?? $"{info.LastWriteTimeUtc.Ticks}:{info.Length}";
            if (!force && stamp == _lastConfigStamp) return;

            string[] lines;
            try
            {
                lines = File.ReadAllLines(_configPath);
            }
            catch
            {
                // The editor may still be writing the file. Retry on the next tick.
                return;
            }

            _lastConfigStamp = stamp;
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                var comment = line.IndexOfAny(new[] { '#', ';' });
                if (comment >= 0) line = line[..comment].Trim();
                if (line.Length == 0) continue;

                var equals = line.IndexOf('=');
                if (equals <= 0) continue;

                var name = line[..equals].Trim();
                if (!name.Equals("ToggleKey", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("Key", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var value = line[(equals + 1)..].Trim().Trim('"', '\'');
                if (!TryParseHotkey(value, out var key))
                {
                    LoggerInstance.Warning($"invalid ToggleKey '{value}' in {_configPath}; keeping {_toggleKeyName}");
                    continue;
                }

                if (key != _toggleKey || force)
                {
                    _toggleKey = key;
                    _toggleKeyName = key.ToString();
                    LoggerInstance.Msg(key == KeyCode.None
                        ? "hotkey disabled (on-screen Lv.12 button still works)"
                        : $"hotkey = {_toggleKeyName} ({_configPath})");
                }
            }
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("hotkey config load failed: " + ex.Message);
        }
    }

    private static bool TryParseHotkey(string value, out KeyCode key)
    {
        key = KeyCode.None;
        if (string.IsNullOrWhiteSpace(value)) return false;

        if (!Enum.TryParse<KeyCode>(value.Trim(), ignoreCase: true, out var parsed)) return false;
        if (!Enum.IsDefined(typeof(KeyCode), parsed)) return false;

        // Mouse buttons would make an ordinary click toggle the filter, so only
        // accept keyboard/gamepad KeyCode values here.
        if (parsed.ToString().StartsWith("Mouse", StringComparison.OrdinalIgnoreCase)) return false;

        key = parsed;
        return true;
    }

    /// <summary>
    /// The builder returns every chart of every song (the same song can appear
    /// once per level), so the Lv.12 filter must keep first occurrences only.
    /// </summary>
    private void FilterStageListToLevel12(MusicTagManager manager)
    {
        var db = manager?.m_DbMusicTag;
        if (db == null) return;
        var showUids = db.m_StageShowMusicUids;
        var allMusic = db.m_AllMusicInfo;
        if (showUids == null || allMusic == null || _qualifiedUids.Count == 0) return;

        var kept = new List<string>(showUids.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < showUids.Count; i++)
        {
            var uid = showUids[i];
            if (string.IsNullOrEmpty(uid) || !seen.Add(uid)) continue;

            // UIDs not present in m_AllMusicInfo are the game's Random placeholder.
            if (!allMusic.ContainsKey(uid) || _qualifiedUids.Contains(uid))
            {
                kept.Add(uid);
            }
        }

        var unchanged = kept.Count == showUids.Count;
        if (unchanged)
        {
            for (var i = 0; i < kept.Count; i++)
            {
                if (kept[i] != showUids[i])
                {
                    unchanged = false;
                    break;
                }
            }
        }
        if (!unchanged)
        {
            showUids.Clear();
            foreach (var uid in kept) showUids.Add(uid);
        }

        var selectedUid = string.Empty;
        try
        {
            var selected = db.m_CurSelectedMusicInfo;
            if (selected != null) selectedUid = selected.uid ?? string.Empty;
        }
        catch
        {
            // Selection is best-effort; never break the list builder for it.
        }

        var selectedStillPresent = false;
        if (selectedUid.Length > 0)
        {
            foreach (var uid in kept)
            {
                if (uid == selectedUid)
                {
                    selectedStillPresent = true;
                    break;
                }
            }
        }

        if (!selectedStillPresent && !_applyingSelection)
        {
            foreach (var uid in kept)
            {
                if (allMusic.ContainsKey(uid) && _qualifiedUids.Contains(uid))
                {
                    _pendingSelectUid = uid;
                    break;
                }
            }
        }

        if (Time.realtimeSinceStartup >= _nextModeLog)
        {
            _nextModeLog = Time.realtimeSinceStartup + 3f;
            _modeFilterCalls++;
            LoggerInstance.Msg($"level12 list filter: kept={kept.Count}, calls={_modeFilterCalls}");
        }
    }

    private void SetLevel12Mode(bool enabled)
    {
        if (_level12Mode == enabled) return;
        _level12Mode = enabled;
        _pendingSelectUid = null;
        _nextModeLog = 0f;
        _modeFilterCalls = 0;
        LoggerInstance.Msg($"Lv.12 mode={(enabled ? "on" : "off")}");

        try
        {
            var manager = MusicTagManager.instance;
            if (manager == null) return;

            manager.RefreshStageMusicInfoByDiffAndCondition();
            if (_stage != null && IsActive(_stage))
            {
                _stage.RefreshMusicFSV();
            }
            else
            {
                PnlStage.SetDirty();
            }
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("Lv.12 refresh failed: " + ex.Message);
        }
    }

    private void HandlePendingSelection()
    {
        var uid = _pendingSelectUid;
        if (uid == null) return;
        if (!_level12Mode)
        {
            _pendingSelectUid = null;
            return;
        }

        var manager = MusicTagManager.instance;
        var db = manager?.m_DbMusicTag;
        var showUids = db?.m_StageShowMusicUids;
        var stage = _stage;
        if (showUids == null || stage == null || !IsActive(stage)) return;

        var index = -1;
        for (var i = 0; i < showUids.Count; i++)
        {
            if (showUids[i] == uid)
            {
                index = i;
                break;
            }
        }
        _pendingSelectUid = null;
        if (index < 0) return;

        _applyingSelection = true;
        try
        {
            stage.ChangeMusic(index);
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("Lv.12 selection failed: " + ex.Message);
        }
        finally
        {
            _applyingSelection = false;
        }
    }

    private void UpdateSongListVisibility()
    {
        try
        {
            if (_stage == null) _stage = FindIncludingInactive<PnlStage>();
            if (_preparation == null) _preparation = FindIncludingInactive<PnlPreparation>();

            var stageActive = _stage != null && IsActive(_stage);
            var preparationActive = _preparation != null && IsActive(_preparation);
            var fsvVisible = true;

            if (stageActive)
            {
                var fsv = _stage!.musicFancyScrollView;
                if (fsv != null && fsv.gameObject != null)
                {
                    fsvVisible = fsv.gameObject.activeInHierarchy;
                }
            }

            _songListVisible = stageActive && !preparationActive && fsvVisible;
        }
        catch
        {
            _songListVisible = false;
        }
    }

    private static bool IsActive(Component? component)
    {
        try
        {
            return component != null && component.gameObject != null && component.gameObject.activeInHierarchy;
        }
        catch
        {
            return false;
        }
    }

    private void ReloadMetadata(bool force)
    {
        if (!force && Time.realtimeSinceStartup - _lastMetadataLoad < 2f) return;
        try
        {
            _lastMetadataLoad = Time.realtimeSinceStartup;
            var metadata = EuterpeMetadata.Load(_gameRoot, _userDataDirectory,
                message => LoggerInstance.Msg(message));
            _metadata = metadata;
            _lastAllMusicCount = -1;
            _lastQualifiedCount = -1;
            _lastLoggedTotal = -1;
            _lastLoggedQualified = -1;
            _qualifiedList = null;
            _qualifiedUids.Clear();
            _injected = false;
            _pendingSelectUid = null;
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("metadata reload failed (keeping previous data): " + ex.Message);
        }
    }

    private static T? FindIncludingInactive<T>() where T : UnityEngine.Object
    {
        try
        {
            var method = typeof(UnityEngine.Object).GetMethod("FindObjectOfType", new[] { typeof(bool) });
            if (method != null)
            {
                var generic = method.MakeGenericMethod(typeof(T));
                return generic.Invoke(null, new object[] { true }) as T;
            }
        }
        catch { }

        try
        {
            foreach (var obj in Resources.FindObjectsOfTypeAll<T>())
            {
                if (obj == null) continue;
                if (obj is Component component && component.gameObject != null &&
                    component.gameObject.scene.IsValid() && component.gameObject.scene.isLoaded)
                {
                    return obj;
                }
            }
        }
        catch { }

        return null;
    }
}
