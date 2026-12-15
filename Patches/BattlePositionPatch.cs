extern alias GSD1;
extern alias GSD2;

using System;
using HarmonyLib;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Adjusts the 6 party character battle positions in Suikoden 1 (GSD1) and Suikoden 2 (GSD2).
/// Widens the spacing between front and back rows and spreads the 3 slots vertically
/// so that back row characters do not visually block front row characters.
/// Also provides detailed diagnostic logging on party character positions in battle.
/// </summary>
public static class BattlePositionPatch
{
    private static short[] _s1VanillaPositions;

    public const int PresetCount = 3;

    public static void Initialize(Harmony harmony)
    {
        try
        {
            // Suikoden 1 hook
            harmony.PatchAll(typeof(S1PlayerInitializePatch));

            // Suikoden 2 hooks (only hook the 3-arg Setup to prevent double-applying offsets)
            harmony.PatchAll(typeof(BattleCharaSetup3ArgPatch));
            harmony.PatchAll(typeof(BattleManagerPlayerInitPatch));
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[BattlePositionPatch] Registered Suikoden 1 & 2 battle position hooks successfully.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[BattlePositionPatch] Failed to register battle position hooks: {ex}");
        }
    }

    public static int GetCurrentPresetIndex()
    {
        if (Plugin.Config == null || !Plugin.Config.EnableBattlePositionAdjustments.Value)
            return 0;

        string preset = Plugin.Config.S2BattlePositionPreset?.Value?.Trim().ToLowerInvariant() ?? "wide";
        return preset switch
        {
            "default" or "normal" or "off" => 0,
            "widest" => 2,
            _ => 1
        };
    }

    public static string GetPresetDisplayName(int index)
    {
        return index switch
        {
            0 => SettingsUiLocalization.Get("BattlePosition.Default", "Default"),
            2 => SettingsUiLocalization.Get("BattlePosition.Widest", "Widest"),
            _ => SettingsUiLocalization.Get("BattlePosition.Wide", "Wide")
        };
    }

    public static void ApplyPresetByIndex(int index)
    {
        if (Plugin.Config == null)
            return;

        switch (index)
        {
            case 0:
                Plugin.Config.EnableBattlePositionAdjustments.Value = false;
                Plugin.Config.S2BattlePositionPreset.Value = "default";
                break;
            case 2:
                Plugin.Config.EnableBattlePositionAdjustments.Value = true;
                Plugin.Config.S2BattlePositionPreset.Value = "widest";
                break;
            default:
                Plugin.Config.EnableBattlePositionAdjustments.Value = true;
                Plugin.Config.S2BattlePositionPreset.Value = "wide";
                break;
        }

        try
        {
            Plugin.Config.S2BattlePositionPreset.ConfigFile.Save();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[BattlePositionPatch] Failed to save config: {ex.Message}");
        }

        Plugin.Log.LogInfo($"[BattlePositionPatch] Switched preset to: {Plugin.Config.S2BattlePositionPreset.Value} (Enabled={Plugin.Config.EnableBattlePositionAdjustments.Value})");
    }

    public static void GetOffsetsForSlot(int slot, out int offsetX, out int offsetY, out int offsetZ)
    {
        offsetX = 0;
        offsetY = 0;
        offsetZ = 0;

        string preset = Plugin.Config?.S2BattlePositionPreset?.Value?.Trim().ToLowerInvariant() ?? "wide";

        int frontX;
        int backX;
        int spreadY;
        int spreadZ;

        switch (preset)
        {
            case "widest":
                frontX = -40;
                backX = 30;
                spreadY = 25;
                spreadZ = 0;
                break;
            case "default":
            case "normal":
            case "off":
                frontX = 0;
                backX = 0;
                spreadY = 0;
                spreadZ = 0;
                break;
            case "wide":
            default:
                frontX = -25;
                backX = 20;
                spreadY = 15;
                spreadZ = 0;
                break;
        }

        // Suikoden 2 Formation Layout:
        // Slot 0: Front-Top    (Orig: X=130, Y=-50)
        // Slot 1: Front-Middle (Orig: X=130, Y=0)
        // Slot 2: Front-Bottom (Orig: X=130, Y=50)
        // Slot 3: Back-Top     (Orig: X=210, Y=-50)
        // Slot 4: Back-Middle  (Orig: X=210, Y=0)
        // Slot 5: Back-Bottom  (Orig: X=210, Y=50)
        switch (slot)
        {
            case 0: // Front Top
                offsetX = frontX;
                offsetY = -spreadY;
                offsetZ = -spreadZ;
                break;
            case 1: // Front Middle
                offsetX = frontX;
                offsetY = 0;
                offsetZ = 0;
                break;
            case 2: // Front Bottom
                offsetX = frontX;
                offsetY = spreadY;
                offsetZ = spreadZ;
                break;
            case 3: // Back Top
                offsetX = backX;
                offsetY = -spreadY;
                offsetZ = -spreadZ;
                break;
            case 4: // Back Middle
                offsetX = backX;
                offsetY = 0;
                offsetZ = 0;
                break;
            case 5: // Back Bottom
                offsetX = backX;
                offsetY = spreadY;
                offsetZ = spreadZ;
                break;
        }
    }

    [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.player_initialize))]
    public static class S1PlayerInitializePatch
    {
        [HarmonyPrefix]
        public static void Prefix()
        {
            try
            {
                var posTable = GSD1::BattleBase.g1_sample_player_position;
                if (posTable == null || posTable.Length < 21)
                    return;

                if (_s1VanillaPositions == null || _s1VanillaPositions.Length != posTable.Length)
                {
                    _s1VanillaPositions = new short[posTable.Length];
                    for (int i = 0; i < posTable.Length; i++)
                        _s1VanillaPositions[i] = posTable[i];
                }

                bool enabled = Plugin.Config != null && Plugin.Config.EnableBattlePositionAdjustments.Value;
                if (!enabled)
                {
                    for (int i = 0; i < _s1VanillaPositions.Length; i++)
                        posTable[i] = _s1VanillaPositions[i];
                    return;
                }

                string preset = Plugin.Config?.S2BattlePositionPreset?.Value ?? "wide";
                bool logPositions = Plugin.Config != null && Plugin.Config.LogBattlePositions.Value;

                if (logPositions)
                {
                    Plugin.Log.LogInfo($"=================== [BATTLE POSITION REPORT (GSD1)] ===================");
                    Plugin.Log.LogInfo($"Adjustment Enabled: {enabled}, Preset: '{preset}'");
                }

                // Suikoden 1 uses 1-based slots (1..6) in g1_sample_player_position (stride 3: X, Y, Z)
                for (int slot = 1; slot <= 6; slot++)
                {
                    int baseIdx = slot * 3;
                    if (baseIdx + 2 >= posTable.Length)
                        break;

                    short origX = _s1VanillaPositions[baseIdx];
                    short origY = _s1VanillaPositions[baseIdx + 1];
                    short origZ = _s1VanillaPositions[baseIdx + 2];

                    GetOffsetsForSlot(slot - 1, out int offsetX, out int offsetY, out int offsetZ);

                    posTable[baseIdx] = (short)(origX + offsetX);
                    posTable[baseIdx + 1] = (short)(origY + offsetY);
                    posTable[baseIdx + 2] = (short)(origZ + offsetZ);

                    if (logPositions)
                    {
                        Plugin.Log.LogInfo($"[BATTLE POS (GSD1)] Slot {slot}: ({origX}, {origY}, {origZ}) -> ({posTable[baseIdx]}, {posTable[baseIdx + 1]}, {posTable[baseIdx + 2]}) [Offset: ({offsetX}, {offsetY}, {offsetZ})]");
                    }
                }

                if (logPositions)
                {
                    Plugin.Log.LogInfo($"=======================================================================");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[BattlePositionPatch:S1] Prefix error: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BATTLE_CHARA), "Setup", new Type[] { typeof(int), typeof(GSD2::XYZ), typeof(Transform) })]
    public static class BattleCharaSetup3ArgPatch
    {
        [HarmonyPrefix]
        public static void Prefix(GSD2::BATTLE_CHARA __instance, int charaID, GSD2::XYZ position, Transform parent)
        {
            try
            {
                if (Plugin.Config == null || !Plugin.Config.EnableBattlePositionAdjustments.Value)
                    return;

                if (position == null || position.x == null || position.y == null || position.z == null)
                    return;

                var battleWork = GSD2::BATTLE_WORK.Instance;
                if (battleWork == null)
                    return;

                int slot = __instance.chara_no;
                // Only modify player characters (0 .. player_kazu - 1).
                // Enemy monsters also use BATTLE_CHARA and are assigned chara_no starting at player_kazu!
                if (slot < 0 || slot >= battleWork.player_kazu)
                    return;

                int origX = position.x.seisu;
                int origY = position.y.seisu;
                int origZ = position.z.seisu;

                GetOffsetsForSlot(slot, out int offsetX, out int offsetY, out int offsetZ);

                position.x.seisu = origX + offsetX;
                position.y.seisu = origY + offsetY;
                position.z.seisu = origZ + offsetZ;

                if (Plugin.Config != null && Plugin.Config.LogBattlePositions.Value)
                {
                    string preset = Plugin.Config?.S2BattlePositionPreset?.Value ?? "wide";
                    Plugin.Log.LogInfo($"[BattlePositionPatch] Preset '{preset}' Slot {slot} (CharaID {charaID}): ({origX}, {origY}, {origZ}) -> ({position.x.seisu}, {position.y.seisu}, {position.z.seisu}) [Offset: ({offsetX}, {offsetY}, {offsetZ})]");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[BattlePositionPatch] Prefix error: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), "PlayerInit")]
    public static class BattleManagerPlayerInitPatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD2::BattleManager __instance)
        {
            try
            {
                if (Plugin.Config == null || !Plugin.Config.LogBattlePositions.Value)
                    return;

                var battleWork = GSD2::BATTLE_WORK.Instance;
                if (battleWork == null || battleWork.b_chara == null)
                {
                    Plugin.Log.LogWarning("[BattlePositionPatch:PlayerInit] BATTLE_WORK or b_chara array is null.");
                    return;
                }

                string preset = Plugin.Config?.S2BattlePositionPreset?.Value ?? "wide";
                bool enabled = Plugin.Config != null && Plugin.Config.EnableBattlePositionAdjustments.Value;

                Plugin.Log.LogInfo($"=================== [BATTLE POSITION REPORT (GSD2)] ===================");
                Plugin.Log.LogInfo($"Adjustment Enabled: {enabled}, Preset: '{preset}'");

                for (int i = 0; i < battleWork.b_chara.Count; i++)
                {
                    var chara = battleWork.b_chara[i];
                    if (chara == null) continue;

                    int slot = chara.chara_no;
                    if (slot < 0 || slot >= battleWork.player_kazu) continue;

                    string posName = slot switch
                    {
                        0 => "Front-Top   ",
                        1 => "Front-Middle",
                        2 => "Front-Bottom",
                        3 => "Back-Top    ",
                        4 => "Back-Middle ",
                        5 => "Back-Bottom ",
                        _ => "Unknown     "
                    };

                    GetOffsetsForSlot(slot, out int offX, out int offY, out int offZ);

                    string homeStr = "N/A";
                    string cposStr = "N/A";
                    string animeStr = "N/A";

                    if (chara.action_work != null)
                    {
                        var home = chara.action_work.home;
                        if (home?.x != null && home?.y != null && home?.z != null)
                            homeStr = $"({home.x.seisu}, {home.y.seisu}, {home.z.seisu})";

                        var cpos = chara.action_work.cpos;
                        if (cpos?.x != null && cpos?.y != null && cpos?.z != null)
                            cposStr = $"({cpos.x.seisu}, {cpos.y.seisu}, {cpos.z.seisu})";
                    }

                    if (chara.anime_xyz != null)
                    {
                        var animPos = chara.anime_xyz.position;
                        animeStr = $"({animPos.vx}, {animPos.vy}, {animPos.vz})";
                    }

                    Plugin.Log.LogInfo($"[BATTLE POS] Slot {slot} [{posName}] (CharaID: {chara.chara_id}) | Home: {homeStr} | Cpos: {cposStr} | AnimeXYZ: {animeStr} | Offset: ({offX}, {offY}, {offZ})");
                }
                Plugin.Log.LogInfo($"=======================================================================");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[BattlePositionPatch:PlayerInit] Postfix report error: {ex}");
            }
        }
    }
}
