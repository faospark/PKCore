extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PKCore.Patches;

/// <summary>
/// Suikoden II female combatant boost (single unified feature):
///  1. Nanami's growth is brought to par with Riou (POW type 6, HP type 5).
///  2. All female combatants (incl. Mikumiku and Rulodia) gain +1 HP growth type (cap 8) and a
///     minimum DEF growth type of 4 (at least on par with the male average).
///  3. Already-recruited women on existing saves are self-corrected: stats/max HP below the new
///     growth curve's expected values for their level are raised (never lowered).
/// Growth changes go through C_KOTEI_DAT.seicyo_type, like S2LowTierStatGrowthPatch.
/// </summary>
public static class S2FemaleCombatantPatch
{
    private const int NanamiId = 18;
    private const int MikumikuId = 76;
    private const int BaseHp = 16;   // conservative Lv1 base (floor never overshoots)
    private const int BasePara = 12;  // conservative Lv1 base for all 7 stats

    // Vanilla nibbles: POW, MAG, DEF, MDF, TEC, SPD, LUK, HP
    private static readonly Dictionary<int, byte[]> VanillaFemale = new()
    {
        [4]  = new byte[] { 2, 6, 2, 4, 5, 2, 8, 3 },   // Viki
        [8]  = new byte[] { 3, 6, 3, 5, 4, 4, 5, 4 },   // Tengaar
        [12] = new byte[] { 6, 3, 4, 4, 6, 6, 5, 5 },   // Valeria
        [14] = new byte[] { 4, 4, 4, 6, 6, 5, 4, 4 },   // Lorelai
        [17] = new byte[] { 5, 3, 4, 4, 6, 5, 4, 4 },   // Tomo
        [18] = new byte[] { 4, 3, 4, 5, 6, 7, 5, 3 },   // Nanami
        [19] = new byte[] { 4, 4, 4, 5, 5, 5, 5, 4 },   // Eilie
        [20] = new byte[] { 3, 6, 3, 6, 4, 4, 4, 3 },   // Rina
        [23] = new byte[] { 5, 2, 6, 3, 5, 3, 4, 5 },   // Hanna
        [24] = new byte[] { 2, 4, 3, 6, 3, 4, 7, 3 },   // Millie
        [25] = new byte[] { 4, 4, 3, 4, 4, 4, 5, 4 },   // Karen
        [39] = new byte[] { 5, 4, 4, 5, 6, 5, 4, 5 },   // Anita
        [41] = new byte[] { 3, 3, 3, 5, 5, 4, 7, 3 },   // Meg
        [43] = new byte[] { 4, 3, 4, 4, 5, 6, 6, 4 },   // Ayda
        [45] = new byte[] { 4, 6, 3, 5, 4, 5, 2, 4 },   // Sierra
        [46] = new byte[] { 5, 1, 7, 7, 4, 3, 1, 7 },   // Oulan
        [55] = new byte[] { 4, 5, 4, 6, 3, 4, 4, 4 },   // Nina
        [57] = new byte[] { 3, 4, 3, 4, 4, 4, 5, 4 },   // Yoshino
        [60] = new byte[] { 5, 3, 4, 4, 4, 4, 5, 5 },   // Lo Wen
        [68] = new byte[] { 5, 3, 4, 4, 6, 6, 6, 4 },   // Wakaba
        [73] = new byte[] { 4, 3, 3, 5, 6, 8, 5, 4 },   // Kasumi
        [74] = new byte[] { 5, 3, 5, 3, 3, 2, 4, 15 },  // Rulodia
        [76] = new byte[] { 2, 2, 2, 2, 3, 7, 3, 2 },   // Mikumiku
    };

    // Mikumiku's curve when EnhanceLowTierStatGrowth is also enabled (see S2LowTierStatGrowthPatch)
    private static readonly byte[] MikumikuLowTier = { 5, 3, 4, 4, 5, 8, 5, 5 };

    private static readonly byte[] NanamiTarget = { 6, 3, 4, 5, 6, 7, 5, 5 };

    private static bool IsEnabled => Plugin.Config?.EnhanceFemaleCombatants?.Value == true;

    public static void Initialize(Harmony harmony)
    {
        try
        {
            harmony.PatchAll(typeof(G2KoteiDatPatch));
            harmony.PatchAll(typeof(BattleCharaInitFemalePatch));
            harmony.PatchAll(typeof(BoNewGameSetFemalePatch));

            SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
            MACHICON_OnMapInitPatch.OnMapChangedEvent += SyncAll;

            if (Plugin.Config?.EnhanceFemaleCombatants != null)
                Plugin.Config.EnhanceFemaleCombatants.SettingChanged += (_, _) => SyncAll();

            if (Plugin.Config?.DetailedLogs?.Value == true)
                Plugin.Log.LogInfo($"[S2FemaleCombatantPatch] Initialized for {VanillaFemale.Count} characters (event-driven, zero polling).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2FemaleCombatantPatch] Failed to initialize: {ex}");
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.name.Contains("GSD2")) return;
        SyncAll();
    }

    private static byte[] ComputeNibbles(int id)
    {
        if (!IsEnabled)
        {
            if (id == MikumikuId && Plugin.Config?.EnhanceLowTierStatGrowth?.Value == true)
                return (byte[])MikumikuLowTier.Clone();
            return (byte[])VanillaFemale[id].Clone();
        }

        byte[] n = (byte[])(id == MikumikuId && Plugin.Config?.EnhanceLowTierStatGrowth?.Value == true
            ? MikumikuLowTier
            : VanillaFemale[id]).Clone();

        if (n[2] < 4) n[2] = 4;               // DEF: at least on par with the male average
        if (n[7] < 8) n[7] = (byte)(n[7] + 1); // HP: +1 growth type (types > 8 are special, left alone)

        if (id == NanamiId)
        {
            n[0] = NanamiTarget[0]; // POW on par with Riou
            if (n[7] < NanamiTarget[7]) n[7] = NanamiTarget[7]; // HP on par with Riou
        }

        return n;
    }

    private static void Apply(int id, GSD2::C_KOTEI_DAT kotei)
    {
        var seicyo = kotei?.seicyo_type;
        if (seicyo == null || seicyo.Length < 4 || !VanillaFemale.ContainsKey(id))
            return;

        byte[] n = ComputeNibbles(id);
        byte[] packed =
        {
            (byte)((n[0] << 4) | (n[1] & 0x0F)),
            (byte)((n[2] << 4) | (n[3] & 0x0F)),
            (byte)((n[4] << 4) | (n[5] & 0x0F)),
            (byte)((n[6] << 4) | (n[7] & 0x0F)),
        };

        for (int i = 0; i < 4; i++)
        {
            if (seicyo[i] != packed[i])
                seicyo[i] = packed[i];
        }
    }

    private static void SyncAll()
    {
        try
        {
            var koteiArr = GSD2::OldSrcBase.game_work?.chara_data?.c_kotei_dat;
            if (koteiArr == null)
                return;

            var variaArr = GSD2::OldSrcBase.game_work?.chara_data?.c_varia_dat;

            foreach (int id in VanillaFemale.Keys)
            {
                if (id >= koteiArr.Length)
                    continue;

                Apply(id, koteiArr[id]);

                if (IsEnabled && variaArr != null && id < variaArr.Length && variaArr[id] != null)
                    RecalculateIfRecruited(id, variaArr[id]);
            }
        }
        catch (Exception ex)
        {
            if (Plugin.Config?.DetailedLogs?.Value == true)
                Plugin.Log.LogWarning($"[S2FemaleCombatantPatch] SyncAll error: {ex.Message}");
        }
    }

    /// <summary>
    /// Self-correction for recruited women: computes the expected stats/max HP at the current level
    /// on the new curve and raises anything below it. Idempotent and never lowers values.
    /// </summary>
    private static void RecalculateIfRecruited(int id, GSD2::C_VARIA_DAT varia)
    {
        if (varia.level <= 1 || GSD2::G2_SYS.G2_cha_flag(2, id) != 1)
            return;

        var para = varia.para;
        var hpTable = GSD2::G2_LEVEL.hp_up_table;
        var statTable = GSD2::G2_LEVEL.noryoku_up_table;
        if (para == null || para.Length < 7 || hpTable == null || hpTable.Length < 48
            || statTable == null || statTable.Length < 49)
            return;

        byte[] n = ComputeNibbles(id);
        int level = Math.Min((int)varia.level, 99);
        double expHp = BaseHp;
        var exp = new double[7];
        for (int pk = 0; pk < 7; pk++) exp[pk] = BasePara;

        for (int lv = 2; lv <= level; lv++)
        {
            int bracket = lv < 20 ? 0 : (lv < 60 ? 1 : 2);
            expHp += (hpTable[n[7] * 3 + bracket] + 128.0) / 256.0;
            for (int pk = 0; pk < 7; pk++)
            {
                int idx = GSD2::G2_LEVEL.GetParaSeicyoIndex(lv, n[pk]);
                if (idx >= 0 && idx < statTable.Length)
                    exp[pk] += statTable[idx] / 256.0;
            }
        }

        bool upgraded = false;
        ushort targetHp = (ushort)Math.Clamp((int)Math.Round(expHp), 1, 999);
        if (varia.max_hp < targetHp)
        {
            int gain = targetHp - varia.max_hp;
            varia.max_hp = targetHp;
            varia.now_hp = (ushort)Math.Min(varia.max_hp, varia.now_hp + gain); // not a full heal
            upgraded = true;
        }

        for (int pk = 0; pk < 7; pk++)
        {
            byte target = (byte)Math.Clamp((int)Math.Round(exp[pk]), 1, 255);
            if (para[pk] < target)
            {
                para[pk] = target;
                upgraded = true;
            }
        }

        if (upgraded)
            Plugin.Log.LogInfo($"[S2FemaleCombatantPatch] Corrected stats for id {id} (Lv.{level}): HP {varia.max_hp}, [{para[0]},{para[1]},{para[2]},{para[3]},{para[4]},{para[5]},{para[6]}]");
    }

    [HarmonyPatch(typeof(GSD2::G2_SYS), nameof(GSD2::G2_SYS.G2_kotei_dat))]
    private static class G2KoteiDatPatch
    {
        [HarmonyPriority(Priority.Last)]
        [HarmonyPostfix]
        public static void Postfix(int chano, GSD2::C_KOTEI_DAT __result)
        {
            if (__result == null || !IsEnabled)
                return;

            Apply(chano, __result);
        }
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.BattleCharaInit))]
    private static class BattleCharaInitFemalePatch
    {
        [HarmonyPostfix]
        public static void Postfix() => SyncAll();
    }

    [HarmonyPatch(typeof(GSD2::BootProgram), nameof(GSD2::BootProgram.BoNewGameSet))]
    private static class BoNewGameSetFemalePatch
    {
        [HarmonyPostfix]
        public static void Postfix() => SyncAll();
    }
}
