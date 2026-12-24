extern alias GSD2;

using System;
using HarmonyLib;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Replaces textures (e.g. Eff_tex_Summon_*.dds / .png) on Suikoden 2 HD magic/summon
/// effect prefabs right after GSD2.MagicBase.LoadHDEffect finishes loading them.
/// Hooks the parameterless MoveNext() on the coroutine state machine to avoid IL2CPP
/// Harmony trampoline issues with Nullable&lt;Vector3&gt;/Nullable&lt;Quaternion&gt; parameters on _CreateEffect.
/// </summary>
public partial class CustomTexturePatch
{
    private static readonly string[] MagicEffectTextureProperties =
    {
        "_MainTex",
        "_BaseMap"
    };

    [HarmonyPatch(typeof(GSD2::MagicBase._LoadHDEffect_d__39), nameof(GSD2::MagicBase._LoadHDEffect_d__39.MoveNext))]
    [HarmonyPostfix]
    public static void MagicBase_LoadHDEffect_MoveNext_Postfix(GSD2::MagicBase._LoadHDEffect_d__39 __instance, bool __result)
    {
        // Only run when the coroutine has just finished loading and added the prefab to loadEffectList
        if (__result || __instance == null)
            return;

        bool enableReplace = Plugin.Config.EnableCustomTextures.Value;
        bool logReplaceable = Plugin.Config.LogReplaceableTextures.Value;
        if (!enableReplace && !logReplaceable)
            return;

        try
        {
            var magic = __instance.__4__this;
            string effectName = __instance.effectName;
            if (magic == null || string.IsNullOrEmpty(effectName))
                return;

            var dict = magic.loadEffectList;
            if (dict == null || !dict.ContainsKey(effectName))
                return;

            GameObject prefab = dict[effectName];
            if (prefab == null)
                return;

            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
                return;

            int replacedCount = 0;

            for (int r = 0; r < renderers.Length; r++)
            {
                var renderer = renderers[r];
                if (renderer == null)
                    continue;

                // Handle SpriteRenderer children if present
                var sr = renderer.TryCast<SpriteRenderer>();
                if (sr != null && sr.sprite != null)
                {
                    string spriteName = CleanTextureName(sr.sprite.name);
                    if (!string.IsNullOrEmpty(spriteName))
                    {
                        if (logReplaceable)
                            LogReplaceableTexture(spriteName, "S2MagicEffect", effectName);

                        if (enableReplace && HasCustomTexture(spriteName))
                        {
                            Sprite customSprite = LoadCustomSprite(spriteName, sr.sprite);
                            if (customSprite != null)
                            {
                                sr.sprite = customSprite;
                                replacedCount++;
                                continue;
                            }
                        }
                    }
                }

                // On a loaded prefab asset, operate on sharedMaterials directly (never .materials)
                var sharedMats = renderer.sharedMaterials;
                if (sharedMats == null || sharedMats.Length == 0)
                    continue;

                for (int m = 0; m < sharedMats.Length; m++)
                {
                    var mat = sharedMats[m];
                    if (mat == null)
                        continue;

                    replacedCount += ProcessMagicEffectMaterial(mat, effectName, logReplaceable, enableReplace);
                }
            }

            if (replacedCount > 0 && Plugin.Config.DetailedLogs.Value)
            {
                Plugin.Log.LogInfo($"[S2MagicEffect] Replaced {replacedCount} texture(s) on prefab '{effectName}'");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S2MagicEffect] Error processing prefab '{__instance?.effectName}': {ex.Message}");
        }
    }

    private static int ProcessMagicEffectMaterial(Material mat, string effectName, bool logReplaceable, bool enableReplace)
    {
        int replaced = 0;

        if (mat.mainTexture != null)
        {
            string texName = CleanTextureName(mat.mainTexture.name);
            if (!string.IsNullOrEmpty(texName))
            {
                if (logReplaceable)
                    LogReplaceableTexture(texName, "S2MagicEffect", effectName);

                if (enableReplace && HasCustomTexture(texName))
                {
                    Texture2D customTex = LoadCustomTexture(texName);
                    if (customTex != null)
                    {
                        mat.mainTexture = customTex;
                        replaced++;
                        if (Plugin.Config.DetailedLogs.Value)
                            Plugin.Log.LogInfo($"[S2MagicEffect] Replaced mainTexture '{texName}' on '{effectName}'");
                    }
                }
            }
        }

        for (int p = 0; p < MagicEffectTextureProperties.Length; p++)
        {
            string prop = MagicEffectTextureProperties[p];
            if (!mat.HasProperty(prop))
                continue;

            var tex = mat.GetTexture(prop);
            if (tex == null)
                continue;

            string texName = CleanTextureName(tex.name);
            if (string.IsNullOrEmpty(texName))
                continue;

            if (logReplaceable)
                LogReplaceableTexture(texName, "S2MagicEffect", effectName);

            if (enableReplace && HasCustomTexture(texName))
            {
                Texture2D customTex = LoadCustomTexture(texName);
                if (customTex != null)
                {
                    mat.SetTexture(prop, customTex);
                    replaced++;
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[S2MagicEffect] Replaced {prop} '{texName}' on '{effectName}'");
                }
            }
        }

        return replaced;
    }
}
