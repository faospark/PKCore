extern alias GSD2;

using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PKCore.Patches;

/// <summary>
/// Allows customizable weapon battle range overrides for Suikoden 2 (GSD2) characters.
/// Defaults to making Kasumi, Luc, Mazus, Viki, Gantetsu, Badeaux, Sierra, Freed Y, and Chuchara Medium Range (M).
/// Overrides work across all UI displays (Status, Formation/Tavern party swap, Field command)
/// and native battle calculations (enabling back-row attacks).
/// Fully configurable via BepInEx config (faospark.pkbattlepatch.cfg).
/// </summary>
public static class CharacterRangePatch
{
    // Maps character ID -> Range (0 = Short, 1 = Medium, 2 = Long)
    private static readonly Dictionary<int, int> RangeOverrides = new();

    // Verified exact Suikoden II chara_id mappings (no overlapping IDs)
    private static readonly Dictionary<string, int[]> KnownCharacterIds = new(StringComparer.OrdinalIgnoreCase)
    {
        { "kasumi", new[] { 73 } }, { "ksm", new[] { 73 } },
        { "luc", new[] { 53 } }, { "ruk", new[] { 53 } }, { "luk", new[] { 53 } },
        { "mazus", new[] { 61 } }, { "msm", new[] { 61 } },
        { "viki", new[] { 4 } }, { "wig", new[] { 4 } }, { "wiki", new[] { 4 } },
        { "gantetsu", new[] { 70 } }, { "gentetsu", new[] { 70 } }, { "jij", new[] { 70 } }, { "gsu", new[] { 70 } },
        { "badeaux", new[] { 51 } }, { "uni", new[] { 51 } },
        { "sierra", new[] { 45 } }, { "siera", new[] { 45 } }, { "sie", new[] { 45 } },
        { "freed", new[] { 35 } }, { "freed y", new[] { 35 } }, { "freedy", new[] { 35 } }, { "fre", new[] { 35 } },
        { "chuchara", new[] { 79 } }, { "chu", new[] { 79 } }
    };

    private static readonly string[] RangeLetters = { "S", "M", "L" };
    public static bool IsLoaded { get; private set; }

    public static void Initialize(Harmony harmony)
    {
        try
        {
            LoadConfiguration();

            if (Plugin.Config != null)
            {
                Plugin.Config.S2CharacterRangeOverrides.SettingChanged += (_, _) =>
                {
                    LoadConfiguration();
                    ApplyArmsDataOverrides();
                };
                Plugin.Config.EnableCharacterRangeOverrides.SettingChanged += (_, _) =>
                {
                    LoadConfiguration();
                    ApplyArmsDataOverrides();
                };
            }

            harmony.PatchAll(typeof(G2ArmsRangePatch));
            harmony.PatchAll(typeof(UIStatusWindowUpdateStatusDataPatch));
            harmony.PatchAll(typeof(BattleCharaInitRangePatch));
            harmony.PatchAll(typeof(BoNewGameSetRangePatch));

            SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
            MACHICON_OnMapInitPatch.OnMapChangedEvent += ApplyArmsDataOverrides;

            ApplyArmsDataOverrides();

            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[CharacterRangePatch] Registered character battle range hooks (event-driven, zero polling).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CharacterRangePatch] Failed to register character range hooks: {ex}");
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.name.Contains("GSD2")) return;
        ApplyArmsDataOverrides();
    }

    private static void LoadConfiguration()
    {
        RangeOverrides.Clear();

        try
        {
            string configStr = Plugin.Config?.S2CharacterRangeOverrides?.Value;
            if (string.IsNullOrWhiteSpace(configStr) || configStr.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                configStr = "Kasumi:M, Luc:M, Mazus:M, Viki:M, Gantetsu:M, Badeaux:M, Sierra:M, Freed Y:M, Chuchara:M";
            }

            ParseConfigString(configStr);
            IsLoaded = true;

            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[CharacterRangePatch] Loaded {RangeOverrides.Count} character range overrides from BepInEx config.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CharacterRangePatch] Error loading configuration: {ex}");
            ApplyFallbackDefaults();
        }
    }

    private static void ApplyFallbackDefaults()
    {
        ParseConfigString("Kasumi:M, Luc:M, Mazus:M, Viki:M, Gantetsu:M, Badeaux:M, Sierra:M, Freed Y:M, Chuchara:M");
    }

    private static void ParseConfigString(string configStr)
    {
        try
        {
            var entries = configStr.Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rawEntry in entries)
            {
                var entry = rawEntry.Trim();
                if (string.IsNullOrEmpty(entry) || entry.StartsWith("#") || entry.StartsWith("//"))
                    continue;

                var parts = entry.Split(new[] { ':', '=' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2)
                    continue;

                string key = parts[0].Trim().Trim('"', '\'');
                string val = parts[1].Trim().Trim('"', '\'').ToUpperInvariant();

                int rangeValue = val switch
                {
                    "M" or "MEDIUM" or "1" => 1,
                    "L" or "LONG" or "2" => 2,
                    "S" or "SHORT" or "0" => 0,
                    _ => -1
                };

                if (rangeValue < 0)
                    continue;

                if (int.TryParse(key, out int numericId))
                {
                    RangeOverrides[numericId] = rangeValue;
                }
                else
                {
                    int[] charaIds = ResolveCharacterIdsByName(key);
                    if (charaIds != null && charaIds.Length > 0)
                    {
                        foreach (int id in charaIds)
                        {
                            RangeOverrides[id] = rangeValue;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CharacterRangePatch] Failed parsing config string: {ex}");
        }
    }

    private static int[] ResolveCharacterIdsByName(string name)
    {
        string cleanName = name.Trim().ToLowerInvariant();

        if (KnownCharacterIds.TryGetValue(cleanName, out int[] ids))
        {
            return ids;
        }

        return null;
    }

    public static bool TryGetRangeOverride(int charaId, out int range)
    {
        if (Plugin.Config != null && !Plugin.Config.EnableCharacterRangeOverrides.Value)
        {
            range = 0;
            return false;
        }

        return RangeOverrides.TryGetValue(charaId, out range);
    }

    /// <summary>
    /// Injects weapon range overrides directly into the game's memory tables:
    /// - fcommand.range (used by Party Formation, Tavern, and Field Menus)
    /// - s_phase.arms_range (used by Tablet of Stars / Status Menus)
    /// - G2_SYS.G2_arms_data (native C++ weapon definitions)
    /// - BootProgram.arms_data
    /// - OldSrcBase.game_work.arms_data
    /// </summary>
    public static void ApplyArmsDataOverrides()
    {
        if (GSD2::fcommand.range == null)
            return;

        try
        {
            // 1. Synchronize fcommand.range (Used by Tavern / Party Formation screen!)
            try
            {
                var fcmdRange = GSD2::fcommand.range;
                if (fcmdRange != null)
                {
                    int len = fcmdRange.Length;
                    foreach (var kvp in RangeOverrides)
                    {
                        if (kvp.Key >= 0 && kvp.Key < len)
                        {
                            if (fcmdRange[kvp.Key] != kvp.Value)
                            {
                                fcmdRange[kvp.Key] = kvp.Value;
                            }
                        }
                    }
                }
            }
            catch { }

            // 2. Synchronize s_phase.arms_range (Used by Status / Tablet of Stars)
            try
            {
                var sPhaseRange = GSD2::EventOverlayClass.s_phase.arms_range;
                if (sPhaseRange != null)
                {
                    int len = sPhaseRange.Length;
                    foreach (var kvp in RangeOverrides)
                    {
                        if (kvp.Key >= 0 && kvp.Key < len)
                        {
                            if (sPhaseRange[kvp.Key] != kvp.Value)
                            {
                                sPhaseRange[kvp.Key] = kvp.Value;
                            }
                        }
                    }
                }
            }
            catch { }

            // 3. Synchronize ARMS_DATA memory tables
            foreach (var kvp in RangeOverrides)
            {
                int charaId = kvp.Key;
                int desiredRange = kvp.Value;

                int armsNo = -1;
                try
                {
                    armsNo = GSD2::G2_SYS.G2_arms_val(charaId);
                }
                catch { }

                if (armsNo >= 0)
                {
                    try
                    {
                        var armsData = GSD2::G2_SYS.G2_arms_data(armsNo);
                        if (armsData != null && armsData.info != null && armsData.info.Length > 0)
                        {
                            if (armsData.info[0] != (byte)desiredRange)
                            {
                                armsData.info[0] = (byte)desiredRange;
                            }
                        }
                    }
                    catch { }

                    try
                    {
                        var bootArms = GSD2::BootProgram.arms_data;
                        if (bootArms != null && armsNo < bootArms.Length && bootArms[armsNo] != null)
                        {
                            var info = bootArms[armsNo].info;
                            if (info != null && info.Length > 0 && info[0] != (byte)desiredRange)
                            {
                                info[0] = (byte)desiredRange;
                            }
                        }
                    }
                    catch { }

                    try
                    {
                        var gw = GSD2::OldSrcBase.game_work?.arms_data;
                        if (gw != null && armsNo < gw.Length && gw[armsNo] != null)
                        {
                            var info = gw[armsNo].info;
                            if (info != null && info.Length > 0 && info[0] != (byte)desiredRange)
                            {
                                info[0] = (byte)desiredRange;
                            }
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    [HarmonyPatch(typeof(GSD2::G2_SYS), nameof(GSD2::G2_SYS.G2_arms_range))]
    public static class G2ArmsRangePatch
    {
        [HarmonyPostfix]
        public static void Postfix(int chano, ref int __result)
        {
            try
            {
                if (TryGetRangeOverride(chano, out int customRange))
                {
                    __result = customRange;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[CharacterRangePatch:G2_arms_range] Postfix error: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::UIStatusWindow), nameof(GSD2::UIStatusWindow.UpdateStatusData))]
    public static class UIStatusWindowUpdateStatusDataPatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD2::UIStatusWindow __instance, byte characterID)
        {
            try
            {
                if (__instance == null || __instance.WeaponRangeText == null)
                    return;

                if (TryGetRangeOverride(characterID, out int customRange))
                {
                    if (customRange >= 0 && customRange < RangeLetters.Length)
                    {
                        __instance.WeaponRangeText.text = RangeLetters[customRange];
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[CharacterRangePatch:UIStatusWindow] Postfix error: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.BattleCharaInit))]
    public static class BattleCharaInitRangePatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            ApplyArmsDataOverrides();
        }
    }

    [HarmonyPatch(typeof(GSD2::BootProgram), nameof(GSD2::BootProgram.BoNewGameSet))]
    public static class BoNewGameSetRangePatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            ApplyArmsDataOverrides();
        }
    }
}

