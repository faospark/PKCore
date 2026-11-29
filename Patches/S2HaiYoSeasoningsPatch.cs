extern alias GSD2;

using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Unlocks all 5 Hai Yo's Kitchen seasonings (Mayonnaise, Red Pepper, Sugar, Soy Sauce, Salt)
/// in memory while Hai Yo's restaurant overlay (EventOverlayClass.h_rest) is active,
/// restoring the original taste_flag byte on exit without modifying save data.
/// </summary>
public static class S2HaiYoSeasonings
{
    public static bool IsEnabled => Plugin.Config?.EnableHaiYoAllSeasonings?.Value == true;

    // Bit 0 (0x01) = No Seasoning, Bits 1..5 (0x3E) = Mayonnaise, Red Pepper, Sugar, Soy Sauce, Salt
    private const byte AllSeasoningsMask = 0x3E;

    private static bool _isSpoofed = false;
    private static byte _origTasteFlag;

    public static void Apply()
    {
        if (!GameDetection.IsGSD2() || !IsEnabled)
            return;

        var gd = GSD2::OldSrcBase.game_work?.game_data;
        if (gd == null)
            return;

        if (!_isSpoofed)
        {
            _origTasteFlag = gd.taste_flag;
            _isSpoofed = true;
            gd.taste_flag = (byte)(_origTasteFlag | AllSeasoningsMask);
            Plugin.Log.LogInfo($"[S2HaiYoSeasonings] Spoofed taste_flag in memory: 0x{_origTasteFlag:X2} -> 0x{gd.taste_flag:X2}");
        }
        else if ((gd.taste_flag & AllSeasoningsMask) != AllSeasoningsMask)
        {
            gd.taste_flag = (byte)(gd.taste_flag | AllSeasoningsMask);
        }
    }

    public static void Restore()
    {
        if (!_isSpoofed)
            return;

        var gd = GSD2::OldSrcBase.game_work?.game_data;
        if (gd != null)
        {
            gd.taste_flag = _origTasteFlag;
            Plugin.Log.LogInfo($"[S2HaiYoSeasonings] Restored taste_flag: 0x{_origTasteFlag:X2}");
        }
        _isSpoofed = false;
    }
}

[HarmonyPatch(typeof(GSD2::EventOverlayClass.h_rest), "restinit")]
public static class S2HaiYoRestInitPrefixPatch
{
    [HarmonyPrefix]
    public static void Prefix()
    {
        S2HaiYoSeasonings.Apply();
    }
}

[HarmonyPatch(typeof(GSD2::EventOverlayClass.h_rest), "SeasoningDisplay")]
public static class S2HaiYoSeasoningDisplayPrefixPatch
{
    [HarmonyPrefix]
    public static void Prefix()
    {
        S2HaiYoSeasonings.Apply();
    }
}

[HarmonyPatch(typeof(GSD2::EventOverlayClass.h_rest), "Destroy")]
public static class S2HaiYoDestroyPrefixPatch
{
    [HarmonyPrefix]
    public static void Prefix()
    {
        S2HaiYoSeasonings.Restore();
    }
}
