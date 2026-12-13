extern alias GSD2;

using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PKCore.Patches;

/// <summary>
/// Removes the 1-time-per-battle use limit on certain command runes in battle for Suikoden 2 (GSD2):
/// - Meg / Gadget: Trick Rune / Gadget Rune (からくりの紋章)
/// - Millie / Bonaparte: Groundhog Rune (モグラの紋章)
/// - Shin: Spider Slay Rune (八房の紋章 / 蜘蛛斬り)
/// - Oulan: Angry Dragon Rune (怒竜の紋章 / 狂竜 / 激怒)
/// Fully configurable via BepInEx config (faospark.pkcore.cfg).
/// </summary>
public static class CommandRuneReusePatch
{
    public static bool IsLoaded { get; private set; }

    // Exact database embl_data IDs for the 4 single-use-per-battle command runes (language-independent)
    private static readonly HashSet<int> CommandRuneIndices = new()
    {
        39, // Trick / Gadget (Meg & Gadget)
        45, // Groundhog (Millie & Bonaparte)
        51, // Spider Slay (Shin)
        52  // Angry Dragon (Oulan)
    };

    private const int OulanCharaId = 46;

    public static void Initialize(Harmony harmony)
    {
        try
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[CommandRuneReusePatch] Initializing reusable command runes patch for Suikoden 2 ({CommandRuneIndices.Count} exact rune IDs)...");

            harmony.PatchAll(typeof(CommandRuneReusePatch));
            SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
            IsLoaded = true;

            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[CommandRuneReusePatch] Initialized reusable command runes patch successfully.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CommandRuneReusePatch] Failed to initialize: {ex}");
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.name.Contains("GSD2")) return;
        if (Plugin.Config != null && !Plugin.Config.RemoveCommandRuneUseLimit.Value) return;
        RefreshCommandRunes();
    }

    private static bool IsOulan(GSD2::PM_DATA pm)
    {
        if (pm == null) return false;
        try
        {
            int chano = GSD2::G2_SYS.G2_p_chano_get(pm.chara_no);
            if (chano <= 0)
                chano = pm.chara_id;
            return chano == OulanCharaId;
        }
        catch
        {
            return pm.chara_id == OulanCharaId;
        }
    }

    /// <summary>
    /// Replenishes command rune uses at battle initialization and at the start of each command turn.
    /// Replaces per-frame Update() polling.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.BattleCharaInit))]
    [HarmonyPostfix]
    public static void BattleManager_BattleCharaInit_Postfix()
    {
        if (Plugin.Config == null || !Plugin.Config.RemoveCommandRuneUseLimit.Value)
            return;
        RefreshCommandRunes();
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.init_player_command))]
    [HarmonyPostfix]
    public static void BattleManager_init_player_command_Postfix()
    {
        if (Plugin.Config == null || !Plugin.Config.RemoveCommandRuneUseLimit.Value)
            return;
        RefreshCommandRunes();
    }

    /// <summary>
    /// Refreshes special command rune selection counts and flags in memory.
    /// </summary>
    public static void RefreshCommandRunes()
    {
        try
        {
            // Replenish w_battle.tokusyu_sel_kaisu and tokusyu_sel_flag
            var kaisuArray = GSD2::w_battle.tokusyu_sel_kaisu;
            var maxKaisuArray = GSD2::w_battle.tokusyu_sel_kaisuMax;
            var flagArray = GSD2::w_battle.tokusyu_sel_flag;

            if (kaisuArray != null)
            {
                for (int i = 0; i < kaisuArray.Length; i++)
                {
                    sbyte maxCount = (maxKaisuArray != null && i < maxKaisuArray.Length && maxKaisuArray[i] > 0)
                        ? maxKaisuArray[i]
                        : (sbyte)1;

                    if (kaisuArray[i] == 0)
                    {
                        kaisuArray[i] = maxCount;
                        Plugin.Log.LogDebug($"[CommandRuneReusePatch] Replenished tokusyu_sel_kaisu[{i}] -> {maxCount}");
                    }
                }
            }

            if (flagArray != null)
            {
                for (int i = 0; i < flagArray.Length; i++)
                {
                    if (flagArray[i] == 0)
                    {
                        flagArray[i] = 1;
                        Plugin.Log.LogDebug($"[CommandRuneReusePatch] Enabled tokusyu_sel_flag[{i}] -> 1");
                    }
                }
            }

            // Also replenish C_VARIA_DAT.mp for party members who have target command runes equipped
            for (int c = 0; c < 108; c++)
            {
                try
                {
                    var varia = GSD2::G2_SYS.G2_varia_dat(c);
                    if (varia == null || varia.mon_eqp == null || varia.mp == null)
                        continue;

                    bool hasCommandRune = false;
                    for (int r = 0; r < varia.mon_eqp.Length; r++)
                    {
                        byte runeId = varia.mon_eqp[r];
                        if (runeId > 0 && CommandRuneIndices.Contains(runeId))
                        {
                            hasCommandRune = true;
                            break;
                        }
                    }

                    if (hasCommandRune)
                    {
                        for (int m = 0; m < varia.mp.Length; m++)
                        {
                            if (varia.mp[m] == 0)
                            {
                                varia.mp[m] = 1;
                                Plugin.Log.LogDebug($"[CommandRuneReusePatch] Replenished varia.mp[{m}] for character #{c}");
                            }
                        }
                    }
                }
                catch { }
            }
        }
        catch
        {
            // Ignore when not in battle
        }
    }

    // =========================================================================
    // HARMONY BATTLE INTERCEPTION HOOKS
    // =========================================================================

    /// <summary>
    /// Hook GetEmblMagicNum: If the rune is a target command rune or has 0 uses, force it to return at least 1 use.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.GetEmblMagicNum))]
    [HarmonyPostfix]
    public static void BattleManager_GetEmblMagicNum_Postfix(GSD2::BattleManager __instance, int player_no, byte embl_no, ref int __result)
    {

        if (Plugin.Config == null || !Plugin.Config.RemoveCommandRuneUseLimit.Value)
            return;

        Plugin.Log.LogDebug($"[CommandRuneReusePatch] GetEmblMagicNum(player:{player_no}, embl:{embl_no}) original result: {__result}");

        if (__result == 0)
        {
            __result = 1;
            Plugin.Log.LogDebug($"[CommandRuneReusePatch] Overrode GetEmblMagicNum(player:{player_no}, embl:{embl_no}) -> 1");
        }
    }

    /// <summary>
    /// Hook make_embl_window to replenish rune usage counts before and after the menu is displayed.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.make_embl_window))]
    [HarmonyPrefix]
    public static void BattleManager_make_embl_window_Prefix(GSD2::BattleManager __instance, int player_no)
    {

        Plugin.Log.LogDebug($"[CommandRuneReusePatch] make_embl_window Prefix - PlayerNo: {player_no}");
        RefreshCommandRunes();
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.make_embl_window))]
    [HarmonyPostfix]
    public static void BattleManager_make_embl_window_Postfix(GSD2::BattleManager __instance, int player_no)
    {

        Plugin.Log.LogDebug($"[CommandRuneReusePatch] make_embl_window Postfix - PlayerNo: {player_no}");
        RefreshCommandRunes();
    }

    /// <summary>
    /// Hook make_magic_window to replenish rune usage counts when viewing runes.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.make_magic_window))]
    [HarmonyPrefix]
    public static void BattleManager_make_magic_window_Prefix(GSD2::BattleManager __instance, int player_no)
    {

        Plugin.Log.LogDebug($"[CommandRuneReusePatch] make_magic_window Prefix - PlayerNo: {player_no}");
        RefreshCommandRunes();
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.make_magic_window))]
    [HarmonyPostfix]
    public static void BattleManager_make_magic_window_Postfix(GSD2::BattleManager __instance, int player_no)
    {

        Plugin.Log.LogDebug($"[CommandRuneReusePatch] make_magic_window Postfix - PlayerNo: {player_no}");
        RefreshCommandRunes();
    }

    /// <summary>
    /// Hook SetSelectTokusyuStepInit to ensure command rune slots are unblocked.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::w_battle), nameof(GSD2::w_battle.SetSelectTokusyuStepInit))]
    [HarmonyPostfix]
    public static void w_battle_SetSelectTokusyuStepInit_Postfix()
    {

        Plugin.Log.LogDebug("[CommandRuneReusePatch] w_battle.SetSelectTokusyuStepInit Postfix fired.");
        RefreshCommandRunes();
    }

    /// <summary>
    /// Hook SelectTokusyuStepInit to keep command rune options selectable.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::w_battle), nameof(GSD2::w_battle.SelectTokusyuStepInit))]
    [HarmonyPostfix]
    public static void w_battle_SelectTokusyuStepInit_Postfix()
    {

        Plugin.Log.LogDebug("[CommandRuneReusePatch] w_battle.SelectTokusyuStepInit Postfix fired.");
        RefreshCommandRunes();
    }

    /// <summary>
    /// Hook PM_DATA.SpecialCanCheck so special command runes are always considered available.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::PM_DATA), nameof(GSD2::PM_DATA.SpecialCanCheck))]
    [HarmonyPostfix]
    public static void PM_DATA_SpecialCanCheck_Postfix(GSD2::PM_DATA __instance, ref bool __result)
    {

        if (Plugin.Config != null && Plugin.Config.RemoveCommandRuneUseLimit.Value)
        {
            Plugin.Log.LogDebug($"[CommandRuneReusePatch] PM_DATA.SpecialCanCheck for chara_no {__instance?.chara_no} (Original: {__result}) -> forcing True.");
            __result = true;
        }
    }

    /// <summary>
    /// Hook PM_DATA.StatusCheck so Fury check (0x20) returns non-zero (1) for Oulan if AlwaysAvailableAngryDragon is enabled.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::PM_DATA), nameof(GSD2::PM_DATA.StatusCheck))]
    [HarmonyPostfix]
    public static void PM_DATA_StatusCheck_Postfix(GSD2::PM_DATA __instance, uint status, ref int __result)
    {

        if (Plugin.Config == null || !Plugin.Config.AlwaysAvailableAngryDragon.Value)
            return;

        // Status bit 0x20 = Fury / Ikari (怒り)
        if ((status & 0x20u) != 0 && IsOulan(__instance))
        {
            Plugin.Log.LogDebug($"[CommandRuneReusePatch] PM_DATA.StatusCheck for Oulan Fury (0x20) (Original: {__result}) -> forcing 1.");
            __result = 1;
        }
    }

    /// <summary>
    /// Hook BattlePlayerCharacter.CalcIkariEnd so Oulan's Fury does not expire if AlwaysAvailableAngryDragon is enabled.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.CalcIkariEnd))]
    [HarmonyPostfix]
    public static void BattlePlayerCharacter_CalcIkariEnd_Postfix(GSD2::BattlePlayerCharacter __instance, ref int __result)
    {

        if (Plugin.Config == null || !Plugin.Config.AlwaysAvailableAngryDragon.Value)
            return;

        try
        {
            if (__instance != null)
            {
                Plugin.Log.LogDebug("[CommandRuneReusePatch] BattlePlayerCharacter.CalcIkariEnd: Restoring IkariVal to 100.");
                __instance.SetIkariVal(100);
            }
        }
        catch
        {
            // Ignore
        }
    }

    /// <summary>
    /// Hook BattlePlayerCharacter.PlayerStatusClear to prevent clearing the Fury status bit (0x20).
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.PlayerStatusClear))]
    [HarmonyPrefix]
    public static bool BattlePlayerCharacter_PlayerStatusClear_Prefix(GSD2::BattlePlayerCharacter __instance, ref ushort status)
    {

        if (Plugin.Config == null || !Plugin.Config.AlwaysAvailableAngryDragon.Value)
            return true;

        // If trying to clear Fury (0x20), strip it out so Fury is retained
        if ((status & 0x20) != 0)
        {
            Plugin.Log.LogDebug("[CommandRuneReusePatch] Prevented clearing Fury status bit (0x20) in PlayerStatusClear.");
            status = (ushort)(status & ~0x20);
            if (status == 0)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Hook BattlePlayerCharacter.PlayerStatusCheck so Fury check (0x20) always returns true for Oulan at battle start and during battle.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.PlayerStatusCheck))]
    [HarmonyPostfix]
    public static void BattlePlayerCharacter_PlayerStatusCheck_Postfix(GSD2::BattlePlayerCharacter __instance, ushort status, ref bool __result)
    {

        if (Plugin.Config == null || !Plugin.Config.AlwaysAvailableAngryDragon.Value)
            return;

        if ((status & 0x20) != 0 && IsOulan(__instance))
        {
            __result = true;
            try
            {
                __instance.SetIkariVal(100);
            }
            catch { }
        }
    }
}
