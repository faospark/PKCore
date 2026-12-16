using HarmonyLib;
using UnityEngine;

namespace PKCore.Patches;

public class SpriteFilteringPatch
{
    private static bool _spriteFilteringEnabled = false;
    private static float _spriteMipmapBias = -0.5f;

    // Hook into GRSpriteRenderer to apply texture filtering
    [HarmonyPatch(typeof(GRSpriteRenderer), nameof(GRSpriteRenderer.material), MethodType.Setter)]
    [HarmonyPatch(typeof(GRSpriteRenderer), nameof(GRSpriteRenderer.Awake))]
    [HarmonyPostfix]
    static void ApplySpriteFiltering(GRSpriteRenderer __instance)
    {
        if (__instance == null || __instance._mat == null)
        {
            return;
        }

        ApplyToRenderer(__instance, _spriteFilteringEnabled);
    }

    private static void ApplyToRenderer(GRSpriteRenderer renderer, bool smooth)
    {
        var material = renderer?._mat;
        var texture = material?.mainTexture;
        if (texture == null)
            return;

        if (smooth)
        {
            texture.filterMode = FilterMode.Bilinear;
            texture.anisoLevel = 2;
            texture.mipMapBias = _spriteMipmapBias;
        }
        else
        {
            texture.filterMode = FilterMode.Point;
            texture.anisoLevel = 0;
            texture.mipMapBias = 0f;
        }
    }

    public static void Initialize()
    {
        _spriteFilteringEnabled = Plugin.Config.IsSmoothSprites;
        _spriteMipmapBias = Plugin.Config.SpriteMipmapBias.Value;
    }

    public static void RefreshLive()
    {
        _spriteFilteringEnabled = Plugin.Config.IsSmoothSprites;
        _spriteMipmapBias = Plugin.Config.SpriteMipmapBias.Value;

        var renderers = Object.FindObjectsOfType<GRSpriteRenderer>();
        if (renderers == null)
            return;

        foreach (var renderer in renderers)
        {
            if (renderer != null && renderer._mat != null)
            {
                ApplyToRenderer(renderer, _spriteFilteringEnabled);
            }
        }
    }

    public static bool GetSpriteQuality()
    {
        return _spriteFilteringEnabled;
    }
}
