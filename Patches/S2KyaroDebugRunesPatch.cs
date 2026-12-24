extern alias GSD2;

using System;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace PKCore.Patches;

/// <summary>
/// [Joke Patch] Restores the unused Kyaro Town (va12) developer debug event (Overlay_A12_Debug).
/// Fixes the case-sensitivity mismatch between area_func.g_area_func_name[27] ("Overlay_a12_Debug_Init")
/// and area_func.eventOverlayFuncTbl ("Overlay_A12_Debug_Init") and sets event_flag[0x3C] |= 0x04 on va12
/// load so Object [19] triggers Event [19], granting Bright Shield and Black Sword rune orbs.
/// </summary>
public static class S2KyaroDebugRunesPatch
{
    private const string KeyUpper = "Overlay_A12_Debug_Init";
    private const string KeyLower = "Overlay_a12_Debug_Init";
    private static bool _aliasRegistered;

    public static void Initialize(Harmony harmony)
    {
        try
        {
            harmony.PatchAll(typeof(S2KyaroDebugRunesPatch));
            Plugin.Log.LogInfo("[S2KyaroDebugRunesPatch] Initialized Kyaro (va12) Overlay_A12_Debug joke patch.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2KyaroDebugRunesPatch] Failed to patch: {ex}");
        }
    }

    public static void Update()
    {
        if (!GameDetection.IsGSD2())
            return;

        if (Keyboard.current?.f9Key?.wasPressedThisFrame == true)
        {
            if (Plugin.Config?.EnableKyaroDebugRunes == null)
                return;

            bool enabled = !Plugin.Config.EnableKyaroDebugRunes.Value;
            Plugin.Config.EnableKyaroDebugRunes.Value = enabled;
            try
            {
                Plugin.Config.EnableKyaroDebugRunes.ConfigFile.Save();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[S2KyaroDebugRunesPatch] Failed to save config: {ex.Message}");
            }

            ApplyCurrentState();
            ToastNotification.Show($"Kyaro Debug Runes: {(enabled ? "ON" : "OFF")}");
            Plugin.Log.LogInfo($"[S2KyaroDebugRunesPatch] F9 toggled EnableKyaroDebugRunes -> {(enabled ? "On" : "Off")}");
        }
    }

    public static void ApplyCurrentState()
    {
        try
        {
            var mapId = MACHICON_OnMapInitPatch.CurrentMapId;
            if (!string.IsNullOrEmpty(mapId) && mapId.StartsWith("va12", StringComparison.OrdinalIgnoreCase))
            {
                var gw = GSD2::OldSrcBase.game_work;
                if (gw != null)
                {
                    if (Plugin.Config?.EnableKyaroDebugRunes?.Value == true)
                    {
                        gw.eventFlgON(0x3C, 0x04);
                        Plugin.Log.LogInfo($"[S2KyaroDebugRunesPatch] Set event_flag[0x3C] |= 0x04 on {mapId} so Obj [19] triggers Ev [19].");
                    }
                    else
                    {
                        gw.eventFlgOFF(0x3C, 0x04);
                        Plugin.Log.LogInfo($"[S2KyaroDebugRunesPatch] Cleared event_flag[0x3C] &= ~0x04 on {mapId}.");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2KyaroDebugRunesPatch] Failed to apply event_flag[0x3C] state: {ex}");
        }
    }

    [HarmonyPatch(typeof(GSD2::MACHICON), nameof(GSD2::MACHICON.EventInit))]
    [HarmonyPostfix]
    public static void EventInit_Postfix()
    {
        if (Plugin.Config?.EnableKyaroDebugRunes?.Value != true)
            return;

        ApplyCurrentState();
    }

    [HarmonyPatch(typeof(GSD2::area_func), nameof(GSD2::area_func.GetEventOverlayFunction))]
    [HarmonyPrefix]
    public static void GetEventOverlayFunction_Prefix(int idx)
    {
        if (Plugin.Config?.EnableKyaroDebugRunes?.Value != true)
            return;

        try
        {
            if (!_aliasRegistered)
            {
                var tbl = GSD2::area_func.eventOverlayFuncTbl;
                if (tbl != null && tbl.ContainsKey(KeyUpper) && !tbl.ContainsKey(KeyLower))
                {
                    tbl[KeyLower] = tbl[KeyUpper];
                    _aliasRegistered = true;
                    Plugin.Log.LogInfo($"[S2KyaroDebugRunesPatch] Registered alias '{KeyLower}' -> '{KeyUpper}' in area_func.eventOverlayFuncTbl.");
                }
            }

            var names = GSD2::area_func.g_area_func_name;
            if (names != null && idx >= 0 && idx < names.Count && names[idx] == KeyLower)
            {
                Plugin.Log.LogInfo($"[S2KyaroDebugRunesPatch] GetEventOverlayFunction({idx}) matched '{KeyLower}' -> resolving Overlay_A12_Debug.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2KyaroDebugRunesPatch] Error in GetEventOverlayFunction prefix: {ex}");
        }
    }

    [HarmonyPatch(typeof(GSD2::EventOverlayClass.Overlay_A12_Debug), nameof(GSD2::EventOverlayClass.Overlay_A12_Debug.Entry))]
    [HarmonyPostfix]
    public static void Overlay_A12_Debug_Entry_Postfix()
    {
        Plugin.Log.LogInfo("[S2KyaroDebugRunesPatch] Executed Overlay_A12_Debug.Entry() (granted Bright Shield & Black Sword runes).");
    }
}
