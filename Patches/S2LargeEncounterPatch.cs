extern alias GSD2;

using HarmonyLib;
using System;
using System.Collections.Generic;

namespace PKCore.Patches
{
    /// <summary>
    /// Adjusts Suikoden II random encounter formation selection:
    /// - Increased: 75% chance to pick a 5-6 enemy formation when the current area has one.
    /// - Highest: always picks from the largest enemy count available in the current area's pool.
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
                var candidateIndices = new List<int>(poolCount);

                if (mode == S2LargeEncounterMode.Highest)
                {
                    int maxCount = 0;
                    for (int i = 0; i < poolCount; i++)
                    {
                        var party = parties[i];
                        if (party == null || party.monster_kazu <= 0)
                            continue;

                        if (party.monster_kazu > maxCount)
                        {
                            maxCount = party.monster_kazu;
                            candidateIndices.Clear();
                            candidateIndices.Add(i);
                        }
                        else if (party.monster_kazu == maxCount)
                        {
                            candidateIndices.Add(i);
                        }
                    }

                    if (candidateIndices.Count == 0)
                        return;
                }
                else
                {
                    for (int i = 0; i < poolCount; i++)
                    {
                        var party = parties[i];
                        if (party != null && party.monster_kazu >= 5)
                        {
                            candidateIndices.Add(i);
                        }
                    }

                    if (candidateIndices.Count == 0)
                        return;

                    if (_rng.Next(100) >= IncreasedChancePercent)
                        return;
                }

                int chosenZeroBased = candidateIndices[_rng.Next(candidateIndices.Count)];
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
