using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace PKCore.Patches
{
    /// <summary>
    /// Enables real SMAA (Subpixel Morphological Anti-Aliasing) using the game's post-processing system
    /// when SpriteMode is Smooth, and disables it when SpriteMode is Pixel.
    /// </summary>
    [HarmonyPatch]
    public class SMAAPatch
    {
        private static bool? _lastAppliedSmooth = null;

        /// <summary>
        /// Hook into Camera rendering to sync SMAA on non-UI game cameras.
        /// </summary>
        [HarmonyPatch(typeof(Camera), nameof(Camera.Render))]
        [HarmonyPrefix]
        public static void Camera_Render_Prefix(Camera __instance)
        {
            bool smooth = Plugin.Config.IsSmoothSprites;
            if (_lastAppliedSmooth == smooth)
                return;

            if (__instance == null || __instance.name.Contains("UI"))
                return;

            try
            {
                var postProcessLayer = __instance.GetComponent<PostProcessLayer>();
                if (postProcessLayer == null)
                    return;

                ApplyToLayer(postProcessLayer, smooth);
                _lastAppliedSmooth = smooth;
                Plugin.Log.LogInfo(smooth
                    ? "[SMAA] ✓ Enabled (Low)"
                    : "[SMAA] Disabled (Pixel mode)");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"[SMAA] Failed to update SMAA: {ex.Message}");
            }
        }

        private static void ApplyToLayer(PostProcessLayer postProcessLayer, bool smooth)
        {
            if (postProcessLayer == null)
                return;

            if (smooth)
            {
                postProcessLayer.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
                postProcessLayer.subpixelMorphologicalAntialiasing.quality = SubpixelMorphologicalAntialiasing.Quality.Low;
            }
            else
            {
                postProcessLayer.antialiasingMode = PostProcessLayer.Antialiasing.None;
            }
        }

        /// <summary>
        /// Immediately updates SMAA on all active non-UI cameras when SpriteMode changes live.
        /// </summary>
        public static void RefreshLive()
        {
            bool smooth = Plugin.Config.IsSmoothSprites;
            _lastAppliedSmooth = smooth;

            try
            {
                var cameras = Object.FindObjectsOfType<Camera>();
                if (cameras != null)
                {
                    foreach (var cam in cameras)
                    {
                        if (cam == null || cam.name.Contains("UI"))
                            continue;

                        var postProcessLayer = cam.GetComponent<PostProcessLayer>();
                        if (postProcessLayer != null)
                        {
                            ApplyToLayer(postProcessLayer, smooth);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"[SMAA] Failed to refresh SMAA live: {ex.Message}");
            }
        }
    }
}
