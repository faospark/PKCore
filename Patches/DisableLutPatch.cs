using HarmonyLib;
using UnityEngine.Rendering.PostProcessing;

namespace PKCore.Patches;

/// <summary>
/// Disables Unity Post-Processing Stack v2 Color Grading (2D/3D LUTs and tone-mapping)
/// when Plugin.Config.DisableLUT is enabled, while preserving Bloom, Depth of Field,
/// and CustomPostEffect night/event shaders.
/// </summary>
[HarmonyPatch]
public static class DisableLutPatch
{
    [HarmonyPatch(typeof(ColorGrading), nameof(ColorGrading.IsEnabledAndSupported))]
    [HarmonyPrefix]
    public static bool IsEnabledAndSupported_Prefix(ref bool __result)
    {
        if (Plugin.Config != null && Plugin.Config.DisableLUT.Value)
        {
            __result = false;
            return false;
        }

        return true;
    }
}
