extern alias GSD1;
extern alias GSD2;

using HarmonyLib;
using System;
using System.Collections.Generic;

namespace PKCore.Patches
{
    /// <summary>
    /// Adjusts Suikoden I &amp; II random encounter formation selection:
    /// - Increased: 75% chance to pick a 5-6 enemy formation when the current area has one.
    /// - Highest: always picks from the largest enemy count available in the current area's pool.
    /// Scripted, event, and boss battles are never modified.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::BattleManager), "BattleDataSetup")]
    public static class S2LargeEncounterPatch
    {
        private const int IncreasedChancePercent = 75;
        private static readonly Random _rng = new();

        internal static bool TryChooseFormationIndex(
            int poolCount,
            Func<int, int> getMonsterCount,
            S2LargeEncounterMode mode,
            out int chosenZeroBased)
        {
            chosenZeroBased = 0;

            if (poolCount <= 0)
                return false;

            var candidateIndices = new List<int>(poolCount);

            if (mode == S2LargeEncounterMode.Highest)
            {
                int maxCount = 0;
                for (int i = 0; i < poolCount; i++)
                {
                    int count = getMonsterCount(i);
                    if (count <= 0)
                        continue;

                    if (count > maxCount)
                    {
                        maxCount = count;
                        candidateIndices.Clear();
                        candidateIndices.Add(i);
                    }
                    else if (count == maxCount)
                    {
                        candidateIndices.Add(i);
                    }
                }

                if (candidateIndices.Count == 0)
                    return false;
            }
            else
            {
                for (int i = 0; i < poolCount; i++)
                {
                    if (getMonsterCount(i) >= 5)
                    {
                        candidateIndices.Add(i);
                    }
                }

                if (candidateIndices.Count == 0)
                    return false;

                if (_rng.Next(100) >= IncreasedChancePercent)
                    return false;
            }

            chosenZeroBased = candidateIndices[_rng.Next(candidateIndices.Count)];
            return true;
        }

        internal static bool TryPickS2Formation(GSD2::BATTLE_DATA battleData, S2LargeEncounterMode mode, out byte oneBased)
        {
            oneBased = 0;

            var parties = battleData?.monster_party;
            if (parties == null || parties.Length == 0)
                return false;

            // OldSrcBase.get_rand_maxlimit(nMax) calls UnityEngine.Random.Range(0, nMax + 1),
            // which is inclusive of nMax, so vanilla picks from all [0, poolCount) entries.
            int poolCount = parties.Length;
            if (battleData.monster_party_num > 0 && battleData.monster_party_num < poolCount)
                poolCount = (int)battleData.monster_party_num;

            if (!TryChooseFormationIndex(poolCount, i => parties[i]?.monster_kazu ?? 0, mode, out int chosenZeroBased))
                return false;

            int candidate = chosenZeroBased + 1;
            if (candidate > byte.MaxValue)
                return false;

            oneBased = (byte)candidate;
            return true;
        }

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

                // para[0] > 0 means an explicit 1-based formation index (scripted/event/boss battle,
                // or a random encounter already upgraded by BattleStrCheck postfix).
                if (sysWork.para[0] != 0)
                    return;

                if (!TryPickS2Formation(sysWork.battle_data, mode, out byte oneBased))
                    return;

                sysWork.para[0] = oneBased;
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

    /// <summary>
    /// Suikoden II: EVENTCON.BattleStrCheck (called by EventBatlleCheck when the party carries
    /// Champion's Rune / item flag 0x40) pre-selects a random formation and writes it to
    /// sys_work.para[0] before BattleManager.BattleDataSetup runs. Upgrade that selection here
    /// whenever the encounter is not suppressed (__result == 0).
    /// </summary>
    [HarmonyPatch(typeof(GSD2::EVENTCON), nameof(GSD2::EVENTCON.BattleStrCheck))]
    public static class S2BattleStrCheckLargeEncounterPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int __result)
        {
            if (__result != 0)
                return;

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

                if (!S2LargeEncounterPatch.TryPickS2Formation(sysWork.battle_data, mode, out byte oneBased))
                    return;

                sysWork.para[0] = oneBased;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2BattleStrCheckLargeEncounterPatch] Postfix error: {ex}");
            }
        }
    }

    /// <summary>
    /// Suikoden I: Fmain_c.oujya_monsho_chk is called for all random encounters
    /// (Village_c.v_wanderingMonsterChk, Fmain_c.f_wanderingMonsterChk, and Fmain_c.fieldMain).
    /// It writes the 0-based monster_party index to game_work.war_no and returns 1 when the
    /// encounter proceeds (0 when suppressed by Champion's Rune).
    /// </summary>
    [HarmonyPatch(typeof(GSD1::Fmain_c), nameof(GSD1::Fmain_c.oujya_monsho_chk))]
    public static class S1LargeEncounterPatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD1::VIL_BATTLE vil_data, int __result)
        {
            if (__result == 0)
                return;

            try
            {
                if (!GameDetection.IsGSD1())
                    return;

                var mode = Plugin.Config?.S2LargeEncounterMode?.Value ?? S2LargeEncounterMode.Normal;
                if (mode == S2LargeEncounterMode.Normal)
                    return;

                var parties = vil_data?.monster_party;
                if (parties == null || parties.Length == 0)
                    return;

                var gameWork = GSD1::OldSrcBase.game_work;
                if (gameWork == null)
                    return;

                if (!S2LargeEncounterPatch.TryChooseFormationIndex(
                        parties.Length,
                        i => parties[i]?.monster_kazu ?? 0,
                        mode,
                        out int chosenZeroBased))
                {
                    return;
                }

                gameWork.war_no = chosenZeroBased;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1LargeEncounterPatch] Postfix error: {ex}");
            }
        }
    }
}
