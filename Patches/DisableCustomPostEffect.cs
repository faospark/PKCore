extern alias GSD2;

using System;
using HarmonyLib;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Handles Suikoden II Colored Intro (native 108-battle flag event_flag[2] |= 0x80 on va04/va13)
/// and Colored Flashbacks (selectively bypasses CustomPostEffect.OnRenderImage for sepia/monotone
/// flashback cutscenes while preserving nighttime, combat/war filters, and RenderTexture capture).
/// </summary>
[HarmonyPatch]
public static class DisableCustomPostEffectPatch
{
    private static bool hasPatched = false;

    public static void Initialize(Harmony harmony)
    {
        if (hasPatched)
            return;

        Plugin.Log.LogInfo("Applying ColoredIntro & ColoredFlashbacks Patch");
        harmony.PatchAll(typeof(DisableCustomPostEffectPatch));
        hasPatched = true;
    }

    private static bool IsOpeningIntroMap(string mapId)
    {
        if (string.IsNullOrEmpty(mapId))
            return false;

        return mapId.StartsWith("va04", StringComparison.OrdinalIgnoreCase) ||
               mapId.StartsWith("va13", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Prefix for MACHICON.OnMapInit — sets the native 108-battle colored intro flag (event_flag[2] |= 0x80)
    /// before va04 Ev[2]/Ev[3] or va13 Ev[3] evaluate their eventForm conditions.
    /// </summary>
    [HarmonyPatch(typeof(GSD2::MACHICON), nameof(GSD2::MACHICON.OnMapInit))]
    [HarmonyPrefix]
    public static void OnMapInit_Prefix(GSD2::MACHICON __instance)
    {
        if (__instance == null || Plugin.Config == null || !Plugin.Config.ColoredIntro.Value)
            return;

        if (!GameDetection.IsGSD2())
            return;

        try
        {
            string machiName = __instance.GetMapName();
            string mapId = MACHICON_OnMapInitPatch.ParseMapIdFromMachiName(machiName) ?? machiName;
            if (!IsOpeningIntroMap(mapId))
                return;

            var eventFlags = GSD2::OldSrcBase.game_work?.event_flag;
            if (eventFlags != null && eventFlags.Length > 2 && (eventFlags[2] & 0x80) == 0)
            {
                eventFlags[2] |= 0x80;
                Plugin.Log.LogInfo($"[ColoredIntro] Set native 108-battle colored intro flag (event_flag[2] |= 0x80) on {mapId}.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[ColoredIntro] Failed to apply native colored intro flag: {ex.Message}");
        }
    }

    /// <summary>
    /// Prefix for CustomPostEffect.OnRenderImage - selectively bypasses sepia/monotone shaders
    /// for flashback cutscenes (excluding va04/va13 intro maps handled natively by ColoredIntro).
    /// Preserves nighttime (CameraNightMaterial), combat effect shaders, Unity's Blit(src, dest),
    /// and CustomPostEffect's RenderTexture freeze-frame capture/replay.
    /// </summary>
    [HarmonyPatch(typeof(CustomPostEffect), nameof(CustomPostEffect.OnRenderImage))]
    [HarmonyPrefix]
    public static bool OnRenderImage_Prefix(CustomPostEffect __instance, RenderTexture src, RenderTexture dest)
    {
        if (Plugin.Config == null || !Plugin.Config.ColoredFlashbacks.Value)
            return true;

        // Opening intro maps (va04/va13) are controlled exclusively by the native ColoredIntro option
        if (IsOpeningIntroMap(MACHICON_OnMapInitPatch.CurrentMapId))
            return true;

        if (__instance == null || __instance.material == null)
            return true;

        string matName = __instance.material.name;
        if (string.IsNullOrEmpty(matName))
            return true;

        // Never disable night scenes or combat/war special visual filters
        if (matName.IndexOf("Night", StringComparison.OrdinalIgnoreCase) >= 0 ||
            matName.IndexOf("RevColor", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        // Only skip the monotone / sepia shader (flashback sequences),
        // while preserving Unity's required Blit(src, dest) and CustomPostEffect's RenderTexture capture/replay.
        if (matName.IndexOf("Monotone", StringComparison.OrdinalIgnoreCase) >= 0 ||
            matName.IndexOf("Sepia", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            Graphics.Blit(src, dest);

            if (__instance.renderTexture != null)
            {
                Graphics.CopyTexture(__instance.renderTexture, dest);
            }
            else if (__instance.isNeedRenderTexture)
            {
                __instance.renderTexture = new RenderTexture(Screen.width, Screen.height, 32, (RenderTextureFormat)2);
                Graphics.CopyTexture(dest, __instance.renderTexture);
                __instance.isNeedRenderTexture = false;
            }

            return false;
        }

        return true;
    }
}
