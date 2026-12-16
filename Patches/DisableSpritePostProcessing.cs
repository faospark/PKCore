using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace PKCore.Patches;

public class DisableSpritePostProcessingPatch
{
    private const int SpriteLayerMask = 1 << 31; // Use layer 31 for sprites to exclude from post-processing
    private static bool _isEnabled = false;
    private static readonly Dictionary<int, int> _originalLayers = new();
    private static readonly Dictionary<int, int> _originalRenderQueues = new();

    // Hook into GRSpriteRenderer to move sprites to a non-post-processed layer
    [HarmonyPatch(typeof(GRSpriteRenderer), nameof(GRSpriteRenderer.Awake))]
    [HarmonyPostfix]
    static void SetSpriteLayer(GRSpriteRenderer __instance)
    {
        if (!_isEnabled || __instance == null || __instance.gameObject == null)
        {
            return;
        }

        ApplyLayer(__instance, true);
    }

    // Alternative approach: Disable specific post-processing effects on sprite materials
    // This runs AFTER AntiAliasingPatch to preserve anti-aliasing settings
    [HarmonyPatch(typeof(GRSpriteRenderer), nameof(GRSpriteRenderer.material), MethodType.Setter)]
    [HarmonyPriority(Priority.LowerThanNormal)] // Run after other patches (like AntiAliasing)
    [HarmonyPostfix]
    static void DisablePostProcessOnMaterial(GRSpriteRenderer __instance)
    {
        if (!_isEnabled || __instance == null || __instance._mat == null)
        {
            return;
        }

        ApplyMaterial(__instance, true);
    }

    private static void ApplyLayer(GRSpriteRenderer renderer, bool disablePostProcess)
    {
        if (renderer == null || renderer.gameObject == null)
            return;

        int id = renderer.gameObject.GetInstanceID();
        if (disablePostProcess)
        {
            if (!_originalLayers.ContainsKey(id))
                _originalLayers[id] = renderer.gameObject.layer;

            renderer.gameObject.layer = 31;
        }
        else if (_originalLayers.TryGetValue(id, out int origLayer))
        {
            renderer.gameObject.layer = origLayer;
        }
        else if (renderer.gameObject.layer == 31)
        {
            renderer.gameObject.layer = 0;
        }
    }

    private static void ApplyMaterial(GRSpriteRenderer renderer, bool disablePostProcess)
    {
        var material = renderer?._mat;
        if (material == null || !material.HasProperty("_MainTex"))
            return;

        int matId = material.GetInstanceID();
        if (disablePostProcess)
        {
            if (material.renderQueue >= 2000 && material.renderQueue < 3000)
            {
                if (!_originalRenderQueues.ContainsKey(matId))
                    _originalRenderQueues[matId] = material.renderQueue;

                material.renderQueue = 3000; // Overlay queue renders after post-processing
            }

            material.DisableKeyword("BLOOM");
            material.DisableKeyword("BLOOM_LENS_DIRT");
            material.DisableKeyword("CHROMATIC_ABERRATION");
            material.DisableKeyword("DISTORT");
            material.DisableKeyword("VIGNETTE");
            material.DisableKeyword("GRAIN");
        }
        else if (_originalRenderQueues.TryGetValue(matId, out int origQueue))
        {
            material.renderQueue = origQueue;
        }
    }

    // Ensure post-processing effects don't affect sprite renderers
    [HarmonyPatch(typeof(UnityEngine.Rendering.PostProcessing.PostProcessLayer), nameof(UnityEngine.Rendering.PostProcessing.PostProcessLayer.OnEnable))]
    [HarmonyPostfix]
    static void ConfigurePostProcessLayer(UnityEngine.Rendering.PostProcessing.PostProcessLayer __instance)
    {
        if (!_isEnabled || __instance == null)
        {
            return;
        }

        // Exclude sprite layer from post-processing volume triggers
        __instance.volumeLayer &= ~SpriteLayerMask;
    }

    public static void Initialize()
    {
        _isEnabled = Plugin.Config.IsSmoothSprites;
        if (_isEnabled)
        {
            RefreshLive();
        }
    }

    public static void RefreshLive()
    {
        _isEnabled = Plugin.Config.IsSmoothSprites;

        // Update all existing sprite renderers
        var spriteRenderers = Object.FindObjectsOfType<GRSpriteRenderer>();
        if (spriteRenderers != null)
        {
            foreach (var renderer in spriteRenderers)
            {
                if (renderer == null)
                    continue;

                ApplyLayer(renderer, _isEnabled);
                if (renderer._mat != null)
                {
                    ApplyMaterial(renderer, _isEnabled);
                }
            }
        }

        // Update existing post-process layers
        var postProcessLayers = Object.FindObjectsOfType<PostProcessLayer>();
        if (postProcessLayers != null)
        {
            foreach (var layer in postProcessLayers)
            {
                if (layer == null)
                    continue;

                if (_isEnabled)
                    layer.volumeLayer &= ~SpriteLayerMask;
                else
                    layer.volumeLayer |= SpriteLayerMask;
            }
        }
    }
}
