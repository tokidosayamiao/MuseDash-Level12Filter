using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Il2Cpp;
using Il2CppAssets.Scripts.Database;
using Il2CppAssets.Scripts.UI.Panels;
using MelonLoader;
using MelonLoader.Logging;
using MelonLoader.Utils;
using UnityEngine;
using Il2CppList = Il2CppSystem.Collections.Generic.List<Il2CppAssets.Scripts.Database.MusicInfo>;
using Il2CppStringList = Il2CppSystem.Collections.Generic.List<string>;

[assembly: MelonInfo(typeof(Level12Filter.Level12FilterMod), "Level 12 Filter", "0.4.0", "miaonei")]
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

    private enum NativeListBuildKind
    {
        None,
        DiffAndCondition,
        Diff,
        Search,
        DisplayTag,
        DisplayList,
        DisplayListTag,
    }

    private EuterpeMetadata? _metadata;
    private readonly List<string> _qualifiedOrder = new();
    private readonly HashSet<string> _qualifiedUids = new(StringComparer.Ordinal);

    private string _gameRoot = string.Empty;
    private string _userDataDirectory = string.Empty;
    private string _scene = string.Empty;
    private string _configPath = string.Empty;
    private string _lastConfigStamp = string.Empty;
    private string _metadataSignature = string.Empty;
    private bool _retryMetadata;
    private bool _qualificationDirty = true;
    private KeyCode _toggleKey = KeyCode.Insert;
    private string _toggleKeyName = "Insert";
    private float _nextConfigCheck;
    private int _lastAllMusicCount = -1;
    private int _lastQualifiedCount = -1;
    private int _lastLoggedTotal = -1;
    private int _lastLoggedQualified = -1;
    private bool _injected;
    private float _nextTick;
    private bool _lastSongListVisible;

    private string? _jumpTargetUid;
    private float _jumpTargetUntil;
    private float _nextJumpHookLog;
    private string _preBuildSelectedUid = string.Empty;
    private string _lastProcessedJumpTarget = string.Empty;
    private int _lastFilteredCount = -1;

    private NativeListBuildKind _lastListBuildKind;
    private int _lastListBuildTag;
    private bool _lastListBuildFlag;
    private readonly List<string> _lastListBuildUids = new();

    private bool _stageInteractive;
    private bool _level12Mode;
    private bool _toggleRequested;
    private bool _songListVisible;
    private PnlStage? _stage;
    private PnlPreparation? _preparation;
    private GUIStyle? _buttonStyle;
    private GUIStyle? _hintStyle;
    private float _buttonScale = -1f;

    private static int _patchDepth;
    private static int _nativeListBuildDepth;
    private static bool _replayingListBuild;
    private static bool _rangeChangedByMode;
    private static Vector2Int _savedRange;
    private static float _nextModeLog;
    private static int _modeFilterCalls;
    private static readonly Regex AnsiRegex = new(@"\x1B\[[0-9;]*m", RegexOptions.Compiled);
    private static readonly ConcurrentQueue<string> EuterpeJumpTargets = new();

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
            RefreshMetadataIfChanged(force: true);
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
        _stageInteractive = false;
        _songListVisible = false;
        _lastSongListVisible = false;
        _toggleRequested = false;
        _nextTick = 0f;
        _jumpTargetUid = null;
        _jumpTargetUntil = 0f;

        if (sceneName == "UISystem_PC" || sceneName == "UISystem_Mobile")
        {
            RefreshMetadataIfChanged();
            return;
        }

        // The Lv.12 switch is manual now: loading a song must not reset it.
        // Transient jump/selection state is cleared above.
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

            var wasVisible = _lastSongListVisible;
            UpdateSongListVisibility();
            _lastSongListVisible = _songListVisible;
            if (_songListVisible && !wasVisible)
            {
                // Returning from a song or another scene: refresh promptly.
                _nextTick = 0f;
            }

            var toggle = _toggleRequested;
            _toggleRequested = false;
            if (_stageInteractive && _toggleKey != KeyCode.None && Input.GetKeyDown(_toggleKey))
            {
                toggle = true;
            }
            if (toggle && _stageInteractive)
            {
                SetLevel12Mode(!_level12Mode);
            }

            ProcessEuterpeJumpTargets();

            if (!_songListVisible)
            {
                // The base wheel hides itself for an empty or one-entry Lv.12
                // view. Keep polling while that happens so a newly downloaded or
                // hot-reloaded chart can make the wheel reappear without a
                // manual toggle.
                if (_level12Mode && _stageInteractive && Time.realtimeSinceStartup >= _nextTick)
                {
                    _nextTick = Time.realtimeSinceStartup + 1f;
                    var hiddenMetadataChanged = RefreshMetadataIfChanged();
                    var hiddenDataChanged = EnsureQualifiedAndInjected();
                    if (hiddenMetadataChanged || hiddenDataChanged)
                    {
                        ReapplyLevel12Filter();
                    }
                }
                return;
            }

            if (Time.realtimeSinceStartup < _nextTick) return;
            _nextTick = Time.realtimeSinceStartup + 1f;

            var metadataChanged = RefreshMetadataIfChanged();
            var dataChanged = EnsureQualifiedAndInjected();
            if (_level12Mode && (metadataChanged || dataChanged || !wasVisible))
            {
                ReapplyLevel12Filter();
            }
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("update failed: " + ex);
        }
    }

    public override void OnGUI()
    {
        // Stay reachable even when the game hides the song wheel (one result or
        // no results under the active native filters); otherwise the player
        // could not turn the Lv.12 filter off again.
        if (!_stageInteractive) return;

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

                _hintStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = Mathf.Max(12, Mathf.RoundToInt(18f * scale)),
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = true,
                };
                _hintStyle.normal.textColor = Color.white;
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

            // If the base game hides the wheel because the Lv.12 result set is
            // empty or too small, the normal Lv.12 button/hotkey are still
            // available. Explain that state so the player can turn the filter
            // off without being stuck in an apparently empty song select.
            if (_level12Mode && _lastFilteredCount >= 0 && _lastFilteredCount <= 1 &&
                !_songListVisible && _hintStyle != null)
            {
                var closeHint = _toggleKey == KeyCode.None
                    ? "click the Lv.12 button"
                    : $"press [{_toggleKeyName}] or click the Lv.12 button";
                var hint = "Lv.12 filter: no matching songs in the current view. " +
                           $"The song wheel is hidden; {closeHint} to turn the filter off.";
                GUI.Box(new Rect(18f * scale, 172f * scale, 760f * scale, 44f * scale), hint, _hintStyle);
            }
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
                if (method == null) continue;
                if (method.Name == nameof(MusicTagManager.RefreshStageMusicInfoByDiffAndCondition) ||
                    method.Name == nameof(MusicTagManager.RefreshStageMusicInfoByDiff) ||
                    method.Name == nameof(MusicTagManager.RefreshStageMusicInfoBySearch))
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

            // Euterpe (and the game's search) can jump to a song by UID. Capture the
            // requested UID so an out-of-Lv.12 jump target is not removed by our filter.
            try
            {
                var jumpMethod = AccessTools.Method(typeof(PnlStage),
                    nameof(PnlStage.SelectAllTagAndJumpToAssginIndex), new[] { typeof(string) });
                if (jumpMethod == null)
                {
                    LoggerInstance.Warning("jump hook target missing: PnlStage.SelectAllTagAndJumpToAssginIndex(string)");
                }
                else
                {
                    var jumpPrefix = new HarmonyMethod(typeof(Level12FilterMod).GetMethod(
                        nameof(OnJumpToMusicPrefix), BindingFlags.Static | BindingFlags.NonPublic));
                    HarmonyInstance.Patch(jumpMethod, prefix: jumpPrefix);
                    LoggerInstance.Msg("jump hook installed: PnlStage.SelectAllTagAndJumpToAssginIndex");
                }
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning("jump hook install failed: " + ex.Message);
            }

            // Euterpe refuses a jump before calling the game's jump API when its target
            // is not in the current view. Its jump diagnostics carry the target UID;
            // subscribe to MelonLoader's public log callbacks and feed that UID back
            // into our filtered view so the following jump attempt can succeed.
            try
            {
                MelonLogger.MsgDrawingCallbackHandler += OnMelonLogMessage;
                MelonLogger.WarningCallbackHandler += OnMelonLogWarning;
                MelonLogger.ErrorCallbackHandler += OnMelonLogError;
                LoggerInstance.Msg("Euterpe jump log capture installed via MelonLoader log callbacks");
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning("Euterpe jump log capture install failed: " + ex.Message);
            }
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("hook installation failed: " + ex);
        }
    }

    private static void OnMelonLogMessage(ColorARGB nameColor, ColorARGB textColor, string namesection, string text)
    {
        HandleEuterpeLogText(namesection, text);
    }

    private static void OnMelonLogWarning(string namesection, string text)
    {
        HandleEuterpeLogText(namesection, text);
    }

    private static void OnMelonLogError(string namesection, string text)
    {
        HandleEuterpeLogText(namesection, text);
    }

    private static void HandleEuterpeLogText(string? namesection, string? text)
    {
        try
        {
            if (string.IsNullOrEmpty(namesection) || string.IsNullOrEmpty(text)) return;
            if (!namesection.Contains("Euterpe", StringComparison.OrdinalIgnoreCase)) return;
            if (!text.Contains("Charts/Jump", StringComparison.Ordinal)) return;

            var plain = AnsiRegex.Replace(text, string.Empty);
            if (!TryExtractUid(plain, out var uid)) return;
            EuterpeJumpTargets.Enqueue(uid);
        }
        catch
        {
            // Logging must never break Euterpe or MelonLoader.
        }
    }

    private static bool TryExtractUid(string? detail, out string uid)
    {
        uid = string.Empty;
        if (string.IsNullOrEmpty(detail)) return false;

        const string marker = "uid=";
        var start = detail.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return false;
        start += marker.Length;
        var end = start;
        while (end < detail.Length && !char.IsWhiteSpace(detail[end])) end++;
        if (end <= start) return false;

        uid = detail[start..end].Trim('"', '\'', ',', ';');
        return uid.Length > 0;
    }

    private static void OnJumpToMusicPrefix(string uid)
    {
        try
        {
            var self = Instance;
            if (self == null || !self._level12Mode || string.IsNullOrEmpty(uid)) return;

            self._jumpTargetUid = uid;
            self._jumpTargetUntil = Time.realtimeSinceStartup + 5f;

            if (Time.realtimeSinceStartup >= self._nextJumpHookLog)
            {
                self._nextJumpHookLog = Time.realtimeSinceStartup + 1f;
                self.LoggerInstance.Msg($"jump target captured: uid={uid} lv12={self._qualifiedUids.Contains(uid)}");
            }
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Warning("jump hook failed: " + ex.Message);
        }
    }

    private void RecordNativeListBuild(MethodBase? method, object[]? args)
    {
        if (method == null) return;

        var name = method.Name;
        if (name == nameof(MusicTagManager.RefreshStageMusicInfoByDiffAndCondition))
        {
            _lastListBuildKind = NativeListBuildKind.DiffAndCondition;
            return;
        }
        if (name == nameof(MusicTagManager.RefreshStageMusicInfoByDiff))
        {
            _lastListBuildKind = NativeListBuildKind.Diff;
            return;
        }
        if (name == nameof(MusicTagManager.RefreshStageMusicInfoBySearch))
        {
            _lastListBuildKind = NativeListBuildKind.Search;
            return;
        }
        if (name != nameof(MusicTagManager.RefreshStageDisplayMusics)) return;

        var parameters = method.GetParameters();
        if (parameters.Length == 1 && parameters[0].ParameterType == typeof(int))
        {
            if (args is { Length: >= 1 } && args[0] is int tag)
            {
                _lastListBuildKind = NativeListBuildKind.DisplayTag;
                _lastListBuildTag = tag;
            }
            return;
        }

        if (parameters.Length == 2 &&
            parameters[0].ParameterType == typeof(Il2CppStringList) &&
            parameters[1].ParameterType == typeof(bool))
        {
            if (args is { Length: >= 2 } && args[0] is Il2CppStringList list && args[1] is bool flag)
            {
                _lastListBuildKind = NativeListBuildKind.DisplayList;
                _lastListBuildFlag = flag;
                RememberUidList(list);
            }
            return;
        }

        if (parameters.Length == 3 &&
            parameters[0].ParameterType == typeof(Il2CppStringList) &&
            parameters[1].ParameterType == typeof(int) &&
            parameters[2].ParameterType == typeof(bool))
        {
            if (args is { Length: >= 3 } && args[0] is Il2CppStringList list &&
                args[1] is int tag && args[2] is bool flag)
            {
                _lastListBuildKind = NativeListBuildKind.DisplayListTag;
                _lastListBuildTag = tag;
                _lastListBuildFlag = flag;
                RememberUidList(list);
            }
        }
    }

    private void RememberUidList(Il2CppStringList list)
    {
        _lastListBuildUids.Clear();
        if (list == null) return;
        for (var i = 0; i < list.Count; i++)
        {
            _lastListBuildUids.Add(list[i] ?? string.Empty);
        }
    }

    /// <summary>
    /// While Lv.12 mode is on, run the game's own list builder against a full
    /// 1-12 range so all non-difficulty filters (pack, tags, search) still apply.
    /// The real native range is restored immediately after the builder returns.
    /// </summary>
    private static void OnStageListBuildPrefix(MusicTagManager __instance, MethodBase __originalMethod, object[] __args)
    {
        try
        {
            var self = Instance;
            if (self == null || __instance == null) return;
            _nativeListBuildDepth++;
            if (_nativeListBuildDepth == 1 && !_replayingListBuild)
            {
                self.RecordNativeListBuild(__originalMethod, __args);
            }

            if (!self._level12Mode) return;
            if (_patchDepth == 0)
            {
                var db = __instance.m_DbMusicTag;
                if (db == null) return;

                // Remember what was selected before this rebuild. The game may pick a
                // replacement as soon as the list changes, which would otherwise make
                // the Euterpe target look like it was never selected.
                try
                {
                    var selected = db.m_CurSelectedMusicInfo;
                    if (selected != null) self._preBuildSelectedUid = selected.uid ?? string.Empty;
                }
                catch
                {
                    // Selection is best-effort.
                }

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
            if (self == null) return;
            if (_nativeListBuildDepth > 0) _nativeListBuildDepth--;
            if (_patchDepth <= 0) return;
            _patchDepth--;
            if (_patchDepth != 0) return;

            var db = __instance?.m_DbMusicTag;
            if (db != null && _rangeChangedByMode)
            {
                db.m_DifficultyLevel = _savedRange;
            }
            _rangeChangedByMode = false;

            if (self._level12Mode && __instance != null)
            {
                self.FilterStageListToLevel12(__instance);
            }
        }
        catch (Exception ex)
        {
            Instance?.LoggerInstance.Warning("level12 postfix failed: " + ex.Message);
        }
    }

    private bool EnsureQualifiedAndInjected()
    {
        if (_metadata == null) return false;
        var manager = MusicTagManager.instance;
        if (manager == null) return false;
        var db = manager.m_DbMusicTag;
        if (db == null) return false;

        var allMusic = db.m_AllMusicInfo;
        var allDiff = db.m_AllDiffInfo;
        if (allMusic == null || allDiff == null) return false;

        var rebuilt = false;
        if (_qualificationDirty || _lastAllMusicCount != allMusic.Count)
        {
            BuildQualified(allMusic);
            rebuilt = true;
        }

        EnsureBucket(allMusic, allDiff);
        return rebuilt;
    }

    private void EnsureLevel12DataForFilter(MusicTagManager manager)
    {
        if (_metadata == null) return;
        var db = manager.m_DbMusicTag;
        if (db == null) return;
        var allMusic = db.m_AllMusicInfo;
        var allDiff = db.m_AllDiffInfo;
        if (allMusic == null || allDiff == null) return;

        if (_qualificationDirty || _lastAllMusicCount != allMusic.Count)
        {
            BuildQualified(allMusic);
        }

        EnsureBucket(allMusic, allDiff);
    }

    /// <summary>
    /// Maintains the synthetic Lv.12 bucket. The bucket list itself is disposable:
    /// the game/Euterpe may clear it while syncing charts, so it is rebuilt from
    /// our own qualified UID list instead of being used as the master copy.
    /// </summary>
    private void EnsureBucket(Il2CppSystem.Collections.Generic.Dictionary<string, MusicInfo> allMusic,
        Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppList> allDiff)
    {
        var expected = _qualifiedOrder.Count;
        var existingCount = -1;
        try
        {
            if (allDiff.ContainsKey(12)) existingCount = allDiff[12]?.Count ?? 0;
        }
        catch
        {
            // Retry next tick if the game is mid-rebuild.
            return;
        }

        if (_injected && existingCount == expected && _lastQualifiedCount == expected)
        {
            return;
        }

        try
        {
            var bucket = new Il2CppList();
            foreach (var uid in _qualifiedOrder)
            {
                if (!string.IsNullOrEmpty(uid) && allMusic.TryGetValue(uid, out var info) && info != null)
                {
                    bucket.Add(info);
                }
            }

            allDiff[12] = bucket;
            _lastQualifiedCount = bucket.Count;
            _injected = true;
            LoggerInstance.Msg($"injected Lv.12 bucket: songs={bucket.Count}");
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("Lv.12 bucket injection failed: " + ex.Message);
        }
    }

    private void BuildQualified(Il2CppSystem.Collections.Generic.Dictionary<string, MusicInfo> allMusic)
    {
        var metadata = _metadata;
        if (metadata == null) return;

        var qualifiedOrder = new List<string>();
        var qualifiedUids = new HashSet<string>(StringComparer.Ordinal);
        var officialCount = 0;
        var customMatched = 0;
        var customUnmatched = 0;
        var native12 = 0;
        var officialDisplayed12 = 0;
        var customDisplayed12 = 0;
        var customPredicted12 = 0;
        var customHidden12 = 0;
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
            var isCustomHidden12 = false;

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
                        if (map.Predicted is { } predicted && EuterpeMetadata.IsPredictedLevel12(predicted)) isCustomPredicted12 = true;
                    }
                    // The hidden difficulty can carry its own displayed rating
                    // (hide_rating_override) independent of the map rating.
                    if (chart.HiddenRatingOverride is { } hidden && EuterpeMetadata.IsLevel12(hidden))
                    {
                        isCustomHidden12 = true;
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

            var qualifies = isNative12 || isOfficial12 || isCustomDisplayed12 || isCustomPredicted12 || isCustomHidden12;
            if (!qualifies) continue;

            if (isNative12) native12++;
            if (isOfficial12) officialDisplayed12++;
            if (isCustomDisplayed12) customDisplayed12++;
            if (isCustomPredicted12) customPredicted12++;
            if (isCustomHidden12) customHidden12++;

            if (qualifiedUids.Add(uid))
            {
                qualifiedOrder.Add(uid);
            }
        }

        _qualifiedUids.Clear();
        foreach (var uid in qualifiedUids) _qualifiedUids.Add(uid);
        _qualifiedOrder.Clear();
        _qualifiedOrder.AddRange(qualifiedOrder);
        _lastAllMusicCount = allMusic.Count;
        _qualificationDirty = false;
        _injected = false;

        if (allMusic.Count > 100 &&
            (allMusic.Count != _lastLoggedTotal || qualifiedOrder.Count != _lastLoggedQualified))
        {
            _lastLoggedTotal = allMusic.Count;
            _lastLoggedQualified = qualifiedOrder.Count;
            LoggerInstance.Msg($"qualification: total={allMusic.Count} official={officialCount} " +
                $"customMatched={customMatched} customUnmatched={customUnmatched} qualified={qualifiedOrder.Count}");
            LoggerInstance.Msg($"qualification reasons: native12={native12} officialDisplayed12={officialDisplayed12} " +
                $"customDisplayed12={customDisplayed12} customPredicted12={customPredicted12} customHidden12={customHidden12}");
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
        if (manager == null) return;
        var db = manager.m_DbMusicTag;
        if (db == null) return;
        var showUids = db.m_StageShowMusicUids;
        var allMusic = db.m_AllMusicInfo;
        if (showUids == null || allMusic == null) return;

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

        var jumpTarget = GetActiveJumpTargetUid();
        var preBuildUid = _preBuildSelectedUid;
        _preBuildSelectedUid = string.Empty;
        if (selectedUid.Length == 0 && preBuildUid.Length == 0 &&
            _qualifiedUids.Count == 0 && jumpTarget == null) return;

        var kept = new List<string>(showUids.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < showUids.Count; i++)
        {
            var uid = showUids[i];
            if (!seen.Add(uid)) continue;
            if (string.IsNullOrEmpty(uid))
            {
                // The native list sometimes carries an empty placeholder entry
                // (the Random card). Keep it unchanged.
                kept.Add(uid);
                continue;
            }

            allMusic.TryGetValue(uid, out var info);
            // Keep the game's Random/unknown placeholder cards; removing them can
            // make the base UI treat small result sets as an empty list. Also keep
            // the current selected song, the song selected before this rebuild,
            // and any requested jump target: Euterpe checks that its target is
            // still visible in the stage view.
            if (uid == selectedUid || uid == preBuildUid || uid == jumpTarget ||
                IsRandomPlaceholder(info, uid) || _qualifiedUids.Contains(uid))
            {
                kept.Add(uid);
            }
        }

        // The selected song or jump target may have been excluded by another native
        // filter (tag/search/aux) rather than just by Lv.12. Put it back so the game
        // and Euterpe can still open it.
        if (selectedUid.Length > 0 && allMusic.ContainsKey(selectedUid) && seen.Add(selectedUid))
        {
            kept.Add(selectedUid);
        }
        if (preBuildUid.Length > 0 && allMusic.ContainsKey(preBuildUid) && seen.Add(preBuildUid))
        {
            kept.Add(preBuildUid);
        }
        if (!string.IsNullOrEmpty(jumpTarget) && allMusic.ContainsKey(jumpTarget) && seen.Add(jumpTarget))
        {
            kept.Add(jumpTarget);
        }

        var paddedWithRandom = false;
        if (kept.Count == 1)
        {
            // The base song wheel expects its Random card and can hide itself
            // when a result list has only one real song. If the native list had
            // no placeholder at all, put the known Random card back when only
            // one real song would otherwise remain.
            MusicInfo? onlyInfo = null;
            allMusic.TryGetValue(kept[0], out onlyInfo);
            if (!IsRandomPlaceholder(onlyInfo, kept[0]) &&
                allMusic.ContainsKey("?") && seen.Add("?"))
            {
                kept.Add("?");
                paddedWithRandom = true;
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

        if (Time.realtimeSinceStartup >= _nextModeLog)
        {
            _nextModeLog = Time.realtimeSinceStartup + 3f;
            _modeFilterCalls++;
            var selectedText = selectedUid.Length == 0 ? "-" : selectedUid;
            var preBuildText = preBuildUid.Length == 0 ? "-" : preBuildUid;
            var jumpText = string.IsNullOrEmpty(jumpTarget) ? "-" : jumpTarget;
            LoggerInstance.Msg(
                $"level12 list filter: kept={kept.Count}, calls={_modeFilterCalls}, " +
                $"selected={selectedText}, preBuild={preBuildText}, jump={jumpText}, randomPad={paddedWithRandom}");
        }
        _lastFilteredCount = kept.Count;
    }

    private static bool IsRandomPlaceholder(MusicInfo? info, string uid)
    {
        if (string.IsNullOrEmpty(uid) || info == null) return true;
        if (uid == "?" || uid.IndexOf("random", StringComparison.OrdinalIgnoreCase) >= 0) return true;

        var name = (info.name ?? string.Empty).Trim();
        if (name.Length == 0) return true;
        return name.Equals("?", StringComparison.Ordinal) ||
               name.Equals("？", StringComparison.Ordinal) ||
               name.Equals("随机", StringComparison.Ordinal) ||
               name.Equals("Random", StringComparison.OrdinalIgnoreCase);
    }

    private void SetLevel12Mode(bool enabled)
    {
        if (_level12Mode == enabled) return;
        _level12Mode = enabled;
        _jumpTargetUid = null;
        _jumpTargetUntil = 0f;
        _preBuildSelectedUid = string.Empty;
        _lastProcessedJumpTarget = string.Empty;
        _lastFilteredCount = -1;
        _nextModeLog = 0f;
        _modeFilterCalls = 0;
        LoggerInstance.Msg($"Lv.12 mode={(enabled ? "on" : "off")}");

        if (enabled)
        {
            RefreshMetadataIfChanged();
            EnsureQualifiedAndInjected();
        }

        ReapplyLevel12Filter();

        try
        {
            var db = MusicTagManager.instance?.m_DbMusicTag;
            LoggerInstance.Msg($"Lv.12 view after mode={(enabled ? "on" : "off")}: " +
                               $"builder={_lastListBuildKind}, songs={db?.m_StageShowMusicUids?.Count}");
        }
        catch
        {
            // Diagnostics must never prevent toggling.
        }
    }

    private void ReapplyLevel12Filter()
    {
        try
        {
            var manager = MusicTagManager.instance;
            if (manager == null) return;

            // Re-run the exact game builder that produced the current view
            // (search results, category/tag, explicit Euterpe list, or the
            // difficulty/condition builder). Calling only the inner builder
            // would drop an active search/category and restore the wrong list
            // when the Lv.12 filter is turned off.
            _replayingListBuild = true;
            try
            {
                switch (_lastListBuildKind)
                {
                    case NativeListBuildKind.Diff:
                        manager.RefreshStageMusicInfoByDiff();
                        break;
                    case NativeListBuildKind.Search:
                        manager.RefreshStageMusicInfoBySearch();
                        break;
                    case NativeListBuildKind.DisplayTag:
                        manager.RefreshStageDisplayMusics(_lastListBuildTag);
                        break;
                    case NativeListBuildKind.DisplayList:
                        manager.RefreshStageDisplayMusics(
                            CreateUidList(_lastListBuildUids), _lastListBuildFlag);
                        break;
                    case NativeListBuildKind.DisplayListTag:
                        manager.RefreshStageDisplayMusics(
                            CreateUidList(_lastListBuildUids), _lastListBuildTag, _lastListBuildFlag);
                        break;
                    default:
                        manager.RefreshStageMusicInfoByDiffAndCondition();
                        break;
                }
            }
            finally
            {
                _replayingListBuild = false;
            }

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

    private static Il2CppStringList CreateUidList(IReadOnlyList<string> source)
    {
        var list = new Il2CppStringList();
        for (var i = 0; i < source.Count; i++)
        {
            var uid = source[i];
            if (!string.IsNullOrEmpty(uid)) list.Add(uid);
        }
        return list;
    }

    private string? GetActiveJumpTargetUid()
    {
        if (_jumpTargetUid == null) return null;
        if (Time.realtimeSinceStartup > _jumpTargetUntil)
        {
            _jumpTargetUid = null;
            return null;
        }
        return _jumpTargetUid;
    }

    private void ProcessEuterpeJumpTargets()
    {
        string? latest = null;
        while (EuterpeJumpTargets.TryDequeue(out var queued))
        {
            latest = queued;
        }
        if (latest == null || !_level12Mode) return;

        var manager = MusicTagManager.instance;
        var db = manager?.m_DbMusicTag;
        var showUids = db?.m_StageShowMusicUids;
        var allMusic = db?.m_AllMusicInfo;
        if (showUids == null || allMusic == null)
        {
            LoggerInstance.Warning($"Euterpe jump target from log ignored: no song database (uid={latest})");
            return;
        }
        if (!allMusic.ContainsKey(latest))
        {
            if (_lastProcessedJumpTarget != latest)
            {
                _lastProcessedJumpTarget = latest;
                LoggerInstance.Warning($"Euterpe jump target from log not found in m_AllMusicInfo: uid={latest}");
            }
            return;
        }

        var present = false;
        for (var i = 0; i < showUids.Count; i++)
        {
            if (showUids[i] == latest)
            {
                present = true;
                break;
            }
        }

        _jumpTargetUid = latest;
        _jumpTargetUntil = Time.realtimeSinceStartup + 5f;
        if (present)
        {
            if (_lastProcessedJumpTarget != latest)
            {
                _lastProcessedJumpTarget = latest;
                LoggerInstance.Msg($"Euterpe jump target from log already in view: uid={latest}");
            }
        }
        else
        {
            _lastProcessedJumpTarget = latest;
            LoggerInstance.Msg($"Euterpe jump target from log: uid={latest} (added to Lv.12 view)");
            ReapplyLevel12Filter();
        }

        // Euterpe's failed attempt is one-shot and does not retry by itself. The target
        // is now in the filtered view; select it through the same game entry point
        // BetterSort's navigator uses, so the first click still opens the chart.
        SelectJumpTargetInGame(latest);
    }

    private void SelectJumpTargetInGame(string uid)
    {
        try
        {
            var manager = MusicTagManager.instance;
            var db = manager?.m_DbMusicTag;
            var showUids = db?.m_StageShowMusicUids;
            var stage = _stage;
            if (showUids == null || stage == null || !IsActive(stage)) return;

            var selected = db!.m_CurSelectedMusicInfo;
            if (selected != null && selected.uid == uid) return;

            var index = -1;
            for (var i = 0; i < showUids.Count; i++)
            {
                if (showUids[i] == uid)
                {
                    index = i;
                    break;
                }
            }
            if (index < 0) return;

            stage.ChangeMusic(index);
            var fsv = stage.musicFancyScrollView;
            if (fsv != null)
            {
                try
                {
                    fsv.ScrollToDataIndex(index, 0f, false);
                }
                catch
                {
                    // Selection already succeeded; the viewport scroll is best-effort.
                }
            }
            LoggerInstance.Msg($"Euterpe jump target selected in game: uid={uid}, index={index}");
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Euterpe jump target selection failed: {ex.Message}");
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

            _stageInteractive = stageActive && !preparationActive;
            _songListVisible = _stageInteractive && fsvVisible;
        }
        catch
        {
            _stageInteractive = false;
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

    /// <summary>
    /// Re-reads Euterpe's chart metadata only when the on-disk data changed (or when
    /// a previous read hit a file that was still being written). This is what makes
    /// freshly downloaded charts show up without restarting the game.
    /// </summary>
    private bool RefreshMetadataIfChanged(bool force = false)
    {
        try
        {
            var signature = EuterpeMetadata.ComputeContentSignature(_gameRoot, _userDataDirectory);
            if (!force && _metadata != null && !_retryMetadata && signature == _metadataSignature)
            {
                return false;
            }

            var metadata = EuterpeMetadata.Load(_gameRoot, _userDataDirectory,
                message => LoggerInstance.Msg(message));
            _metadata = metadata;
            _metadataSignature = signature;
            _retryMetadata = metadata.CustomFailedCount > 0;
            _qualificationDirty = true;
            _lastLoggedTotal = -1;
            _lastLoggedQualified = -1;
            _injected = false;
            return true;
        }
        catch (Exception ex)
        {
            // Euterpe may be rewriting the library. Keep the last good metadata and retry.
            _retryMetadata = true;
            LoggerInstance.Warning("metadata refresh failed (keeping previous data): " + ex.Message);
            return false;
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
