extern alias GSD2;

using System;
using System.Collections.Generic;
using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Disables the self-inflicted Unbalance (furafura, status_id = battle_h.SC_UNVALA = 7) penalty
/// when using physical command runes in Suikoden 2 (GSD2):
/// Gozu (25), Trick (39), Mayfly (42), Swallow (43), Fire Breath (44), Blue Drop (48),
/// White Tiger (49), and Twin Ring (53).
///
/// Native GameAssembly.dll verification (via Zword):
/// - BattlePlayerCharacter.SpcDamageFunc (0x181B7BC40) applies caster self-unbalance directly
///   via __this.StatusSet(7) at 0x181B7D4F2 (20%/35% roll) and 0x181B7D578 (100%).
/// - MAGI_DATA.status[] is NOT used for self-unbalance (status[1] &amp; 0x30 is target mode),
///   so we never mutate MAGI_DATA or EMBL_DATA tables.
/// </summary>
public static class CommandRuneSelfUnbalancePatch
{
    private static readonly HashSet<string> TargetRuneKeywords = new(StringComparer.OrdinalIgnoreCase);

    // Fixed database rune IDs for all 8 self-unbalancing physical command runes in Suikoden 2
    private static readonly HashSet<int> TargetRuneIds = new()
    {
        25, // Gozu / Minotaur (Axes: Lorelai, Gijimu, Koyu)
        39, // Trick / Gadget (Meg & Gadget)
        42, // Mayfly (Mondo)
        43, // Swallow (Genshu)
        44, // Fire Breath (Bolgan)
        48, // Blue Drop (Abizboah & Rulodia)
        49, // White Tiger (Wakaba, Long Chan-Chan)
        53  // Twin Ring (Karen)
    };

    // Known alias dictionary to support matching English, Japanese, and romanized rune names
    private static readonly Dictionary<string, string[]> KnownRuneAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        { "titan", new[] { "titan", "タイタン" } },
        { "falcon", new[] { "falcon", "はやぶさ", "hayabusa" } },
        { "viper", new[] { "viper", "バイパー" } },
        { "shrike", new[] { "shrike", "しぎ", "moorgate" } },
        { "swallow", new[] { "swallow", "golondrina", "つばめ" } },
        { "trick", new[] { "trick", "gadget", "artilugio", "truco", "からくり" } },
        { "fire breath", new[] { "fire breath", "firebreath", "aliento de fuego", "aliento fuego", "火炎", "火吹き" } },
        { "mayfly", new[] { "mayfly", "efimera", "かげろう" } },
        { "lion", new[] { "lion", "しし", "獅子" } },
        { "unicorn", new[] { "unicorn", "ユニコーン" } },
        { "pixie", new[] { "pixie", "ピクシー", "妖精" } },
        { "great hawk", new[] { "great hawk", "greathawk", "hawk", "大鷹", "とび", "kite" } },
        { "blue drop", new[] { "blue drop", "bluedrop", "blue_drop", "gota azul", "gota_azul", "gota", "goutte bleue", "青雫", "青いしずく", "あおしずく", "drop", "shizuku" } },
        { "white tiger", new[] { "white tiger", "whitetiger", "tigre blanco", "白虎", "びゃっこ", "tiger" } },
        { "twin ring", new[] { "twin ring", "twinring", "twin_ring", "anillo gemelo", "anillos gemelos", "双輪", "そうりん", "karen" } },
        { "gozu", new[] { "gozu", "minotaur", "minotauro", "牛頭", "ごず", "ox" } },
        { "nymph", new[] { "nymph", "ニンフ" } },
        { "sylph", new[] { "sylph", "シルフ" } }
    };

    public static bool IsLoaded { get; private set; }

    // Tracks the active BattlePlayerCharacter pointer while inside SpcDamageFunc for a target rune
    [ThreadStatic]
    private static IntPtr _activeCommandRuneCasterPtr;

    public static void Initialize(Harmony harmony)
    {
        try
        {
            LoadConfiguration();
            harmony.PatchAll(typeof(CommandRuneSelfUnbalancePatch));

            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo("[CommandRuneSelfUnbalancePatch] Initialized surgical SpcDamageFunc -> StatusSet(SC_UNVALA) hook (zero table mutation).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CommandRuneSelfUnbalancePatch] Failed to initialize: {ex}");
        }
    }

    private static void LoadConfiguration()
    {
        TargetRuneKeywords.Clear();

        try
        {
            foreach (var pair in KnownRuneAliases)
            {
                TargetRuneKeywords.Add(pair.Key);
                foreach (var alias in pair.Value)
                {
                    TargetRuneKeywords.Add(alias);
                }
            }

            IsLoaded = true;
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[CommandRuneSelfUnbalancePatch] Loaded {TargetRuneIds.Count} target rune IDs and {TargetRuneKeywords.Count} keyword aliases.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[CommandRuneSelfUnbalancePatch] Error loading configuration: {ex}");
        }
    }

    private static bool ShouldDisableUnbalanceForRune(int runeId, string runeName)
    {
        if (TargetRuneIds.Contains(runeId))
            return true;

        if (string.IsNullOrWhiteSpace(runeName))
            return false;

        string cleanName = runeName.Trim().ToLowerInvariant();

        foreach (var keyword in TargetRuneKeywords)
        {
            if (cleanName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.SpcDamageFunc))]
    [HarmonyPrefix]
    public static void BattlePlayerCharacter_SpcDamageFunc_Prefix(GSD2::BattlePlayerCharacter __instance, byte embl_no, out IntPtr __state)
    {
        __state = _activeCommandRuneCasterPtr;

        if (__instance == null || (Plugin.Config != null && !Plugin.Config.RemoveCommandRuneSelfUnbalance.Value))
            return;

        try
        {
            string runeName = string.Empty;
            var ovit = GSD2::G2_SYS.Get_ovit_data();
            if (ovit != null)
            {
                runeName = GSD2::G2_SYS.G2_item_name(ovit, 2, embl_no);
            }

            if (ShouldDisableUnbalanceForRune(embl_no, runeName))
            {
                _activeCommandRuneCasterPtr = __instance.Pointer;
            }
        }
        catch (Exception ex)
        {
            if (Plugin.Config != null && Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogWarning($"[CommandRuneSelfUnbalancePatch] Error checking SpcDamageFunc rune #{embl_no}: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(GSD2::BattlePlayerCharacter), nameof(GSD2::BattlePlayerCharacter.SpcDamageFunc))]
    [HarmonyFinalizer]
    public static void BattlePlayerCharacter_SpcDamageFunc_Finalizer(IntPtr __state)
    {
        _activeCommandRuneCasterPtr = __state;
    }

    [HarmonyPatch(typeof(GSD2::PM_DATA), nameof(GSD2::PM_DATA.StatusSet))]
    [HarmonyPrefix]
    public static bool PM_DATA_StatusSet_Prefix(GSD2::PM_DATA __instance, int status_id)
    {
        if (Plugin.Config != null && !Plugin.Config.RemoveCommandRuneSelfUnbalance.Value)
            return true;

        if (status_id == GSD2::battle_h.SC_UNVALA &&
            __instance != null &&
            _activeCommandRuneCasterPtr != IntPtr.Zero &&
            __instance.Pointer == _activeCommandRuneCasterPtr)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[CommandRuneSelfUnbalancePatch] Blocked self-inflicted Unbalance (SC_UNVALA={status_id}) for character #{__instance.chara_no}.");
            return false;
        }

        return true;
    }
}
