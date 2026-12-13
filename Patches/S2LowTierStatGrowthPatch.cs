extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PKCore.Patches;

/// <summary>
/// Improves stat and HP growth curves (C_KOTEI_DAT.seicyo_type) for Suikoden II's 10 weakest
/// combat characters: Chuchara, Tuta, the 5 Flying Squirrels (Mukumuku, Makumaku, Mikumiku,
/// Mekumeku, Mokumoku), Hai Yo, Hoi, and Gabocha.
///
/// Also fixes Konami's vanilla Lv 80+ off-by-3 index bug for growth type 14 in G2_LEVEL
/// (index 45 -> 48 where noryoku_up_table[48] == 2560), and automatically recalculates +
/// self-heals already-recruited characters on existing saves without ever lowering stats
/// boosted by Stat Stones or lucky RNG.
/// </summary>
public static class S2LowTierStatGrowthPatch
{
    private sealed class GrowthProfile
    {
        public int CharaId { get; }
        public string Name { get; }
        public byte[] NewSeicyo { get; } // 8 nibbles: POW, MAG, DEF, MDF, TEC, SPD, LUK, HP
        public int BaseHp { get; }
        public int[] BasePara { get; }   // 7 Lv1 base stats: POW, MAG, DEF, MDF, TEC, SPD, LUK

        public GrowthProfile(int charaId, string name, byte[] newSeicyo, int baseHp, int[] basePara)
        {
            CharaId = charaId;
            Name = name;
            NewSeicyo = newSeicyo;
            BaseHp = baseHp;
            BasePara = basePara;
        }

        public byte[] PackSeicyoBytes()
        {
            return new byte[]
            {
                (byte)((NewSeicyo[0] << 4) | (NewSeicyo[1] & 0x0F)),
                (byte)((NewSeicyo[2] << 4) | (NewSeicyo[3] & 0x0F)),
                (byte)((NewSeicyo[4] << 4) | (NewSeicyo[5] & 0x0F)),
                (byte)((NewSeicyo[6] << 4) | (NewSeicyo[7] & 0x0F)),
            };
        }
    }

    // Order of seicyo nibbles: POW, MAG, DEF, MDF, TEC, SPD, LUK, HP
    private static readonly Dictionary<int, GrowthProfile> Profiles = new()
    {
        // Chuchara (ID 79): Solid Kraken Bruiser (0 armor, 1 rune) — Lv60 ~720 HP, Sum 995
        [79] = new GrowthProfile(79, "Chuchara", new byte[] { 6, 3, 6, 4, 5, 5, 6, 7 }, 6,  new[] { 10, 11, 13, 11, 13, 12, 13 }),
        // Tuta (ID 22): Resilient Field Medic / Support — Lv60 ~546 HP, Sum 981
        [22] = new GrowthProfile(22, "Tuta",     new byte[] { 4, 5, 4, 5, 4, 6, 6, 4 }, 10, new[] { 11, 11, 11, 12, 12, 13, 13 }),
        // Mukumuku (ID 48): Balanced Hero Squirrel (0 armor) — Lv60 ~614 HP, Sum 998
        [48] = new GrowthProfile(48, "Mukumuku", new byte[] { 5, 4, 5, 5, 5, 6, 5, 5 }, 13, new[] { 12, 11, 11, 12, 12, 13, 12 }),
        // Makumaku (ID 75): Mage / Support Squirrel (0 armor) — Lv60 ~546 HP, Sum 961
        [75] = new GrowthProfile(75, "Makumaku", new byte[] { 3, 6, 4, 6, 4, 6, 4, 4 }, 10, new[] { 11, 12, 11, 12, 12, 13, 12 }),
        // Mikumiku (ID 76): Speedster / Crit Squirrel (0 armor) — Lv60 ~614 HP, Sum 981
        [76] = new GrowthProfile(76, "Mikumiku", new byte[] { 5, 3, 4, 4, 5, 8, 5, 5 }, 13, new[] { 11, 11, 11, 11, 12, 14, 12 }),
        // Mekumeku (ID 77): Lucky / Dodge Squirrel (0 armor) — Lv60 ~614 HP, Sum 978
        [77] = new GrowthProfile(77, "Mekumeku", new byte[] { 5, 3, 5, 4, 5, 5, 7, 5 }, 13, new[] { 12, 11, 11, 11, 12, 12, 13 }),
        // Mokumoku (ID 78): Tank / Bruiser Squirrel (0 armor) — Lv60 ~678 HP, Sum 925
        [78] = new GrowthProfile(78, "Mokumoku", new byte[] { 6, 2, 6, 5, 4, 4, 4, 6 }, 20, new[] { 12, 11, 12, 12, 11, 12, 12 }),
        // Hai Yo (ID 66): Master Chef All-Rounder — Lv60 ~621 HP, Sum 965
        [66] = new GrowthProfile(66, "Hai Yo",   new byte[] { 5, 4, 5, 4, 5, 5, 5, 5 }, 20, new[] { 12, 12, 12, 12, 12, 12, 12 }),
        // Hoi (ID 71): Lucky Trickster — Lv60 ~617 HP, Sum 999
        [71] = new GrowthProfile(71, "Hoi",      new byte[] { 5, 3, 4, 3, 6, 6, 8, 5 }, 16, new[] { 12, 11, 12, 11, 13, 13, 14 }),
        // Gabocha (ID 29): Kobold Sharpshooter — Lv60 ~617 HP, Sum 1000
        [29] = new GrowthProfile(29, "Gabocha",  new byte[] { 5, 3, 4, 4, 7, 6, 6, 5 }, 16, new[] { 12, 12, 12, 12, 13, 13, 13 }),
    };

    private static readonly Dictionary<int, byte[]> OriginalSeicyoBytes = new();

    public static void Initialize(Harmony harmony)
    {
        try
        {
            harmony.PatchAll(typeof(G2KoteiDatPatch));
            harmony.PatchAll(typeof(GetParaSeicyoIndexPatch));
            harmony.PatchAll(typeof(G2ParaIncreasePatch));
            harmony.PatchAll(typeof(BattleCharaInitStatPatch));
            harmony.PatchAll(typeof(BoNewGameSetStatPatch));

            SceneManager.sceneLoaded += (UnityEngine.Events.UnityAction<Scene, LoadSceneMode>)OnSceneLoaded;
            MACHICON_OnMapInitPatch.OnMapChangedEvent += () => SyncAll(force: false);

            if (Plugin.Config?.EnhanceLowTierStatGrowth != null)
            {
                Plugin.Config.EnhanceLowTierStatGrowth.SettingChanged += (_, _) =>
                {
                    SyncAll(force: true);
                };
            }

            if (Plugin.Config?.DetailedLogs?.Value == true)
                Plugin.Log.LogInfo($"[S2LowTierStatGrowthPatch] Initialized for {Profiles.Count} characters (event-driven, zero polling).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2LowTierStatGrowthPatch] Failed to initialize: {ex}");
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.name.Contains("GSD2")) return;
        SyncAll(force: false);
    }

    private static bool IsEnabled => Plugin.Config?.EnhanceLowTierStatGrowth?.Value == true;

    private static void SyncAll(bool force)
    {
        try
        {
            var gw = GSD2::OldSrcBase.game_work;
            var cd = gw?.chara_data;
            if (cd == null)
                return;

            var koteiArr = cd.c_kotei_dat;
            var variaArr = cd.c_varia_dat;
            if (koteiArr == null)
                return;

            bool enabled = IsEnabled;

            foreach (var kvp in Profiles)
            {
                int id = kvp.Key;
                var profile = kvp.Value;

                if (id < 0 || id >= koteiArr.Length)
                    continue;

                var kotei = koteiArr[id];
                if (kotei == null)
                    continue;

                if (enabled)
                {
                    ApplyKoteiOverride(id, kotei, profile);

                    if (variaArr != null && id < variaArr.Length)
                    {
                        var varia = variaArr[id];
                        if (varia != null)
                            RecalculateAndHealIfRecruited(id, varia, profile);
                    }
                }
                else if (force)
                {
                    RestoreKoteiOriginal(id, kotei);
                }
            }
        }
        catch (Exception ex)
        {
            if (Plugin.Config?.DetailedLogs?.Value == true)
                Plugin.Log.LogWarning($"[S2LowTierStatGrowthPatch] SyncAll error: {ex.Message}");
        }
    }

    private static void ApplyKoteiOverride(int id, GSD2::C_KOTEI_DAT kotei, GrowthProfile profile)
    {
        var seicyo = kotei.seicyo_type;
        if (seicyo == null || seicyo.Length < 4)
            return;

        if (!OriginalSeicyoBytes.ContainsKey(id))
        {
            OriginalSeicyoBytes[id] = new byte[] { seicyo[0], seicyo[1], seicyo[2], seicyo[3] };
        }

        byte[] packed = profile.PackSeicyoBytes();
        for (int i = 0; i < 4; i++)
        {
            if (seicyo[i] != packed[i])
                seicyo[i] = packed[i];
        }
    }

    private static void RestoreKoteiOriginal(int id, GSD2::C_KOTEI_DAT kotei)
    {
        if (!OriginalSeicyoBytes.TryGetValue(id, out var orig))
            return;

        var seicyo = kotei.seicyo_type;
        if (seicyo == null || seicyo.Length < 4)
            return;

        for (int i = 0; i < 4; i++)
            seicyo[i] = orig[i];
    }

    /// <summary>
    /// For already-recruited characters (G2_cha_flag(2, id) == 1) with level > 1, computes their
    /// expected stats at their current level using the upgraded growth curve. Raises any stat
    /// below the new baseline (preserving Stat Stones / high RNG) and self-heals now_hp = max_hp.
    /// </summary>
    private static void RecalculateAndHealIfRecruited(int id, GSD2::C_VARIA_DAT varia, GrowthProfile profile)
    {
        if (varia.level <= 1)
            return;

        // Only recalculate & heal characters who are actually recruited
        if (GSD2::G2_SYS.G2_cha_flag(2, id) != 1)
            return;

        var para = varia.para;
        if (para == null || para.Length < 7)
            return;

        var hpTable = GSD2::G2_LEVEL.hp_up_table;
        var statTable = GSD2::G2_LEVEL.noryoku_up_table;
        if (hpTable == null || hpTable.Length < 48 || statTable == null || statTable.Length < 49)
            return;

        int level = Math.Min((int)varia.level, 99);
        double expectedHp = profile.BaseHp;
        double[] expectedPara = new double[7];
        for (int pk = 0; pk < 7; pk++)
            expectedPara[pk] = profile.BasePara[pk];

        int hpType = profile.NewSeicyo[7];
        for (int lv = 2; lv <= level; lv++)
        {
            int hpBracket = lv < 20 ? 0 : (lv < 60 ? 1 : 2);
            int hpIdx = hpType * 3 + hpBracket;
            expectedHp += (hpTable[hpIdx] + 128.0) / 256.0;

            for (int pk = 0; pk < 7; pk++)
            {
                int stType = profile.NewSeicyo[pk];
                int stIdx = GSD2::G2_LEVEL.GetParaSeicyoIndex(lv, stType);
                if (stIdx >= 0 && stIdx < statTable.Length)
                    expectedPara[pk] += statTable[stIdx] / 256.0;
            }
        }

        ushort targetMaxHp = (ushort)Math.Clamp((int)Math.Round(expectedHp), 1, 999);
        ushort oldMaxHp = varia.max_hp;
        bool upgraded = false;

        if (varia.max_hp < targetMaxHp)
        {
            varia.max_hp = targetMaxHp;
            upgraded = true;
        }

        for (int pk = 0; pk < 7; pk++)
        {
            byte targetVal = (byte)Math.Clamp((int)Math.Round(expectedPara[pk]), 1, 255);
            if (para[pk] < targetVal)
            {
                para[pk] = targetVal;
                upgraded = true;
            }
        }

        if (upgraded)
        {
            // Self-heal already-recruited character to full HP after stat recalculation
            varia.now_hp = varia.max_hp;

            try
            {
                GSD2::G2_LEVEL.UpdateMp(id);
            }
            catch
            {
                // Non-fatal if MP table isn't initialized yet
            }

            Plugin.Log.LogInfo(
                $"[S2LowTierStatGrowthPatch] Recalculated & healed {profile.Name} (ID {id}, Lv.{level}): " +
                $"HP {oldMaxHp} -> {varia.max_hp} (full), " +
                $"Stats [{para[0]},{para[1]},{para[2]},{para[3]},{para[4]},{para[5]},{para[6]}]");
        }
    }

    [HarmonyPatch(typeof(GSD2::G2_SYS), nameof(GSD2::G2_SYS.G2_kotei_dat))]
    private static class G2KoteiDatPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int chano, GSD2::C_KOTEI_DAT __result)
        {
            if (__result == null || !IsEnabled)
                return;

            if (Profiles.TryGetValue(chano, out var profile))
            {
                ApplyKoteiOverride(chano, __result, profile);
            }
        }
    }

    /// <summary>
    /// Fixes Konami's vanilla off-by-3 index bug for growth type 14 at Lv 80+:
    /// GetParaSeicyoIndex returned 0x2D (45, where noryoku_up_table[45] == 0)
    /// instead of 48 (where noryoku_up_table[48] == 2560, i.e., +10/level).
    /// </summary>
    [HarmonyPatch(typeof(GSD2::G2_LEVEL), nameof(GSD2::G2_LEVEL.GetParaSeicyoIndex))]
    private static class GetParaSeicyoIndexPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int level, int seicyo_type, ref int __result)
        {
            if (IsEnabled && seicyo_type == 14 && level >= 80 && __result == 45)
            {
                __result = 48;
            }
        }
    }

    /// <summary>
    /// Mirrors the Type-14 Lv 80+ index fix inside G2_LEVEL.g2_para_increase (which inlined
    /// the broken 0x2D constant instead of calling GetParaSeicyoIndex).
    /// </summary>
    [HarmonyPatch(typeof(GSD2::G2_LEVEL), nameof(GSD2::G2_LEVEL.g2_para_increase))]
    private static class G2ParaIncreasePatch
    {
        [HarmonyPrefix]
        public static bool Prefix(int chano, int pk, ref int __result)
        {
            if (!IsEnabled)
                return true;

            try
            {
                if (GSD2::G2_LEVEL.g2_seicyo_type(chano, pk) != 14)
                    return true;

                var varia = GSD2::G2_SYS.G2_varia_dat(chano);
                if (varia == null || varia.level < 80)
                    return true;

                var table = GSD2::G2_LEVEL.noryoku_up_table;
                if (table == null || table.Length <= 48)
                    return true;

                int val = table[48]; // 2560 (+10/lv)
                int rand = GSD2::OldSrcBase.get_rand_maxlimit(0xFF);
                __result = (val + rand) >> 8;
                return false;
            }
            catch
            {
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.BattleCharaInit))]
    private static class BattleCharaInitStatPatch
    {
        [HarmonyPostfix]
        public static void Postfix() => SyncAll(force: false);
    }

    [HarmonyPatch(typeof(GSD2::BootProgram), nameof(GSD2::BootProgram.BoNewGameSet))]
    private static class BoNewGameSetStatPatch
    {
        [HarmonyPostfix]
        public static void Postfix() => SyncAll(force: false);
    }
}
