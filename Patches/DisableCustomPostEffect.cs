using HarmonyLib;

namespace PKCore.Patches;

/// <summary>
/// Selectively skips CustomPostEffect.OnRenderImage for monotone/sepia flashbacks
/// while preserving nighttime (CameraNightMaterial) and combat/war effect shaders.
/// </summary>
[HarmonyPatch]
public static class DisableCustomPostEffectPatch
{
    private static bool hasPatched = false;

    public static void Initialize(Harmony harmony)
    {
        if (hasPatched)
            return;

        Plugin.Log.LogInfo("Applying ColoredIntroAndFlashbacks Patch");
        harmony.PatchAll(typeof(DisableCustomPostEffectPatch));
        hasPatched = true;
    }

    /// <summary>
    /// Prefix for CustomPostEffect.OnRenderImage - selectively skips execution only for sepia/monotone flashbacks.
    /// Preserves nighttime (CameraNightMaterial) and combat effect shaders.
    /// </summary>
    [HarmonyPatch(typeof(CustomPostEffect), nameof(CustomPostEffect.OnRenderImage))]
    [HarmonyPrefix]
    public static bool OnRenderImage_Prefix(CustomPostEffect __instance)
    {
        if (Plugin.Config == null || !Plugin.Config.ColoredIntroAndFlashbacks.Value)
            return true;

        if (__instance == null || __instance.material == null)
            return true;

        string matName = __instance.material.name;
        if (string.IsNullOrEmpty(matName))
            return true;

        // Never disable night scenes or combat/war special visual filters
        if (matName.IndexOf("Night", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            matName.IndexOf("RevColor", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        // Only skip for monotone / sepia filters (intro and flashback sequences)
        if (matName.IndexOf("Monotone", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            matName.IndexOf("Sepia", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return false;
        }

        return true;
    }
}
