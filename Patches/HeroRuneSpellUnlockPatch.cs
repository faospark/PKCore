extern alias GSD1;
extern alias GSD2;

using System;
using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// GameShark-style cheat (off by default) that bypasses story-flag gates on the protagonists'
/// True Runes in both games without mutating save data:
/// - Suikoden I: Temporarily exposes all 4 spell slots (mahou_kazu = 4) on Tir's Soul Eater
///   (G1_monsyo_h.SOUL_MONSYO, ID 1) during battle and field magic window construction, restoring
///   the true story value immediately afterward so SaveDataManager.CopyGameWorkToSaveData never
///   persists the override into config_data[3].
/// - Suikoden II: Scoped bypass of the 108-Stars Forgiver Sign flag (event_flag[0x81] bit 5 / 0x20)
///   for Riou's Bright Shield Rune (ID 0x0D) during BattleManager.GetEmblMagicNum and
///   fcommand.FCSetMonsyoCursorHD, leaving event_flag[0x81] untouched in save data.
/// </summary>
public static class HeroRuneSpellUnlockPatch
{
    private const int S1SoulEaterIndex = 1;
    private const ushort S1FullSpellCount = 4;

    private const byte S2BrightShieldEmblNo = 0x0D;
    private const int S2ForgiverSignFlagByte = 0x81;
    private const byte S2ForgiverSignBitIndex = 5;
    private const byte S2ForgiverSignBitMask = 0x20;

    [ThreadStatic]
    private static int _s2BattleFlagBypassDepth;

    [ThreadStatic]
    private static int _s2FieldFlagBypassDepth;

    public static void Initialize(Harmony harmony)
    {
        // Suikoden I: Battle & Field magic window hooks
        harmony.PatchAll(typeof(S1BattleMakeMagicWindowPatch));
        harmony.PatchAll(typeof(S1FieldMakeMagicWindowPatch));

        // Suikoden II: Battle & Field Bright Shield Lv4 flag bypass hooks
        harmony.PatchAll(typeof(S2BattleGetEmblMagicNumPatch));
        harmony.PatchAll(typeof(S2FieldSetMonsyoCursorHdPatch));
        harmony.PatchAll(typeof(S2OldSrcBaseEventFlgChk2Patch));
        harmony.PatchAll(typeof(S2GameWorkEventFlgChkPatch));
    }

    // =========================================================================
    // Suikoden I — Tir's Soul Eater (Lv2-4 without story progression)
    // =========================================================================

    private static bool TryBeginS1SoulEaterOverride(out ushort savedMahouKazu)
    {
        savedMahouKazu = 0;
        var table = GSD1::G_monsyo_c_data.monsyo_data_table;
        if (table == null || table.Length <= S1SoulEaterIndex)
            return false;

        var soulData = table[S1SoulEaterIndex];
        if (soulData == null)
            return false;

        ushort current = soulData.mahou_kazu;
        if (current >= S1FullSpellCount)
            return false;

        savedMahouKazu = current;
        soulData.mahou_kazu = S1FullSpellCount;
        return true;
    }

    private static void EndS1SoulEaterOverride(bool overridden, ushort savedMahouKazu)
    {
        if (!overridden)
            return;

        var table = GSD1::G_monsyo_c_data.monsyo_data_table;
        if (table != null && table.Length > S1SoulEaterIndex && table[S1SoulEaterIndex] != null)
            table[S1SoulEaterIndex].mahou_kazu = savedMahouKazu;
    }

    [HarmonyPatch(typeof(GSD1::BattleBase), nameof(GSD1::BattleBase.make_magic_window))]
    private static class S1BattleMakeMagicWindowPatch
    {
        public static void Prefix(out (bool overridden, ushort saved) __state)
        {
            bool overridden = TryBeginS1SoulEaterOverride(out ushort saved);
            __state = (overridden, saved);
        }

        public static Exception Finalizer(Exception __exception, (bool overridden, ushort saved) __state)
        {
            EndS1SoulEaterOverride(__state.overridden, __state.saved);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(GSD1::G_cmd_c), nameof(GSD1::G_cmd_c.make_magic_window))]
    private static class S1FieldMakeMagicWindowPatch
    {
        public static void Prefix(out (bool overridden, ushort saved) __state)
        {
            bool overridden = TryBeginS1SoulEaterOverride(out ushort saved);
            __state = (overridden, saved);
        }

        public static Exception Finalizer(Exception __exception, (bool overridden, ushort saved) __state)
        {
            EndS1SoulEaterOverride(__state.overridden, __state.saved);
            return __exception;
        }
    }

    // =========================================================================
    // Suikoden II — Riou's Bright Shield Lv4 (Forgiver Sign without 108-Stars flag)
    // =========================================================================

    [HarmonyPatch(typeof(GSD2::BattleManager), nameof(GSD2::BattleManager.GetEmblMagicNum))]
    private static class S2BattleGetEmblMagicNumPatch
    {
        public static void Prefix(byte embl_no, out bool __state)
        {
            if (embl_no == S2BrightShieldEmblNo)
            {
                _s2BattleFlagBypassDepth++;
                __state = true;
            }
            else
            {
                __state = false;
            }
        }

        public static Exception Finalizer(Exception __exception, bool __state)
        {
            if (__state && _s2BattleFlagBypassDepth > 0)
                _s2BattleFlagBypassDepth--;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(GSD2::fcommand), nameof(GSD2::fcommand.FCSetMonsyoCursorHD))]
    private static class S2FieldSetMonsyoCursorHdPatch
    {
        public static void Prefix()
        {
            _s2FieldFlagBypassDepth++;
        }

        public static Exception Finalizer(Exception __exception)
        {
            if (_s2FieldFlagBypassDepth > 0)
                _s2FieldFlagBypassDepth--;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(GSD2::OldSrcBase), nameof(GSD2::OldSrcBase.eventFlgCHK2))]
    private static class S2OldSrcBaseEventFlgChk2Patch
    {
        public static bool Prefix(int _fno, byte _bno, ref bool __result)
        {
            if (_s2BattleFlagBypassDepth > 0 && _fno == S2ForgiverSignFlagByte && _bno == S2ForgiverSignBitIndex)
            {
                __result = true;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(GSD2::GAME_WORK), nameof(GSD2::GAME_WORK.eventFlgCHK))]
    private static class S2GameWorkEventFlgChkPatch
    {
        public static bool Prefix(int _fno, byte _bno, ref bool __result)
        {
            if (_s2FieldFlagBypassDepth > 0 && _fno == S2ForgiverSignFlagByte && _bno == S2ForgiverSignBitMask)
            {
                __result = true;
                return false;
            }
            return true;
        }
    }
}
