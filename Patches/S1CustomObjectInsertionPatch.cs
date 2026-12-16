extern alias GSD1;
using HarmonyLib;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;
using PKCore.Models;
using BepInEx;

namespace PKCore.Patches;

/// <summary>
/// Manages insertion of custom visual objects defined in JSON configuration for Suikoden I.
/// Reads from PKCore/Config/S1CustomObjectTexture.json.
/// </summary>
public class S1CustomObjectInsertionPatch
{
    private static readonly HashSet<int> _processedScenes = new HashSet<int>();
    private static Dictionary<string, List<DiscoveredObject>> _loadedObjects = new Dictionary<string, List<DiscoveredObject>>();
    private static bool _configLoaded = false;

    private static string GetConfigPath()
    {
        // 0. Try GameRoot/PKCore/Config/S1CustomObjectTexture.json (Primary S1 config)
        string s1GameRootPath = Path.Combine(Paths.GameRootPath, "PKCore", "Config", "S1CustomObjectTexture.json");
        if (File.Exists(s1GameRootPath)) return s1GameRootPath;

        // 1. Try BepInEx/plugins/PKCore/Config/S1CustomObjectTexture.json
        string s1PluginPath = Path.Combine(Paths.PluginPath, "PKCore", "Config", "S1CustomObjectTexture.json");
        if (File.Exists(s1PluginPath)) return s1PluginPath;

        return null;
    }

    public static void Initialize(bool enabled, Harmony harmony)
    {
        if (!enabled) return;

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo("[S1 Custom Objects] Initializing Suikoden 1 visual object insertion system...");

        LoadConfiguration();

        harmony.PatchAll(typeof(S1CustomObjectLoadHDPatch));
        harmony.PatchAll(typeof(S1CustomObjectActivatePatch));
        harmony.PatchAll(typeof(S1CustomObjectClearPatch));
        harmony.PatchAll(typeof(S1CustomObjectDestroyPatch));
    }

    private static void LoadConfiguration()
    {
        try
        {
            string configPath = GetConfigPath();
            if (string.IsNullOrEmpty(configPath))
            {
                _configLoaded = false;
                _loadedObjects = new Dictionary<string, List<DiscoveredObject>>();
                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogInfo("[S1 Custom Objects] No S1CustomObjectTexture.json found. Searched: GameRoot/PKCore/Config/, BepInEx/plugins/PKCore/Config/");
                return;
            }

            var rawDict = AssetLoader.LoadJsonSync<Dictionary<string, List<DiscoveredObject>>>(configPath);
            if (rawDict != null && rawDict.Count > 0)
            {
                _loadedObjects = rawDict;
                _configLoaded = true;
                Plugin.Log.LogInfo($"[S1 Custom Objects] Loaded {rawDict.Count} map(s) from {Path.GetFileName(configPath)}");
                foreach (var kvp in rawDict)
                    Plugin.Log.LogInfo($"[S1 Custom Objects]  → {kvp.Key}: {kvp.Value.Count} object(s)");
            }
            else
            {
                _configLoaded = false;
                _loadedObjects = new Dictionary<string, List<DiscoveredObject>>();
                Plugin.Log.LogWarning($"[S1 Custom Objects] S1CustomObjectTexture.json loaded but no maps found or empty: {configPath}");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Custom Objects] Error loading configuration: {ex.Message}");
        }
    }

    public static void ResetForNewScene()
    {
        _processedScenes.Clear();
        // Reload config on scene transition for live editing without restart
        LoadConfiguration();
    }

    internal static void TryCreateCustomObjects(GameObject sceneRoot, GSD1::MapBGManager mapBGManager)
    {
        if (sceneRoot == null) return;

        try
        {
            if (_processedScenes.Contains(sceneRoot.GetInstanceID()))
                return;

            if (!_configLoaded)
            {
                LoadConfiguration();
                if (!_configLoaded) return;
            }

            string mapId = sceneRoot.name.Replace("(Clone)", "").Trim();
            if (!_loadedObjects.ContainsKey(mapId))
                return;

            Transform objectFolder = FindObjectFolderRecursive(sceneRoot.transform);
            if (objectFolder == null)
            {
                objectFolder = sceneRoot.transform;
                Plugin.Log.LogWarning($"[S1 Custom Objects] No 'object' folder found in {sceneRoot.name} — parenting to scene root.");
            }

            GameObject customGroup = new GameObject("Custom");
            customGroup.transform.SetParent(objectFolder);
            customGroup.transform.localPosition = Vector3.zero;
            customGroup.transform.localScale = Vector3.one;
            customGroup.transform.localRotation = Quaternion.identity;

            CreateCustomObjectsForMap(mapId, customGroup.transform, mapBGManager);

            _processedScenes.Add(sceneRoot.GetInstanceID());
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Custom Objects] Error creating objects: {ex}");
        }
    }

    private static Transform FindObjectFolderRecursive(Transform parent)
    {
        if (parent.name == "object")
            return parent;

        for (int i = 0; i < parent.childCount; i++)
        {
            var result = FindObjectFolderRecursive(parent.GetChild(i));
            if (result != null)
                return result;
        }

        return null;
    }

    private static void CreateCustomObjectsForMap(string mapId, Transform customFolder, GSD1::MapBGManager mapBGManager)
    {
        List<DiscoveredObject> objects = _loadedObjects[mapId];
        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[S1 Custom Objects] Creating {objects.Count} custom objects for {mapId}...");

        int successCount = 0;
        foreach (var objData in objects)
        {
            try
            {
                var (obj, sprite, position, scale, rotation) = CreateSingleObject(objData, customFolder);
                if (obj == null) continue;

                successCount++;

                // Register with GSD1 MapBGManager.spriteHD ONLY when SortingOrder == 0 (Auto Y-Sort).
                // When a manual SortingOrder != 0 is specified, skip spriteHD registration so
                // MapBGManager.SetSpriteSortingOrder(py) does not overwrite the fixed order every frame.
                if (mapBGManager != null && objData.SortingOrder == 0)
                {
                    RegisterWithMapBGManager(obj, mapBGManager);
                }

                var srFinal = obj.GetComponent<SpriteRenderer>();
                if (srFinal != null)
                {
                    if (objData.SortingOrder != 0)
                        srFinal.sortingOrder = objData.SortingOrder;
                    else
                        srFinal.sortingOrder = -(int)(GetPixelY(objData, objData.Position?.Y ?? 0f) / 3.25f);

                    if (sprite != null)
                        srFinal.sprite = sprite;
                }

                obj.transform.localPosition = new Vector3(position.x, position.y, 0f);
                obj.transform.localScale = scale;
                obj.transform.localRotation = rotation;

                Plugin.Log.LogInfo($"[S1 Custom Objects] Spawned '{obj.name}' on {mapId}: active={obj.activeInHierarchy}, layer={LayerMask.LayerToName(obj.layer)}({obj.layer}), sortLayer={srFinal?.sortingLayerName ?? "none"}({srFinal?.sortingOrder ?? 0}), sprite={srFinal?.sprite?.name ?? "NULL"}, localPos={obj.transform.localPosition}, scale={obj.transform.localScale}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S1 Custom Objects] Failed to create object {objData.Name}: {ex.Message}");
            }
        }

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[S1 Custom Objects] Successfully created {successCount}/{objects.Count} objects");
    }

    private static (GameObject obj, Sprite sprite, Vector3 position, Vector3 scale, Quaternion rotation) CreateSingleObject(DiscoveredObject data, Transform parent)
    {
        GameObject customObj = new GameObject(data.Name);
        customObj.transform.SetParent(parent);

        Vector3 desiredPosition = data.Position != null ? data.Position.ToVector3() : Vector3.zero;
        Vector3 desiredScale = Vector3.one;
        if (data.Scale != null)
        {
            var scale = data.Scale.ToVector3();
            if (scale.x == 0) scale.x = 1;
            if (scale.y == 0) scale.y = 1;
            if (scale.z == 0) scale.z = 1;
            desiredScale = scale;
        }
        Quaternion desiredRotation = Quaternion.Euler(0, 0, data.Rotation);

        customObj.transform.localPosition = desiredPosition;
        customObj.transform.localScale = desiredScale;
        customObj.transform.localRotation = desiredRotation;

        SpriteRenderer sr = null;
        Sprite spriteToAssign = null;

        if (data.HasSpriteRenderer || !string.IsNullOrEmpty(data.Texture))
        {
            sr = customObj.AddComponent<SpriteRenderer>();
            sr.sortingOrder = data.SortingOrder;

            SpriteRenderer siblingSr = null;
            Transform searchRoot = parent.parent != null ? parent.parent : parent;
            foreach (var candidate in searchRoot.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (candidate != null && candidate != sr)
                {
                    siblingSr = candidate;
                    break;
                }
            }
            if (siblingSr == null && searchRoot.parent != null)
            {
                foreach (var candidate in searchRoot.parent.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (candidate != null && candidate != sr)
                    {
                        siblingSr = candidate;
                        break;
                    }
                }
            }

            if (siblingSr != null)
            {
                if (customObj.layer == 0)
                    customObj.layer = siblingSr.gameObject.layer;

                sr.sortingLayerID = siblingSr.sortingLayerID;
                sr.material = siblingSr.material != null
                    ? siblingSr.material
                    : new Material(Shader.Find("Sprites/Default"));
            }
            else
            {
                sr.material = new Material(Shader.Find("Sprites/Default"));
            }

            float pixelY = GetPixelY(data, desiredPosition.y);
            sr.sortingOrder = data.SortingOrder != 0
                ? data.SortingOrder
                : -(int)(pixelY / 3.25f);

            var pos = customObj.transform.localPosition;
            customObj.transform.localPosition = new Vector3(pos.x, pos.y, 0f);

            if (string.Equals(data.Texture, "DEBUG_MAGENTA", StringComparison.OrdinalIgnoreCase))
            {
                spriteToAssign = CreateDebugSprite();
                spriteToAssign.name = "DEBUG_MAGENTA";
                sr.color = Color.magenta;
            }
            else if (!string.IsNullOrEmpty(data.Texture) &&
                     !string.Equals(data.Texture, "none", StringComparison.OrdinalIgnoreCase) &&
                     data.Texture != "Native")
            {
                spriteToAssign = LoadCustomSprite(data.Texture, data.FilterMode);
                if (spriteToAssign == null)
                {
                    Plugin.Log.LogWarning($"[S1 Custom Objects] FAILED to load sprite for '{data.Texture}'.");
                    if (Plugin.Config.DetailedLogs.Value)
                    {
                        spriteToAssign = CreateDebugSprite();
                        spriteToAssign.name = "DEBUG_TEXTURE_FAIL";
                        sr.color = Color.red;
                    }
                }
            }

            if (spriteToAssign == null && Plugin.Config.DetailedLogs.Value)
            {
                spriteToAssign = CreateDebugSprite();
                spriteToAssign.name = "DEBUG_NO_TEXTURE";
                sr.color = new Color(0, 1, 1, 0.5f);
            }
        }

        if (sr != null)
        {
            AddMapSpriteHD(customObj, sr);
        }

        customObj.SetActive(data.Active);

        if (sr != null && spriteToAssign != null)
        {
            sr.sprite = spriteToAssign;
        }
        else if (spriteToAssign == null)
        {
            Plugin.Log.LogWarning($"[S1 Custom Objects] No sprite to assign for {customObj.name}");
        }

        return (customObj, spriteToAssign, desiredPosition, desiredScale, desiredRotation);
    }

    private static void AddMapSpriteHD(GameObject obj, SpriteRenderer sr)
    {
        try
        {
            var mapSpriteComponent = obj.AddComponent<MapSpriteHD>();
            mapSpriteComponent.hasSpriteRenderer = true;
            mapSpriteComponent.spriteRenderer = sr;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[S1 Custom Objects] Error adding MapSpriteHD: {ex.Message}");
        }
    }

    private static void RegisterWithMapBGManager(GameObject customObj, GSD1::MapBGManager mapBGManager)
    {
        if (customObj == null || mapBGManager == null) return;

        try
        {
            var mapSpriteHD = customObj.GetComponent<MapSpriteHD>();
            if (mapSpriteHD != null && mapBGManager.spriteHD != null)
            {
                mapBGManager.spriteHD.Add(mapSpriteHD);
                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogInfo($"[S1 Custom Objects] ✓ Registered {customObj.name} in spriteHD list (total: {mapBGManager.spriteHD.Count})");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Custom Objects] Failed to register {customObj.name}: {ex.Message}");
        }
    }

    private static Sprite LoadCustomSprite(string textureName, string filterMode = null)
    {
        try
        {
            if (textureName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                textureName.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) ||
                textureName.EndsWith(".tga", StringComparison.OrdinalIgnoreCase) ||
                textureName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            {
                textureName = textureName.Substring(0, textureName.Length - 4);
            }
            else if (textureName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
            {
                textureName = textureName.Substring(0, textureName.Length - 5);
            }

            Texture2D texture = AssetLoader.LoadTextureSync(textureName, "CustomObject");
            if (texture != null)
            {
                S2CustomObjectInsertionPatch.ApplyTextureSettingsAndBleed(texture, filterMode);

                Sprite sprite = Sprite.Create(
                    texture,
                    new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f),
                    1f
                );
                sprite.name = textureName;
                return sprite;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[S1 Custom Objects] Exception loading {textureName}: {ex.Message}");
        }

        return null;
    }

    private static Sprite CreateDebugSprite()
    {
        Texture2D texture = new Texture2D(64, 64);
        Color[] pixels = new Color[64 * 64];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
        texture.SetPixels(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 1f);
    }

    private static float GetPixelY(DiscoveredObject data, float worldY)
    {
        if (data.NativeY != 0) return data.NativeY;
        return worldY * 4f;
    }
}

[HarmonyPatch(typeof(GSD1::MapBGManager._LoadHD_d__81), "MoveNext")]
public static class S1CustomObjectLoadHDPatch
{
    [HarmonyPostfix]
    public static void Postfix(GSD1::MapBGManager._LoadHD_d__81 __instance, bool __result)
    {
        // Only act once the LoadHD coroutine finishes
        if (__result || __instance == null) return;

        var manager = __instance.node ?? __instance.__4__this;
        if (manager == null || manager.mapInfoHD == null) return;

        var sceneObj = manager.mapInfoHD.gameObject;
        if (sceneObj != null)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[S1 Custom Objects] MapBGManager.LoadHD completed for: {sceneObj.name}");

            S1CustomObjectInsertionPatch.TryCreateCustomObjects(sceneObj, manager);
        }
    }
}

[HarmonyPatch(typeof(GSD1::MapBGManager), "SetAllLayerActivate")]
public static class S1CustomObjectActivatePatch
{
    [HarmonyPostfix]
    public static void Postfix(GSD1::MapBGManager __instance, bool mode)
    {
        if (!mode || __instance == null || __instance.mapInfoHD == null) return;

        var sceneObj = __instance.mapInfoHD.gameObject;
        if (sceneObj != null)
        {
            S1CustomObjectInsertionPatch.TryCreateCustomObjects(sceneObj, __instance);
        }
    }
}

[HarmonyPatch(typeof(GSD1::MapBGManager), "Clear")]
public static class S1CustomObjectClearPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        S1CustomObjectInsertionPatch.ResetForNewScene();
    }
}

[HarmonyPatch(typeof(GSD1::MapBGManager), "DestroyBGManager")]
public static class S1CustomObjectDestroyPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        S1CustomObjectInsertionPatch.ResetForNewScene();
    }
}
