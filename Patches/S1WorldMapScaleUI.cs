using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Patches to apply custom scaling and positioning to Suikoden 1 world map UI
/// Scales down the world map UI element to 0.8x with adjusted position for better visibility
/// </summary>
public class S1WorldMapScaleUIPatch
{
    private static readonly Dictionary<int, (Vector3 Scale, Vector3 Position)> _originalTransforms = new();

    public static void Initialize()
    {
        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[S1WorldMapScaleUI] Initialized (S1ScaledDownWorldMap={Plugin.Config.S1ScaledDownWorldMap.Value})");
    }

    /// <summary>
    /// Patch for when world map opens - apply transform to smap (world map UI element)
    /// This hooks into the world map scene initialization
    /// </summary>
    [HarmonyPatch(typeof(GameObject), nameof(GameObject.SetActive))]
    [HarmonyPostfix]
    public static void GameObject_SetActive_Postfix(GameObject __instance)
    {
        if (__instance == null || __instance.name != "smap")
            return;

        ApplyOrRestoreTransform(__instance);
    }

    /// <summary>
    /// Applies or restores the smap transform live when toggled in Settings.
    /// </summary>
    public static void ApplyLive()
    {
        try
        {
            var transforms = Object.FindObjectsOfType<Transform>(true);
            if (transforms == null) return;

            for (int i = 0; i < transforms.Length; i++)
            {
                var t = transforms[i];
                if (t != null && t.gameObject != null && t.gameObject.name == "smap")
                {
                    ApplyOrRestoreTransform(t.gameObject);
                }
            }
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogWarning($"[S1WorldMapScaleUI] Error during live refresh: {ex.Message}");
        }
    }

    /// <summary>
    /// Apply scale and position transformation to the world map UI element, or restore original if disabled.
    /// </summary>
    private static void ApplyOrRestoreTransform(GameObject smapObject)
    {
        try
        {
            Transform smapTransform = smapObject.transform;
            int id = smapObject.GetInstanceID();

            if (Plugin.Config.S1ScaledDownWorldMap.Value)
            {
                if (!_originalTransforms.ContainsKey(id))
                {
                    _originalTransforms[id] = (smapTransform.localScale, smapTransform.localPosition);
                }

                // Apply scale: 0.8 0.8 1
                smapTransform.localScale = new Vector3(0.8f, 0.8f, 1f);

                // Apply position: 652.0001 -355.3 0
                smapTransform.localPosition = new Vector3(652.0001f, -355.3f, 0f);

                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogInfo($"[S1WorldMapScaleUI] Applied transform to smap - scale: (0.8, 0.8, 1), position: (652.0001, -355.3, 0)");
            }
            else if (_originalTransforms.TryGetValue(id, out var orig))
            {
                smapTransform.localScale = orig.Scale;
                smapTransform.localPosition = orig.Position;

                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogInfo($"[S1WorldMapScaleUI] Restored original transform on smap");
            }
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogError($"[S1WorldMapScaleUI] Error applying transform: {ex.Message}");
        }
    }
}
