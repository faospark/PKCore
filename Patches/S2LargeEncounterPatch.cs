extern alias GSD2;

using HarmonyLib;
using System;
using System.Collections.Generic;

namespace PKCore.Patches
{
    /// <summary>
    /// Adjusts Suikoden II random encounter formation selection to favor or guarantee
    /// 5-6 enemy formations when the current area's encounter table contains them.
    /// Scripted, event, and boss battles (where sys_work.para[0] != 0) are never modified.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "BattleDataSetup")]
    public static class S2LargeEncounterPatch
    {
        private const int IncreasedChancePercent = 75;
        private static readonly Random _rng = new();

        [HarmonyPrefix]
        public static void BattleDataSetup_Prefix(out bool __state)
        {
            __state = false;

            try
            {
                if (!GameDetection.IsGSD2())
                    return;

                var mode = Plugin.Config?.S2LargeEncounterMode?.Value ?? S2LargeEncounterMode.Normal;
                if (mode == S2LargeEncounterMode.Normal)
                    return;

                var sysWork = GSD2::OldSrcBase.sys_work;
                if (sysWork == null || sysWork.para == null || sysWork.para.Length == 0)
                    return;

                // para[0] > 0 means a scripted/event/boss battle with an explicit 1-based formation index.
                // Only modify random encounters (para[0] == 0).
                if (sysWork.para[0] != 0)
                    return;

                var battleData = sysWork.battle_data;
                var parties = battleData?.monster_party;
                if (parties == null || parties.Length == 0)
                    return;

                // Match vanilla BattleDataSetup random pool: indices [0, Length - 1) when Length > 1.
                int poolCount = parties.Length > 1 ? parties.Length - 1 : parties.Length;
                var largeIndices = new List<int>(poolCount);

                for (int i = 0; i < poolCount; i++)
                {
                    var party = parties[i];
                    if (party != null && party.monster_kazu >= 5)
                    {
                        largeIndices.Add(i);
                    }
                }

                if (largeIndices.Count == 0)
                    return;

                if (mode == S2LargeEncounterMode.Increased && _rng.Next(100) >= IncreasedChancePercent)
                    return;

                int chosenZeroBased = largeIndices[_rng.Next(largeIndices.Count)];
                int oneBased = chosenZeroBased + 1;
                if (oneBased > byte.MaxValue)
                    return;

                sysWork.para[0] = (byte)oneBased;
                __state = true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2LargeEncounterPatch] Prefix error: {ex}");
            }
        }

        [HarmonyPostfix]
        public static void BattleDataSetup_Postfix(bool __state)
        {
            if (!__state)
                return;

            try
            {
                var sysWork = GSD2::OldSrcBase.sys_work;
                if (sysWork != null && sysWork.para != null && sysWork.para.Length > 0)
                {
                    sysWork.para[0] = 0;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2LargeEncounterPatch] Postfix error: {ex}");
            }
        }
    }
}
