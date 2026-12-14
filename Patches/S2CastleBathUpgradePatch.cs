extern alias GSD2;

using System;
using HarmonyLib;
using GSD2;

namespace PKCore.Patches;

/// <summary>
/// Independent Castle Bathhouse Upgrade (Suikoden II):
/// In vanilla Suikoden II, EventOverlayClass.f_main.FuroDataRead sets fw.select_furo_num
/// (available bath styles: 1=Regular, 2=Marble, 3=Rock, 4=Jungle/Cypress, 5=Secret 5th bath)
/// directly from game_data.base_lv, which is gated on human Stars of Destiny only and story flags.
///
/// This patch hooks FuroDataRead with a Prefix/Postfix:
/// 1. Counts ALL recruited characters (IDs 1..125 via G2_SYS.G2_cha_flag(2, id) == 1),
///    including non-Stars (monsters 74..84, flying squirrels, Boris, McDohl, etc.).
/// 2. Computes the bath tier using the standard thresholds (32 -> Lv2, 63 -> Lv3, 101 -> Lv4),
///    never downgrading below the actual game_data.base_lv.
/// 3. Temporarily sets game_data.base_lv to the computed bath tier for the duration of FuroDataRead
///    so native logic sets fw.select_furo_num and increments game_data.furo_info[1] (the 21-visit
///    counter for the 5th secret bath once Lv4 is reached), then restores game_data.base_lv in Postfix.
/// </summary>
[HarmonyPatch(typeof(GSD2::EventOverlayClass.f_main), "FuroDataRead")]
public static class S2CastleBathUpgradePatch
{
    public struct PatchState
    {
        public bool Swapped;
        public byte OriginalBaseLv;
    }

    [HarmonyPrefix]
    public static void Prefix(ref PatchState __state)
    {
        if (!Plugin.Config.EnableIndependentBathUpgrade.Value) return;

        var gd = GSD2::OldSrcBase.game_work?.game_data;
        if (gd == null) return;

        int totalRecruits = GetAllRecruitCount();
        byte bathTier = totalRecruits >= 101 ? (byte)4
            : totalRecruits >= 63 ? (byte)3
            : totalRecruits >= 32 ? (byte)2
            : (byte)1;

        byte originalLv = gd.base_lv;
        if (bathTier > originalLv)
        {
            __state.Swapped = true;
            __state.OriginalBaseLv = originalLv;
            gd.base_lv = bathTier;

            if (Plugin.Config.DetailedLogs.Value)
            {
                Plugin.Log.LogInfo($"[S2CastleBathUpgrade] Independent bath tier {bathTier} applied (Total recruits incl. non-Stars: {totalRecruits}, actual Castle base_lv: {originalLv}).");
            }
        }
    }

    [HarmonyPostfix]
    public static void Postfix(PatchState __state)
    {
        if (!__state.Swapped) return;

        var gd = GSD2::OldSrcBase.game_work?.game_data;
        if (gd != null)
        {
            gd.base_lv = __state.OriginalBaseLv;
        }
    }

    /// <summary>
    /// Counts all recruited characters across IDs 1..125, including non-Stars
    /// (monsters 74..84, flying squirrels, Boris 122, Pilika 123, McDohl 124, Gremio 125).
    /// </summary>
    private static int GetAllRecruitCount()
    {
        int count = 0;
        for (int id = 1; id <= 125; id++)
        {
            if (GSD2::G2_SYS.G2_cha_flag(2, id) == 1)
            {
                count++;
            }
        }
        return count;
    }
}
