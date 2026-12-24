extern alias GSD2;

using System;
using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Enhances the Suikoden II Bright Shield Rune (RUNE #13) spells and Riou's Bright Shield affinity:
/// - Affinity: Promotes Riou's (chano = 1) Bright Shield Rune affinity nibble(s) in
///   C_KOTEI_DAT.mon_zoku_aisyo to Rank A (1, +40% damage/healing) actively in-game.
/// - Lv1 Great Blessing (magi_no = 0x22): Also applies Clay Guardian (MS_EARTH_PROTECT_FLG,
///   1.5x DEF — the same buff granted by Meringue Pie) to all healed allies.
/// - Lv2 Shining Light (magi_no = 0x23): Multiplies the computed base magic damage by 2,
///   then adds 2x the player's current recruit count.
/// - Lv3 Battle Oath (magi_no = 0x24): Independently rolls a 50% chance per ally to also
///   apply Awakened / Magic Boost (SC_AWAKE, 3 turns) alongside vanilla's 50% Anger (SC_ANGRY)
///   roll, allowing both buffs to coexist on the same character.
/// </summary>
public static class S2BrightShieldEnhancementPatch
{
    private const int RiouCharaNo = 1;
    private const byte AffinityRankA = 1;

    private const byte MagiGreatBlessing = 0x22;
    private const byte MagiShiningLight = 0x23;
    private const byte MagiBattleOath = 0x24;
    private const byte MagiForgiverSign = 0x25;

    private static readonly byte[] BrightShieldMagiIds =
    {
        MagiGreatBlessing,
        MagiShiningLight,
        MagiBattleOath,
        MagiForgiverSign
    };

    private const ushort MsEarthProtectFlag = 0x0001; // Clay Guardian (1.5x DEF)
    private const uint StatusAwakeBit = 0x00080000u;  // SC_AWAKE (0x0D)
    private const sbyte AwakeDurationTurns = 3;
    private const int BattleOathAwakeChancePercent = 50;

    private static GSD2::Magic.Eat1 _clayGuardianVisualHelper;
    private static byte _activeDamageMagiNo;
    private static byte _cachedBrightShieldAtrbMask;
    private static bool _loggedAffinityPromotion;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(G2KoteiDatPatch));
        harmony.PatchAll(typeof(NormalMagicKaifukuFuncPatch));
        harmony.PatchAll(typeof(NormalMagicDamageFuncPatch));
        harmony.PatchAll(typeof(PlayerCalcMagicDamagePatch));
        harmony.PatchAll(typeof(ReactionDataSetCharaPatch));
        harmony.PatchAll(typeof(BrightShieldDescriptionPatch));
    }

    private static void ShowClayGuardianPopup(GSD2::BATTLE_WORK bw, int charaNo)
    {
        if (bw == null || charaNo < 0 || charaNo >= bw.player_kazu)
            return;

        if (_clayGuardianVisualHelper == null)
            _clayGuardianVisualHelper = new GSD2::Magic.Eat1(null);

        _clayGuardianVisualHelper.SetStatusAnime(bw, charaNo);
    }

    private static int GetRecruitCount()
    {
        int count = 0;
        for (int id = 1; id < 0x7b; id++)
        {
            if (GSD2::G2_SYS.G2_cha_flag(2, id) == 1)
                count++;
        }
        return count;
    }

    private static GSD2::ACTION_DATA GetLatestActionDataForMagic(GSD2::BATTLE_WORK bw, byte magiNo)
    {
        if (bw == null)
            return null;

        // PM_DATA.GetActionData appends newly created actions to bw.action_top / bw.action_sp
        // (caster.action_data is only assigned later during animation playback).
        var tail = bw.action_sp;
        if (tail != null && tail.data != null && tail.data.Length > 0 && tail.data[0] == magiNo)
            return tail;

        var ad = bw.action_top;
        GSD2::ACTION_DATA match = null;
        while (ad != null)
        {
            if (ad.data != null && ad.data.Length > 0 && ad.data[0] == magiNo)
                match = ad;
            ad = ad.next_action_data;
        }
        return match;
    }

    private static byte ResolveBrightShieldAtrbMask(int maxAtrb)
    {
        if (_cachedBrightShieldAtrbMask != 0)
            return _cachedBrightShieldAtrbMask;

        byte mask = 0;
        for (int i = 0; i < BrightShieldMagiIds.Length; i++)
        {
            var magi = GSD2::G2_SYS.G2_magi_data(BrightShieldMagiIds[i]);
            if (magi == null) continue;

            byte atrb = magi.atrb;
            if (atrb >= 1 && atrb <= maxAtrb && atrb <= 8)
                mask |= (byte)(1 << (atrb - 1));
        }

        if (mask != 0)
            _cachedBrightShieldAtrbMask = mask;

        return mask;
    }

    [HarmonyPatch(typeof(GSD2::G2_SYS), nameof(GSD2::G2_SYS.G2_kotei_dat))]
    private static class G2KoteiDatPatch
    {
        [HarmonyPostfix]
        public static void Postfix(int chano, GSD2::C_KOTEI_DAT __result)
        {
            try
            {
                if (chano != RiouCharaNo || __result == null)
                    return;

                if (Plugin.Config == null || !Plugin.Config.EnhanceBrightShieldRune.Value)
                    return;

                var aisyo = __result.mon_zoku_aisyo;
                if (aisyo == null || aisyo.Length == 0)
                    return;

                int maxAtrb = aisyo.Length * 2;
                byte atrbMask = ResolveBrightShieldAtrbMask(maxAtrb);
                if (atrbMask == 0)
                    return;

                bool changed = false;
                for (int idx = 0; idx < maxAtrb && idx < 8; idx++)
                {
                    if ((atrbMask & (1 << idx)) == 0)
                        continue;

                    int byteIdx = idx >> 1;
                    byte current = aisyo[byteIdx];
                    byte updated = (idx & 1) == 0
                        ? (byte)((current & 0x0F) | (AffinityRankA << 4))
                        : (byte)((current & 0xF0) | AffinityRankA);

                    if (updated != current)
                    {
                        aisyo[byteIdx] = updated;
                        changed = true;
                    }
                }

                if (changed && !_loggedAffinityPromotion)
                {
                    _loggedAffinityPromotion = true;
                    Plugin.Log.LogInfo($"[S2BrightShield] Promoted Riou Bright Shield affinity (atrbMask=0x{atrbMask:X2}) to Rank A (+40%).");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2BrightShield] Error in G2_kotei_dat Postfix: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.NormalMagicKaifukuFunc))]
    private static class NormalMagicKaifukuFuncPatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD2::BattlePlayerCharacter __instance, byte embl_no, byte magi_no, int __result)
        {
            try
            {
                if (__result == 0 || __instance == null)
                    return;

                if (Plugin.Config == null || !Plugin.Config.EnhanceBrightShieldRune.Value)
                    return;

                if (magi_no != MagiGreatBlessing && magi_no != MagiBattleOath)
                    return;

                var bw = __instance.battle_work ?? GSD2::BATTLE_WORK.Instance;
                if (bw == null || bw.pm_data == null || bw.p_status_data == null)
                    return;

                var actionData = GetLatestActionDataForMagic(bw, magi_no);
                if (actionData == null || actionData.reaction_data == null)
                    return;

                int playerCount = Math.Min(bw.player_kazu, Math.Min(bw.pm_data.Length, bw.p_status_data.Length));
                int reactionCount = actionData.reaction_data.Count;

                if (magi_no == MagiGreatBlessing)
                {
                    int buffed = 0;
                    for (int i = 0; i < reactionCount; i++)
                    {
                        var rd = actionData.reaction_data[i];
                        if (rd == null) continue;

                        int targetIdx = rd.mokuhyo;
                        if (targetIdx < 0 || targetIdx >= playerCount) continue;

                        var pStatus = bw.p_status_data[targetIdx];
                        if (pStatus == null) continue;

                        pStatus.magic_status_flg = (ushort)(pStatus.magic_status_flg | MsEarthProtectFlag);
                        buffed++;
                    }

                    Plugin.Log.LogInfo($"[S2BrightShield] Great Blessing applied Clay Guardian (1.5x DEF) to {buffed} allies.");
                }
                else if (magi_no == MagiBattleOath)
                {
                    int awakened = 0;
                    for (int i = 0; i < reactionCount; i++)
                    {
                        var rd = actionData.reaction_data[i];
                        if (rd == null) continue;

                        int targetIdx = rd.mokuhyo;
                        if (targetIdx < 0 || targetIdx >= playerCount) continue;

                        var pm = bw.pm_data[targetIdx];
                        var pStatus = bw.p_status_data[targetIdx];
                        if (pm == null || pStatus == null || pm.IsDead) continue;

                        if (UnityEngine.Random.Range(0, 100) < BattleOathAwakeChancePercent)
                        {
                            // Set SC_AWAKE directly without calling StatusSet(0x0D) so we preserve
                            // SC_ANGRY / ikari_val when both buffs proc on the same ally.
                            pm.status |= StatusAwakeBit;
                            pStatus.awake_cnt = AwakeDurationTurns;
                            rd.reaction_status = pm.status;
                            awakened++;
                        }
                    }

                    Plugin.Log.LogInfo($"[S2BrightShield] Battle Oath applied Awakened (SC_AWAKE) to {awakened} allies.");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2BrightShield] Error in NormalMagicKaifukuFunc Postfix: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.NormalMagicDamageFunc))]
    private static class NormalMagicDamageFuncPatch
    {
        [HarmonyPrefix]
        public static void Prefix(byte embl_no, byte magi_no)
        {
            _activeDamageMagiNo = magi_no;
        }

        [HarmonyFinalizer]
        public static void Finalizer()
        {
            _activeDamageMagiNo = 0;
        }
    }

    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.PlayerCalcMagicDamage))]
    private static class PlayerCalcMagicDamagePatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD2::BattlePlayerCharacter __instance, GSD2::MAGI_DATA magi_data, int mokuhyo, ref int __result)
        {
            try
            {
                if (magi_data == null || __instance == null)
                    return;

                if (Plugin.Config == null || !Plugin.Config.EnhanceBrightShieldRune.Value)
                    return;

                if (_activeDamageMagiNo != MagiShiningLight)
                    return;

                int recruits = GetRecruitCount();
                int original = __result;
                int bonus = recruits * 2;
                __result = (original * 2) + bonus;

                Plugin.Log.LogInfo($"[S2BrightShield] Shining Light (target {mokuhyo}): ({original} * 2) + ({recruits} recruits * 2 = {bonus}) = {__result}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2BrightShield] Error in PlayerCalcMagicDamage Postfix: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::PM_DATA), nameof(GSD2::PM_DATA.ReactionDataSetChara))]
    private static class ReactionDataSetCharaPatch
    {
        [HarmonyPostfix]
        public static void Postfix(GSD2::PM_DATA __instance, int data_no)
        {
            try
            {
                if (__instance == null)
                    return;

                if (Plugin.Config == null || !Plugin.Config.EnhanceBrightShieldRune.Value)
                    return;

                var actionData = __instance.action_data;
                if (actionData == null || actionData.data == null || actionData.data.Length == 0)
                    return;

                if (actionData.data[0] != MagiGreatBlessing)
                    return;

                var reactions = actionData.reaction_data;
                var bw = GSD2::BATTLE_WORK.Instance;
                if (reactions == null || bw == null)
                    return;

                if (data_no < 0)
                {
                    for (int i = 0; i < reactions.Count; i++)
                    {
                        var rd = reactions[i];
                        if (rd != null)
                            ShowClayGuardianPopup(bw, rd.mokuhyo);
                    }
                }
                else if (data_no < reactions.Count)
                {
                    var rd = reactions[data_no];
                    if (rd != null)
                        ShowClayGuardianPopup(bw, rd.mokuhyo);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2BrightShield] Error in ReactionDataSetChara Postfix: {ex.Message}");
            }
        }
    }

    private static string GetLocalizedBrightShieldDescription(int textId, TextMasterData.Lang lang)
    {
        return textId switch
        {
            // Lv1 Great Blessing — Rune/Status menu (multi-line)
            1372 => lang switch
            {
                TextMasterData.Lang.Japanese => "味方全体 ＨＰ７０回復・防御力上昇∠マイナス状態変化も回復",
                TextMasterData.Lang.French => "Soigne 70 PV et DÉF+ sur tous alliés∠Retire tous les statuts -",
                TextMasterData.Lang.German => "Heilt 70 LP & ABW+ bei Verbündeten∠Entfernt jeden negativen Status",
                TextMasterData.Lang.Spanish => "Cura 70 PV y DEF+ (todos ALI)∠Y quita estados negativos",
                TextMasterData.Lang.Italian => "Ripristina 70 PV e DIF+ agli alleati∠Cura tutte le alterazioni di stato",
                TextMasterData.Lang.ChineseZhHant => "為全盟友恢復70 HP並提升防禦∠移除所有狀態減值",
                TextMasterData.Lang.ChineseZhHans => "为全体盟友恢复70 HP并提升防御∠解除所有减益状态",
                _ => "Heals 70 HP for all allies∠+DEF Up & Cures All - Status",
            },
            // Lv2 Shining Light — Rune/Status menu (multi-line)
            1373 => lang switch
            {
                TextMasterData.Lang.Japanese => "敵全体 ２６０＋宿星数×２ダメージ",
                TextMasterData.Lang.French => "260 DÉG (+2/Étoile) sur tous ennemis",
                TextMasterData.Lang.German => "260 Schaden (+2/Stern) gg. Feinde",
                TextMasterData.Lang.Spanish => "260 daño (+2/Estrella) (todos ENE)",
                TextMasterData.Lang.Italian => "260 danni (+2/Stella) a tutti i nemici",
                TextMasterData.Lang.ChineseZhHant => "對全敵人造成260+宿星×2傷害",
                TextMasterData.Lang.ChineseZhHans => "对全体敌人造成260+宿星×2伤害",
                _ => "260 DMG (+2/Star) to all Es",
            },
            // Lv3 Battle Oath — Rune/Status menu (multi-line)
            1374 => lang switch
            {
                TextMasterData.Lang.Japanese => "味方全体 ＨＰ３００回復∠怒り・覚醒になる（５０％）∠マイナス状態変化も回復",
                TextMasterData.Lang.French => "Soigne 300 PV sur tous les alliés.∠Berserker/Éveil (50 %)∠Retire tous les statuts -",
                TextMasterData.Lang.German => "Heilt 300 LP bei allen Verbündeten∠Raserei/Erwachen (50 %)∠Entfernt jeden negativen Status",
                TextMasterData.Lang.Spanish => "Cura 300 PV (todos ALI)∠Berserker/Despertar (50%)∠Y quita estados negativos",
                TextMasterData.Lang.Italian => "Ripristina 300 PV a tutti gli alleati∠Berserk/Risveglio (50%)∠Cura tutte le alterazioni di stato",
                TextMasterData.Lang.ChineseZhHant => "為全盟友恢復300 HP∠狂暴/覺醒 (50%)∠移除所有狀態減值",
                TextMasterData.Lang.ChineseZhHans => "为全体盟友恢复300 HP∠狂暴/觉醒（50%）∠解除所有减益状态",
                _ => "Heals 300 HP for all allies.∠Anger/Awakened (50%) & Cure -",
            },
            // Lv1 Great Blessing — Battle menu (single-line)
            1932 => lang switch
            {
                TextMasterData.Lang.Japanese => "味方全体にＨＰ７０回復・防御力上昇",
                TextMasterData.Lang.French => "Soigne 70 PV et DÉF+ sur tous les alliés",
                TextMasterData.Lang.German => "Heilt 70 LP & ABW+ bei allen Verbündeten",
                TextMasterData.Lang.Spanish => "Cura 70 PV y DEF+ a todos aliados",
                TextMasterData.Lang.Italian => "Ripristina 70 PV e DIF+ a tutti gli alleati",
                TextMasterData.Lang.ChineseZhHant => "為全盟友恢復70 HP並提升防禦",
                TextMasterData.Lang.ChineseZhHans => "为全体盟友恢复70 HP并提升防御",
                _ => "Heals 70 HP & DEF Up for all allies",
            },
            // Lv2 Shining Light — Battle menu (single-line)
            1934 => lang switch
            {
                TextMasterData.Lang.Japanese => "敵全体に２６０＋宿星数×２ダメージ",
                TextMasterData.Lang.French => "260 DÉG (+2 par Étoile) sur tous les ennemis",
                TextMasterData.Lang.German => "260 Schaden (+2 pro Stern) gg. alle Feinde",
                TextMasterData.Lang.Spanish => "260 de daño (+2 por Estrella) a todos enemigos",
                TextMasterData.Lang.Italian => "Infligge 260 danni (+2 per Stella) a tutti i nemici",
                TextMasterData.Lang.ChineseZhHant => "對全敵人造成260+宿星×2傷害",
                TextMasterData.Lang.ChineseZhHans => "对全体敌人造成260+宿星×2伤害",
                _ => "260 DMG (+2 per Star) to all enemies",
            },
            _ => null,
        };
    }

    private static void TryApplyBrightShieldDescription(string tableId, int index, int gsdHint, ref string result)
    {
        if (Plugin.Config == null || !Plugin.Config.EnhanceBrightShieldRune.Value)
            return;

        if (index != 1372 && index != 1373 && index != 1374 && index != 1932 && index != 1934)
            return;

        if (string.IsNullOrEmpty(tableId) ||
            tableId.Equals("add_message", StringComparison.OrdinalIgnoreCase) ||
            tableId.StartsWith("text_add", StringComparison.OrdinalIgnoreCase))
            return;

        bool isGsd2 = gsdHint == 2 ||
                      (gsdHint == 0 && (tableId.IndexOf("gsd2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        GameDetection.GetCurrentGame() == "GSD2"));
        if (!isGsd2)
            return;

        string localized = GetLocalizedBrightShieldDescription(index, TextMasterData.CurrentLanguage);
        if (!string.IsNullOrEmpty(localized))
            result = localized;
    }

    private static class BrightShieldDescriptionPatch
    {
        [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemText))]
        [HarmonyPostfix]
        public static void GetSystemText_Postfix(string id, int index, ref string __result)
        {
            try
            {
                TryApplyBrightShieldDescription(id, index, gsdHint: 0, ref __result);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2BrightShield] Error in GetSystemText Postfix: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemTextEx))]
        [HarmonyPostfix]
        public static void GetSystemTextEx_Postfix(string id, int index, int gsd, ref string __result)
        {
            try
            {
                TryApplyBrightShieldDescription(id, index, gsdHint: gsd, ref __result);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2BrightShield] Error in GetSystemTextEx Postfix: {ex.Message}");
            }
        }
    }
}
