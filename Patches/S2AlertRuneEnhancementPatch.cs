extern alias GSD2;

using System;
using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Makes the Suikoden II Alert Rune (Alertness Orb, #86 / 0x56) work like the Fury Rune (#87 / 0x57):
/// - Grants Awakened (SC_AWAKE, 0x00080000) immediately at battle start (Turn 1) instead of waiting until Turn 4.
/// - Keeps Awakened permanently active for the entire battle without expiring.
/// - When both Fury Rune and Alert Rune are equipped on the same character, both Berserk (SC_ANGRY)
///   and Awakened (SC_AWAKE) remain active simultaneously, and the character's battle aura glows purple.
/// </summary>
public static class S2AlertRuneEnhancementPatch
{
    private const int AlertRuneId = 0x56; // 86: Alertness Orb / Alert Rune
    private const int FuryRuneId = 0x57;  // 87: Fury Orb / Fury Rune

    private const uint StatusInvincibleBit = 0x00000080u; // SC_MUTEKI
    private const uint StatusAngryBit = 0x00020000u;      // SC_ANGRY (Berserk / Fury)
    private const uint StatusBoostBit = 0x00040000u;      // SC_BOOST (Attack Boost)
    private const uint StatusAwakeBit = 0x00080000u;      // SC_AWAKE (Awakened / Magic Boost)
    private const uint StatusDeadBit = 0x00800000u;       // K.O. / Dead

    private const sbyte AwakeDurationTurns = 3;
    private const short FuryIkariVal = 100;

    private static bool _overridePurpleAura;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(StatusDataInitPatch));
        harmony.PatchAll(typeof(StatusFunc01Patch));
        harmony.PatchAll(typeof(AuraAnimeDispPatch));
        harmony.PatchAll(typeof(AnmSetRgbPatch));
        harmony.PatchAll(typeof(AlertRuneDescriptionPatch));
    }

    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.StatusDataInit))]
    private static class StatusDataInitPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GSD2::BattlePlayerCharacter __instance)
        {
            if (__instance == null)
                return;

            try
            {
                if (__instance.EquipEmblCheck(AlertRuneId, 0) == 0)
                    return;

                var psd = __instance.p_status_data;
                if (psd != null)
                    psd.awake_cnt = AwakeDurationTurns;

                __instance.status |= StatusAwakeBit;
                __instance.disp_status = __instance.status;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[S2AlertRuneEnhancementPatch] StatusDataInit error: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.StatusFunc01))]
    private static class StatusFunc01Patch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            try
            {
                var bw = GSD2::BATTLE_WORK.Instance;
                if (bw == null || bw.pm_data == null || bw.p_status_data == null)
                    return;

                int count = Math.Min(bw.player_kazu, Math.Min(bw.pm_data.Length, bw.p_status_data.Length));
                for (int i = 0; i < count; i++)
                {
                    var pm = bw.pm_data[i];
                    if (pm == null || (pm.status & StatusDeadBit) != 0)
                        continue;

                    var bpc = pm.TryCast<GSD2::BattlePlayerCharacter>();
                    if (bpc == null)
                        continue;

                    bool hasAlert = bpc.EquipEmblCheck(AlertRuneId, 0) != 0;
                    if (!hasAlert)
                        continue;

                    var psd = bw.p_status_data[i];
                    if (psd != null)
                        psd.awake_cnt = AwakeDurationTurns;

                    pm.status |= StatusAwakeBit;
                    pm.disp_status |= StatusAwakeBit;

                    // If Fury Rune is also equipped, preserve Berserk alongside Awakened
                    // (vanilla StatusFunc01 calls StatusSet(SC_AWAKE) on Turn 4+, which clears SC_ANGRY).
                    if (bpc.EquipEmblCheck(FuryRuneId, 0) != 0)
                    {
                        if (psd != null)
                            psd.ikari_val = FuryIkariVal;

                        pm.status |= StatusAngryBit;
                        pm.disp_status |= StatusAngryBit;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[S2AlertRuneEnhancementPatch] StatusFunc01 error: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::BATTLE_CHARA), nameof(GSD2::BATTLE_CHARA.AuraAnimeDisp))]
    private static class AuraAnimeDispPatch
    {
        [HarmonyPrefix]
        private static void Prefix(GSD2::BATTLE_CHARA __instance)
        {
            _overridePurpleAura = false;
            if (__instance == null)
                return;

            try
            {
                // Match vanilla AuraAnimeDisp priority: Invincible (0x80) and Boost (0x40000) take precedence.
                // When both Berserk (0x20000) and Awakened (0x80000) are active, override the aura to purple.
                if (__instance.DispStatusCheck(StatusInvincibleBit) == 0 &&
                    __instance.DispStatusCheck(StatusBoostBit) == 0 &&
                    __instance.DispStatusCheck(StatusAngryBit) != 0 &&
                    __instance.DispStatusCheck(StatusAwakeBit) != 0)
                {
                    _overridePurpleAura = true;
                }
            }
            catch
            {
                _overridePurpleAura = false;
            }
        }

        [HarmonyFinalizer]
        private static void Finalizer()
        {
            _overridePurpleAura = false;
        }
    }

    [HarmonyPatch(typeof(GSD2::ANIME), nameof(GSD2::ANIME.anmSetRGB))]
    private static class AnmSetRgbPatch
    {
        [HarmonyPrefix]
        private static void Prefix(ref int _r, ref int _g, ref int _b)
        {
            if (!_overridePurpleAura)
                return;

            // Vanilla Awakened aura passes Cyan (0, val, val). Convert to Purple (val, 0, val)
            // while preserving the exact pulse/fade intensity.
            if (_b > 0)
            {
                _r = _b;
                _g = 0;
            }
        }
    }

    private const int AlertnessOrbDescId = 2658; // Vanilla: "Become Awakened after 4 turns"

    private static string GetLocalizedAlertRuneDescription(TextMasterData.Lang lang)
    {
        return lang switch
        {
            TextMasterData.Lang.Japanese => "常に覚醒状態になる",
            TextMasterData.Lang.French => "Toujours Éveillé",
            TextMasterData.Lang.German => "Immer Erwacht",
            TextMasterData.Lang.Italian => "Sempre Risvegliato",
            TextMasterData.Lang.Spanish => "Siempre Despierto",
            TextMasterData.Lang.ChineseZhHant => "永遠處於覺醒狀態",
            TextMasterData.Lang.ChineseZhHans => "永远处于觉醒状态",
            _ => "Always Awakened",
        };
    }

    private static void TryApplyAlertRuneDescription(string tableId, int index, int gsdHint, ref string result)
    {
        if (Plugin.Config == null || !Plugin.Config.EnhanceAlertRune.Value)
            return;

        if (index != AlertnessOrbDescId)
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

        string localized = GetLocalizedAlertRuneDescription(TextMasterData.CurrentLanguage);
        if (!string.IsNullOrEmpty(localized))
            result = localized;
    }

    private static class AlertRuneDescriptionPatch
    {
        [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemText))]
        [HarmonyPostfix]
        public static void GetSystemText_Postfix(string id, int index, ref string __result)
        {
            try
            {
                TryApplyAlertRuneDescription(id, index, gsdHint: 0, ref __result);
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[S2AlertRuneEnhancementPatch] GetSystemText error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemTextEx))]
        [HarmonyPostfix]
        public static void GetSystemTextEx_Postfix(string id, int index, int gsd, ref string __result)
        {
            try
            {
                TryApplyAlertRuneDescription(id, index, gsdHint: gsd, ref __result);
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[S2AlertRuneEnhancementPatch] GetSystemTextEx error: {ex.Message}");
            }
        }
    }
}
