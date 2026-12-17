extern alias GSD2;
using HarmonyLib;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Linq;
using PKCore.Models;
using BepInEx;

namespace PKCore.Patches;

/// <summary>
/// Manages insertion of custom objects defined in JSON configuration for Suikoden II.
/// </summary>
public class S2CustomObjectInsertionPatch
{
    private sealed class SpawnedCustomObject
    {
        public GameObject GameObject;
        public SpriteRenderer SpriteRenderer;
        public DiscoveredObject Data;
        public Sprite DaySprite;
        public Sprite NightSprite;
    }

    private static HashSet<int> _processedScenes = new HashSet<int>();
    private static Dictionary<string, List<DiscoveredObject>> _loadedObjects = new Dictionary<string, List<DiscoveredObject>>();
    private static List<SpawnedCustomObject> _spawnedObjects = new List<SpawnedCustomObject>();
    private static bool _configLoaded = false;

    // Layer 1 <-> Layer 2 native injection tracking (prevents duplicate injection on cached MACHIDAT reloads)
    private static readonly Dictionary<long, (int OrigObjCount, int OrigEvCount)> _nativeBaseCountsBySubmap = new();
    private static readonly Dictionary<(long EventDataPtr, int BankIdx), int> _nativeBaseMsgCountByBank = new();
    private static readonly Dictionary<string, int> _injectedObjIndexByName = new(StringComparer.OrdinalIgnoreCase);
    // Custom examine text registry (bypasses TextMasterData.WriteSystemText so maps without a loaded text table like vk06 work cleanly)
    private static readonly Dictionary<int, string> _customExamineTexts = new();

    internal static bool TryGetCustomExamineText(int index, out string text)
    {
        return _customExamineTexts.TryGetValue(index, out text);
    }

    // Cache for the current MapBGManagerHD instance
    private static MapBGManagerHD _currentMapBGManager = null;

    // Path to the JSON file - trying multiple locations
    private static string GetConfigPath()
    {
        // 0. Try GameRoot/PKCore/Config/S2CustomObjectTexture.json (Primary S2 config)
        string s2GameRootPath = Path.Combine(Paths.GameRootPath, "PKCore", "Config", "S2CustomObjectTexture.json");
        if (File.Exists(s2GameRootPath)) return s2GameRootPath;

        // 1. Try BepInEx/plugins/PKCore/Config/S2CustomObjectTexture.json
        string s2PluginPath = Path.Combine(Paths.PluginPath, "PKCore", "Config", "S2CustomObjectTexture.json");
        if (File.Exists(s2PluginPath)) return s2PluginPath;

        // 2. Legacy fallback: GameRoot/PKCore/Config/CustomObjectTexture.json
        string gameRootPath = Path.Combine(Paths.GameRootPath, "PKCore", "Config", "CustomObjectTexture.json");
        if (File.Exists(gameRootPath)) return gameRootPath;

        // 3. Legacy fallback: BepInEx/plugins/PKCore/Config/CustomObjectTexture.json
        string path = Path.Combine(Paths.PluginPath, "PKCore", "Config", "CustomObjectTexture.json");
        if (File.Exists(path)) return path;

        // 4. Legacy fallback: PKCore/CustomObjects/objects.json
        path = Path.Combine(Paths.PluginPath, "PKCore", "CustomObjects", "objects.json");
        if (File.Exists(path)) return path;

        return null;
    }

    public static void Initialize(bool enabled, Harmony harmony)
    {
        if (!enabled) return;

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo("[Custom Objects] Initializing object insertion system...");

        LoadConfiguration();

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[Custom Objects] Objects will be created when scenes are activated");

        // Apply patches
        harmony.PatchAll(typeof(S2CustomObjectRefleshPatch));
        harmony.PatchAll(typeof(S2CustomObjectSetMapPatch));
        harmony.PatchAll(typeof(S2CustomObjectInitPatch));
        harmony.PatchAll(typeof(S2CustomObjectEventInitPatch));
        harmony.PatchAll(typeof(S2CustomObjectSetNightPatch));
        harmony.PatchAll(typeof(S2CustomObjectClearNightPatch));
        harmony.PatchAll(typeof(S2CustomObjectGetSystemTextPatch));
        harmony.PatchAll(typeof(S2CustomObjectGetSystemTextExPatch));
    }

    // Called by MapBGManagerHDSetMapPostfix to cache the instance
    internal static void SetMapBGManagerInstance(MapBGManagerHD instance)
    {
        _currentMapBGManager = instance;
    }

    private static void LoadConfiguration()
    {
        try
        {
            string configPath = GetConfigPath();
            if (string.IsNullOrEmpty(configPath))
            {
                Plugin.Log.LogWarning("[Custom Objects] No S2CustomObjectTexture.json (or legacy CustomObjectTexture.json) found. Searched: GameRoot/PKCore/Config/, BepInEx/plugins/PKCore/Config/");
                return;
            }

            // objects.json format: { "mapId": [ {...}, {...} ], "mapId2": [...] }
            // Load as flat dictionary directly
            var rawDict = AssetLoader.LoadJsonSync<Dictionary<string, List<DiscoveredObject>>>(configPath);
            if (rawDict != null && rawDict.Count > 0)
            {
                _loadedObjects = rawDict;
                _configLoaded = true;
                Plugin.Log.LogInfo($"[Custom Objects] Loaded {rawDict.Count} map(s) from {System.IO.Path.GetFileName(configPath)}");
                foreach (var kvp in rawDict)
                    Plugin.Log.LogInfo($"[Custom Objects]  → {kvp.Key}: {kvp.Value.Count} object(s)");
            }
            else
            {
                Plugin.Log.LogWarning($"[Custom Objects] objects.json loaded but no maps found or empty: {configPath}");
            }
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogError($"[Custom Objects] Error loading configuration: {ex.Message}");
        }
    }

    public static List<DiscoveredObject> GetObjectsForMap(string mapId)
    {
        if (!_configLoaded || _loadedObjects == null) return null;
        if (_loadedObjects.TryGetValue(mapId, out var objects)) return objects;
        return null;
    }

    private static bool NeedsNativeInjection(DiscoveredObject obj)
    {
        if (obj == null) return false;
        return obj.HasCollision
            || obj.IsInteractable
            || !string.IsNullOrWhiteSpace(obj.DialogText)
            || obj.NativeX != 0
            || obj.NativeY != 0;
    }

    private static bool TryComputeMapTextBaseId(string mapId, out string baseMapKey, out int baseTextId)
    {
        baseMapKey = null;
        baseTextId = 0;
        if (string.IsNullOrWhiteSpace(mapId) || mapId.Length < 4) return false;

        string key = mapId.Trim();
        if (key.Length > 4 && key[4] == '_') key = key.Substring(0, 4);
        if (key.Length < 4) return false;

        char c0 = char.ToLowerInvariant(key[0]);
        char c1 = char.ToLowerInvariant(key[1]);
        if (c0 != 'v' || c1 < 'a' || c1 > 'z') return false;
        if (!int.TryParse(key.Substring(2, 2), out int mapNum)) return false;

        int areaNum = (c1 - 'a') + 1;
        baseMapKey = key.ToLowerInvariant();
        baseTextId = 1000000000 + areaNum * 1000000 + mapNum * 10000;
        return true;
    }

    private static string FormatS2DialogText(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        // Support standard newlines in JSON: double newline -> S2 page break (∨), single newline -> S2 line break (∠)
        return raw.Replace("\r\n", "\n").Replace("\n\n", "∨").Replace("\n", "∠");
    }

    /// <summary>
    /// Injects custom objects that opt in (HasCollision, IsInteractable, DialogText, or NativeX/Y)
    /// as native Layer 1 EVENT_OBJ + EVENT_WK examine triggers into MACHIDAT before MACHICON.EventInit builds ehuman.
    /// </summary>
    internal static void InjectNativeEventObjects(string mapId, List<DiscoveredObject> customObjects, MACHIDAT machi)
    {
        _injectedObjIndexByName.Clear();

        if (machi == null || machi.eventdata == null || customObjects == null || customObjects.Count == 0)
            return;

        var nativeCandidates = new List<DiscoveredObject>();
        for (int i = 0; i < customObjects.Count; i++)
        {
            if (NeedsNativeInjection(customObjects[i]))
                nativeCandidates.Add(customObjects[i]);
        }

        if (nativeCandidates.Count == 0) return;

        var mapEvents = machi.eventdata.mapeventdat;
        if (mapEvents == null || mapEvents.Count == 0)
        {
            Plugin.Log.LogWarning($"[Custom Objects] ⚠️ Cannot inject native objects for {mapId}: mapeventdat list is empty or null.");
            return;
        }

        // Prepare custom offsets inside an existing sce_msg bank (NEVER call banks.Add(new MessageIndex()) because MessageIndex is an IL2CPP ValueType!)
        int customBankIdx = -1;
        var msgSlotByCandidateIndex = new Dictionary<int, byte>();
        bool hasTextBase = TryComputeMapTextBaseId(mapId, out _, out int baseTextId);

        if (hasTextBase && machi.eventdata.sce_msg != null && machi.eventdata.sce_msg.Count > 0)
        {
            var banks = machi.eventdata.sce_msg;
            long edPtr = machi.eventdata.Pointer.ToInt64();

            bool anyDialog = false;
            for (int i = 0; i < nativeCandidates.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(nativeCandidates[i].DialogText))
                {
                    anyDialog = true;
                    break;
                }
            }

            if (anyDialog)
            {
                // Pick the last existing bank with a non-null msg_index and room for our custom slots
                for (int b = banks.Count - 1; b >= 0; b--)
                {
                    var bank = banks[b];
                    if (bank?.msg_index == null) continue;
                    var bankKey = (edPtr, b);
                    if (!_nativeBaseMsgCountByBank.TryGetValue(bankKey, out int origMsgCount))
                    {
                        origMsgCount = bank.msg_index.Count;
                    }
                    if (origMsgCount + nativeCandidates.Count <= 250)
                    {
                        customBankIdx = b;
                        _nativeBaseMsgCountByBank[bankKey] = origMsgCount;
                        break;
                    }
                }

                if (customBankIdx >= 0)
                {
                    var msgIndex = banks[customBankIdx].msg_index;
                    int origMsgCount = _nativeBaseMsgCountByBank[(edPtr, customBankIdx)];

                    // Trim any previously injected tail on cached MACHIDAT reload
                    while (msgIndex.Count > origMsgCount)
                    {
                        msgIndex.RemoveAt(msgIndex.Count - 1);
                    }

                    int customOffsetSeq = 0;
                    for (int i = 0; i < nativeCandidates.Count; i++)
                    {
                        var cand = nativeCandidates[i];
                        if (string.IsNullOrWhiteSpace(cand.DialogText)) continue;

                        int slotIdx = msgIndex.Count;
                        if (slotIdx > 254) break;

                        int offset = 9000 + customOffsetSeq;
                        int fullTextId = baseTextId + offset;
                        string formatted = FormatS2DialogText(cand.DialogText);

                        msgIndex.Add(offset);
                        _customExamineTexts[fullTextId] = formatted;
                        msgSlotByCandidateIndex[i] = (byte)slotIdx;
                        customOffsetSeq++;
                    }
                }
            }
        }

        // If mapId specifies a submap suffix (e.g. vk06_00), only inject into that submap
        int targetSubmap = -1;
        if (!string.IsNullOrEmpty(mapId) && mapId.Length >= 7 && mapId[4] == '_')
        {
            if (int.TryParse(mapId.Substring(5, 2), out int parsedSub) && parsedSub >= 0 && parsedSub < mapEvents.Count)
            {
                targetSubmap = parsedSub;
            }
        }

        int totalInjectedObjs = 0;
        int totalInjectedEvs = 0;

        for (int s = 0; s < mapEvents.Count; s++)
        {
            if (targetSubmap >= 0 && s != targetSubmap) continue;
            var mapData = mapEvents[s];
            if (mapData == null || mapData.eventobj == null) continue;

            long subPtr = mapData.Pointer.ToInt64();
            if (!_nativeBaseCountsBySubmap.TryGetValue(subPtr, out var baseCounts))
            {
                baseCounts = (mapData.eventobj.Length, mapData.eventdat != null ? mapData.eventdat.Length : 0);
                _nativeBaseCountsBySubmap[subPtr] = baseCounts;
            }

            int origObjCount = baseCounts.OrigObjCount;
            int origEvCount = baseCounts.OrigEvCount;

            // Clamp to byte max for ehuman indexing (8 + objIdx <= 255 => objIdx <= 247)
            int maxAdd = Math.Max(0, 247 - origObjCount);
            int addCount = Math.Min(nativeCandidates.Count, maxAdd);
            if (addCount == 0) continue;

            var oldObjs = mapData.eventobj;
            var newObjs = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<EVENT_OBJ>(origObjCount + addCount);
            for (int i = 0; i < origObjCount && i < oldObjs.Length; i++)
            {
                newObjs[i] = oldObjs[i];
            }

            var examineEntries = new List<(int objIdx, byte msgSlot)>();

            for (int i = 0; i < addCount; i++)
            {
                var copy = nativeCandidates[i];
                int newObjIdx = origObjCount + i;
                var no = new EVENT_OBJ();

                no.x = copy.NativeX;
                no.y = copy.NativeY;
                no.w = copy.NativeW;
                no.h = copy.NativeH;

                // Default to otyp=4 (vanilla invisible collision/interact zone, ano=0, fpno=0) when FaceNo==0
                // so Layer 2 custom HD sprite provides the visual without Layer 1 trying to index a PS1 prop graphic
                no.otyp = copy.ObjectType > 0 ? copy.ObjectType : (copy.FaceNo > 0 ? (byte)1 : (byte)4);
                no.wt = copy.WalkType > 0 ? copy.WalkType : (byte)255;
                no.spd = copy.Speed > 0 ? copy.Speed : (byte)4;
                no.fpno = copy.FaceNo;
                no.ano = copy.AnimationNo;
                no.ozok = copy.RenderGroup > 0 ? copy.RenderGroup : (ushort)2;
                no.pri = copy.Priority;
                no.disp = (byte)(copy.Active ? 1 : 0);
                no.ityp = copy.InteractType > 0 ? copy.InteractType : (byte)((copy.IsInteractable || !string.IsNullOrWhiteSpace(copy.DialogText)) ? 1 : 0);

                newObjs[newObjIdx] = no;
                totalInjectedObjs++;

                if (!string.IsNullOrEmpty(copy.Name) && !_injectedObjIndexByName.ContainsKey(copy.Name))
                {
                    _injectedObjIndexByName[copy.Name] = newObjIdx;
                }

                if (customBankIdx >= 0 && msgSlotByCandidateIndex.TryGetValue(i, out byte msgSlot))
                {
                    examineEntries.Add((newObjIdx, msgSlot));
                }
            }

            mapData.eventobj = newObjs;
            mapData.okaz = (byte)newObjs.Length;

            // Append native examine EVENT_WK entries for objects with DialogText
            if (examineEntries.Count > 0 && mapData.eventdat != null)
            {
                var oldEvs = mapData.eventdat;
                var newEvs = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<GSD2::EVENT_WK>(origEvCount + examineEntries.Count);
                for (int i = 0; i < origEvCount && i < oldEvs.Length; i++)
                {
                    newEvs[i] = oldEvs[i];
                }

                for (int i = 0; i < examineEntries.Count; i++)
                {
                    var (objIdx, msgSlot) = examineEntries[i];
                    byte ehumanIdx = (byte)(8 + objIdx);
                    var ev = new GSD2::EVENT_WK();
                    ev.etyp = 1; // Confirm / Interact trigger
                    ev.eventForm = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(new byte[]
                    {
                        5, ehumanIdx, 255, 254
                    });
                    ev.eventCom = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(new byte[]
                    {
                        24, ehumanIdx, (byte)customBankIdx, msgSlot, 255, 254, 204, 204, 204, 204
                    });
                    newEvs[origEvCount + i] = ev;
                    totalInjectedEvs++;
                }

                mapData.eventdat = newEvs;
                mapData.evkaz = (ushort)newEvs.Length;
            }
        }

        Plugin.Log.LogInfo($"[Custom Objects] Natively injected {nativeCandidates.Count} object(s) ({totalInjectedObjs} submap slots, {totalInjectedEvs} examine events) into {mapId} MACHIDAT.");
    }

    /// <summary>
    /// Try to create custom objects in the given scene GameObject.
    /// Called from MapBGManagerHDSetMapPostfix when SetMap fires.
    /// </summary>
    public static void TryCreateCustomObjects(GameObject sceneRoot)
    {
        try
        {
            // Only create custom objects once per scene instance
            if (_processedScenes.Contains(sceneRoot.GetInstanceID()))
            {
                return;
            }

            if (!_configLoaded)
            {
                // Try loading again just in case it was created late
                LoadConfiguration();
                if (!_configLoaded) return;
            }

            string mapId = sceneRoot.name.Replace("(Clone)", "").Trim();

            if (!_loadedObjects.ContainsKey(mapId))
            {
                // Fallback to MACHICON CurrentMapId in case sceneRoot.name has a suffix/prefix
                string currentMapId = MACHICON_OnMapInitPatch.CurrentMapId;
                if (!string.IsNullOrEmpty(currentMapId) && _loadedObjects.ContainsKey(currentMapId))
                {
                    mapId = currentMapId;
                }
                else
                {
                    // No objects for this map
                    return;
                }
            }

            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[Custom Objects] Finding object folder in scene: {sceneRoot.name}");

            Transform objectFolder = FindObjectFolderInScene(sceneRoot.transform);
            if (objectFolder == null)
            {
                // Fallback: parent directly to sceneRoot
                objectFolder = sceneRoot.transform;
                Plugin.Log.LogWarning($"[Custom Objects] No 'object' folder found in {sceneRoot.name} — parenting to scene root.");
            }

            // Create a "Custom" group folder under the target folder
            GameObject customGroup = new GameObject("Custom");
            customGroup.transform.SetParent(objectFolder);
            customGroup.transform.localPosition = Vector3.zero;
            customGroup.transform.localScale = Vector3.one;
            customGroup.transform.localRotation = Quaternion.identity;

            Transform customFolder = customGroup.transform;

            // Use cached MapBGManagerHD or resolve directly via typed FindObjectOfType
            MapBGManagerHD activeManager = _currentMapBGManager;
            if (activeManager == null)
            {
                activeManager = UnityEngine.Object.FindObjectOfType<MapBGManagerHD>();
                if (activeManager != null)
                {
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo("[Custom Objects] Resolved MapBGManagerHD directly via FindObjectOfType<MapBGManagerHD>");
                }
                else
                {
                    Plugin.Log.LogWarning("[Custom Objects] Failed to find MapBGManagerHD in the scene!");
                }
            }

            // Spawn visual GameObjects for all custom objects in this map
            CreateCustomObjectsForMap(mapId, customFolder, activeManager);

            _processedScenes.Add(sceneRoot.GetInstanceID());
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogError($"[Custom Objects] Error creating objects: {ex}");
        }
    }

    public static void ResetForNewScene()
    {
        _processedScenes.Clear();
        _spawnedObjects.Clear();
        // Reload config on new scene allows live editing without restart
        LoadConfiguration();
    }

    internal static void ApplyTimeOfDayState(bool isNight)
    {
        if (_spawnedObjects.Count == 0) return;

        for (int i = _spawnedObjects.Count - 1; i >= 0; i--)
        {
            var entry = _spawnedObjects[i];
            if (entry.GameObject == null)
            {
                _spawnedObjects.RemoveAt(i);
                continue;
            }

            ApplyTimeOfDayToEntry(entry, isNight);
        }
    }

    private static void ApplyTimeOfDayToEntry(SpawnedCustomObject entry, bool isNight)
    {
        if (entry == null || entry.GameObject == null || entry.Data == null) return;

        bool timeMatches = IsVisibleForTimeOfDay(entry.Data.TimeOfDay, isNight);
        bool shouldBeActive = entry.Data.Active && timeMatches;
        if (entry.GameObject.activeSelf != shouldBeActive)
        {
            entry.GameObject.SetActive(shouldBeActive);
        }

        if (entry.SpriteRenderer != null)
        {
            Sprite targetSprite = (isNight && entry.NightSprite != null) ? entry.NightSprite : entry.DaySprite;
            if (targetSprite != null && entry.SpriteRenderer.sprite != targetSprite)
            {
                entry.SpriteRenderer.sprite = targetSprite;
            }
        }
    }

    private static bool IsVisibleForTimeOfDay(string timeOfDay, bool isNight)
    {
        if (string.IsNullOrWhiteSpace(timeOfDay) ||
            string.Equals(timeOfDay, "Any", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(timeOfDay, "Night", StringComparison.OrdinalIgnoreCase))
        {
            return isNight;
        }

        if (string.Equals(timeOfDay, "Day", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(timeOfDay, "Morning", StringComparison.OrdinalIgnoreCase))
        {
            return !isNight;
        }

        return true;
    }


    private static Transform FindObjectFolderInScene(Transform sceneRoot)
    {
        // Search recursively in the scene root for "object" folder
        // For efficiency, we assume it's relatively shallow
        return FindObjectFolderRecursive(sceneRoot);
    }

    private static Transform FindObjectFolderRecursive(Transform parent)
    {
        if (parent.name == "object")
        {
            return parent;
        }

        for (int i = 0; i < parent.childCount; i++)
        {
            var result = FindObjectFolderRecursive(parent.GetChild(i));
            if (result != null)
            {
                return result;
            }
        }

        return null;
    }

    private static void CreateCustomObjectsForMap(string mapId, Transform objectFolder, MapBGManagerHD mapBGManager)
    {
        List<DiscoveredObject> objects = _loadedObjects[mapId];
        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[Custom Objects] Creating {objects.Count} custom objects for {mapId}...");

        bool isNight = mapBGManager != null && mapBGManager.IsNight;
        int successCount = 0;
        foreach (var objData in objects)
        {
            try
            {
                var (obj, sprite, nightSprite, position, scale, rotation) = CreateSingleObject(objData, objectFolder);
                if (obj != null)
                {
                    successCount++;

                    // Diagnostic logging for visibility debugging
                    if (Plugin.Config.DetailedLogs.Value)
                    {
                        Plugin.Log.LogInfo($"[Custom Objects] Object '{obj.name}' state:");
                        Plugin.Log.LogInfo($"  - Active: {obj.activeSelf}");
                        Plugin.Log.LogInfo($"  - Position: {obj.transform.position}");
                        Plugin.Log.LogInfo($"  - Local Position: {obj.transform.localPosition}");
                        Plugin.Log.LogInfo($"  - Parent: {obj.transform.parent?.name ?? "null"}");

                        var sr = obj.GetComponent<SpriteRenderer>();
                        if (sr != null)
                        {
                            Plugin.Log.LogInfo($"  - SpriteRenderer enabled: {sr.enabled}");
                            Plugin.Log.LogInfo($"  - Sprite BEFORE re-assignment: {sr.sprite?.name ?? "null"}");
                            Plugin.Log.LogInfo($"  - Sorting Layer: {sr.sortingLayerName} ({sr.sortingLayerID})");
                            Plugin.Log.LogInfo($"  - Sorting Order: {sr.sortingOrder}");
                            Plugin.Log.LogInfo($"  - Color: {sr.color}");
                        }
                    }

                    // Register with MapBGManagerHD ONLY when SortingOrder == 0 (Auto Y-Sort).
                    // When a manual SortingOrder != 0 is specified, skip sprites registration so
                    // MapBGManagerHD.SetSpriteSortingOrder(py) does not overwrite the fixed order every frame.
                    if (mapBGManager != null && objData.SortingOrder == 0)
                    {
                        RegisterWithMapBGManager(obj, mapBGManager);
                    }

                    // Re-apply Y-based sortingOrder after MapSpriteHD.Awake() may have overridden it.
                    // Use pixel-space Y (NativeY if set, else Position.Y × HDScale) to match
                    // the same formula the game uses for characters in RefleshObject/SetSpriteSortingOrder.
                    var srFinal = obj.GetComponent<SpriteRenderer>();
                    if (srFinal != null && objData.SortingOrder != 0)
                        srFinal.sortingOrder = objData.SortingOrder;
                    else if (srFinal != null)
                        srFinal.sortingOrder = -(int)(GetPixelY(objData, objData.Position.Y) / 3.25f);

                    // RE-ASSIGN SPRITE AFTER ALL INITIALIZATION
                    // This is the final fix - sprite gets cleared somewhere, so we re-assign it last
                    Sprite initialSprite = (isNight && nightSprite != null) ? nightSprite : sprite;
                    if (initialSprite != null)
                    {
                        var sr = obj.GetComponent<SpriteRenderer>();
                        if (sr != null)
                        {
                            sr.sprite = initialSprite;
                            if (Plugin.Config.DetailedLogs.Value)
                                Plugin.Log.LogInfo($"[Custom Objects] ✓✓ FINAL sprite re-assignment for {obj.name}: {initialSprite.name}");

                            if (Plugin.Config.DetailedLogs.Value)
                            {
                                Plugin.Log.LogInfo($"  - Sprite AFTER final re-assignment: {sr.sprite?.name ?? "null"}");
                            }
                        }
                    }

                    // RE-APPLY TRANSFORM AFTER ALL INITIALIZATION (Z = 0 matches native map sprites)
                    obj.transform.localPosition = new Vector3(position.x, position.y, 0f);
                    obj.transform.localScale = scale;
                    obj.transform.localRotation = rotation;

                    var spawned = new SpawnedCustomObject
                    {
                        GameObject = obj,
                        SpriteRenderer = obj.GetComponent<SpriteRenderer>(),
                        Data = objData,
                        DaySprite = sprite,
                        NightSprite = nightSprite
                    };
                    _spawnedObjects.Add(spawned);
                    ApplyTimeOfDayToEntry(spawned, isNight);

                    var srCheck = spawned.SpriteRenderer;
                    Plugin.Log.LogInfo($"[Custom Objects] Spawned '{obj.name}' on {mapId}: active={obj.activeInHierarchy}, isNight={isNight}, timeOfDay={objData.TimeOfDay ?? "Any"}, layer={LayerMask.LayerToName(obj.layer)}({obj.layer}), sortLayer={srCheck?.sortingLayerName ?? "none"}({srCheck?.sortingOrder ?? 0}), sprite={srCheck?.sprite?.name ?? "NULL"}, localPos={obj.transform.localPosition}, scale={obj.transform.localScale}");

                    if (Plugin.Config.DetailedLogs.Value)
                    {
                        Plugin.Log.LogInfo($"[Custom Objects] ✓✓ FINAL transform re-application for {obj.name}:");
                        Plugin.Log.LogInfo($"  - Position: {obj.transform.localPosition}");
                        Plugin.Log.LogInfo($"  - Scale: {scale}");
                        Plugin.Log.LogInfo($"  - Rotation: {rotation.eulerAngles}");
                    }
                }
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"[Custom Objects] Failed to create object {objData.Name}: {ex.Message}");
            }
        }

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[Custom Objects] Successfully created {successCount}/{objects.Count} objects");
    }

    private static (GameObject obj, Sprite sprite, Sprite nightSprite, Vector3 position, Vector3 scale, Quaternion rotation) CreateSingleObject(DiscoveredObject data, Transform parent)
    {
        // Create GameObject
        GameObject customObj = new GameObject(data.Name);
        customObj.transform.SetParent(parent);

        // Store desired transform values to re-apply later (after MapSpriteHD interference)
        Vector3 desiredPosition;
        Vector3 desiredScale;
        Quaternion desiredRotation;

        // Transform
        if (data.Position != null)
            desiredPosition = data.Position.ToVector3();
        else
            desiredPosition = Vector3.zero;

        if (data.Scale != null)
        {
            var scale = data.Scale.ToVector3();
            // Prevent zero scale (causes invisible objects)
            if (scale.x == 0) scale.x = 1;
            if (scale.y == 0) scale.y = 1;
            if (scale.z == 0) scale.z = 1;
            desiredScale = scale;
        }
        else
            desiredScale = Vector3.one;

        desiredRotation = Quaternion.Euler(0, 0, data.Rotation);

        // Log native EVENT_OBJ fields if specified (for modder verification)
        if (Plugin.Config.DetailedLogs.Value && (data.NativeX != 0 || data.NativeY != 0 || data.ObjectType != 0 || data.FaceNo != 0))
        {
            Plugin.Log.LogInfo($"[Custom Objects] Native fields for '{data.Name}': " +
                $"otyp={data.ObjectType} wt={data.WalkType} ityp={data.InteractType} " +
                $"fpno={data.FaceNo} disp={data.Disp} " +
                $"x={data.NativeX} y={data.NativeY} w={data.NativeW} h={data.NativeH}");
        }

        // Apply transform initially (will be re-applied later)
        customObj.transform.localPosition = desiredPosition;
        customObj.transform.localScale = desiredScale;
        customObj.transform.localRotation = desiredRotation;


        // (Layer and Tag are not stored; custom objects use default layer/tag)

        // SpriteRenderer
        SpriteRenderer sr = null;
        Sprite spriteToAssign = null; // Store sprite reference to assign AFTER MapSpriteHD component
        Sprite nightSpriteToAssign = null;

        if (data.HasSpriteRenderer || !string.IsNullOrEmpty(data.Texture) || !string.IsNullOrEmpty(data.NightTexture))
        {
            sr = customObj.AddComponent<SpriteRenderer>();
            sr.sortingOrder = data.SortingOrder;

            // Attempt to copy Layer, Sorting Layer, AND Material from a real map sibling.
            // Must search parent.parent ("object" folder) and skip sr itself, because customObj
            // is already a child of parent ("Custom") and GetComponentInChildren would return sr.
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
                // Copy the GameObject Layer (Physics/Rendering Layer) from sibling
                // This is CRITICAL if the camera Culling Mask excludes "Default" (Layer 0)
                if (customObj.layer == 0) // Only override if not set in JSON
                {
                    customObj.layer = siblingSr.gameObject.layer;
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[Custom Objects] Copied GameObject Layer from {siblingSr.name}: {LayerMask.LayerToName(customObj.layer)} ({customObj.layer})");
                }

                sr.sortingLayerID = siblingSr.sortingLayerID;

                // Copy the material from the sibling to ensure compatibility
                if (siblingSr.material != null)
                {
                    sr.material = siblingSr.material;
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[Custom Objects] Copied material from {siblingSr.name}: {siblingSr.material.name} (shader: {siblingSr.material.shader.name})");
                }
                else
                {
                    // Fallback if sibling has no material
                    sr.material = new Material(Shader.Find("Sprites/Default"));
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[Custom Objects] Sibling has no material, using Sprites/Default");
                }

                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogInfo($"[Custom Objects] Copied Sorting Layer from {siblingSr.name}: {sr.sortingLayerName} ({sr.sortingLayerID})");
            }
            else
            {
                // No sibling found, force standard shader
                sr.material = new Material(Shader.Find("Sprites/Default"));
                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogInfo($"[Custom Objects] No sibling found, using Sprites/Default");
            }

            // Use the SortingOrder from the JSON. If 0, derive from pixel-space Y using the
            // same formula the game uses (verified: char at pixelY≈1200 → sortingOrder=-369
            // matching -(int)(pixelY / 3.25)).
            // IMPORTANT: desiredPosition.y is in Unity world units — multiply by HDScale to get
            // pixel Y so our depth is comparable to character sortingOrders from RefleshObject.
            float pixelY = GetPixelY(data, desiredPosition.y);
            if (data.SortingOrder != 0)
                sr.sortingOrder = data.SortingOrder;
            else
                sr.sortingOrder = -(int)(pixelY / 3.25f);

            // Keep Z = 0 to match native map objects and let 2D sortingOrder control depth cleanly.
            var pos = customObj.transform.localPosition;
            customObj.transform.localPosition = new Vector3(pos.x, pos.y, 0f);


            // Handle texture - Load sprite but don't assign yet (assign after activation)
            if (string.Equals(data.Texture, "DEBUG_MAGENTA", StringComparison.OrdinalIgnoreCase))
            {
                spriteToAssign = CreateDebugSprite();
                spriteToAssign.name = "DEBUG_MAGENTA";
                sr.color = Color.magenta;
            }
            else if (!string.IsNullOrEmpty(data.Texture) && data.Texture.ToLower() != "none" && data.Texture != "Native")
            {
                spriteToAssign = LoadCustomSprite(data.Texture, data.FilterMode);
                if (spriteToAssign != null)
                {
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[Custom Objects] Loaded sprite '{spriteToAssign.name}' for {customObj.name}");
                }
                else
                {
                    Plugin.Log.LogWarning($"[Custom Objects] FAILED to load sprite for '{data.Texture}'.");
                    // Only use debug sprite if enabled
                    if (Plugin.Config.DetailedLogs.Value)
                    {
                        spriteToAssign = CreateDebugSprite();
                        spriteToAssign.name = "DEBUG_TEXTURE_FAIL";
                        sr.color = Color.red;
                    }
                }
            }

            // Optional night-variant texture
            if (!string.IsNullOrEmpty(data.NightTexture) &&
                !string.Equals(data.NightTexture, "none", StringComparison.OrdinalIgnoreCase) &&
                data.NightTexture != "Native")
            {
                nightSpriteToAssign = LoadCustomSprite(data.NightTexture, data.FilterMode);
                if (nightSpriteToAssign != null)
                {
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[Custom Objects] Loaded night sprite '{nightSpriteToAssign.name}' for {customObj.name}");
                }
                else
                {
                    Plugin.Log.LogWarning($"[Custom Objects] FAILED to load night sprite for '{data.NightTexture}'.");
                }
            }

            // Fallback for "none" texture
            if (spriteToAssign == null && nightSpriteToAssign == null && Plugin.Config.DetailedLogs.Value)
            {
                spriteToAssign = CreateDebugSprite();
                spriteToAssign.name = "DEBUG_NO_TEXTURE";
                sr.color = new Color(0, 1, 1, 0.5f); // Cyan
            }
        }

        // MapSpriteHD Component — required for RegisterWithMapBGManager to add our object to
        // MapBGManagerHD.sprites, which makes SetSpriteSortingOrder(py) update our depth every frame.
        if (sr != null)
        {
            AddMapSpriteHD(customObj, sr, data);
        }


        // Active state - activate BEFORE assigning sprite (activation may clear sprite)
        customObj.SetActive(data.Active);

        // NOW assign the sprite AFTER object is activated
        if (sr != null && spriteToAssign != null)
        {
            sr.sprite = spriteToAssign;
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[Custom Objects] ✓ Assigned sprite '{spriteToAssign.name}' to {customObj.name} AFTER activation");

            if (Plugin.Config.DetailedLogs.Value)
            {
                Plugin.Log.LogInfo($"[Custom Objects] VERIFY: sr.sprite after final assignment: {(sr.sprite != null ? $"EXISTS (name='{sr.sprite.name}')" : "NULL")}");
                if (sr.sprite != null)
                {
                    Plugin.Log.LogInfo($"[Custom Objects]   - Sprite texture: {(sr.sprite.texture != null ? $"{sr.sprite.texture.name} ({sr.sprite.texture.width}x{sr.sprite.texture.height})" : "NULL")}");
                    Plugin.Log.LogInfo($"[Custom Objects]   - Sprite rect: {sr.sprite.rect}");
                    Plugin.Log.LogInfo($"[Custom Objects]   - Sprite bounds: {sr.sprite.bounds}");
                }
            }
        }
        else
        {
            if (spriteToAssign == null)
                Plugin.Log.LogWarning($"[Custom Objects] No sprite to assign for {customObj.name}");
        }

        // Return the created object, sprites, AND transform data for re-assignment
        return (customObj, spriteToAssign, nightSpriteToAssign, desiredPosition, desiredScale, desiredRotation);
    }

    private static void AddMapSpriteHD(GameObject obj, SpriteRenderer sr, DiscoveredObject data)
    {
        try
        {
            // Component 1: visual sprite — linked to MapBGManagerHD.sprites
            var mapSpriteComponent = obj.AddComponent<MapSpriteHD>();
            mapSpriteComponent.hasSpriteRenderer = true;
            mapSpriteComponent.spriteRenderer = sr;

            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[Custom Objects] Added MapSpriteHD component to {obj.name}");
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogWarning($"[Custom Objects] Error adding Map components: {ex.Message}");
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

            // Use AssetLoader for unified and optimized loading (supports .dds, .png, .tga, .jpg)
            Texture2D texture = AssetLoader.LoadTextureSync(textureName, "CustomObject");

            if (texture != null)
            {
                ApplyTextureSettingsAndBleed(texture, filterMode);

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
        catch (System.Exception ex)
        {
            Plugin.Log.LogError($"[Custom Objects] Exception loading {textureName}: {ex.Message}");
        }

        return null;
    }

    public static void ApplyTextureSettingsAndBleed(Texture2D texture, string filterMode)
    {
        if (texture == null) return;

        texture.wrapMode = TextureWrapMode.Clamp;
        if (string.Equals(filterMode, "Point", StringComparison.OrdinalIgnoreCase))
        {
            texture.filterMode = FilterMode.Point;
            texture.anisoLevel = 0;
        }
        else if (string.Equals(filterMode, "Trilinear", StringComparison.OrdinalIgnoreCase))
        {
            texture.filterMode = FilterMode.Trilinear;
        }
        else
        {
            texture.filterMode = FilterMode.Bilinear;
        }

        // Prevent white halo/fringe on transparent edges under bilinear filtering by bleeding
        // neighboring opaque RGB into adjacent alpha==0 pixels (readable uncompressed textures only).
        try
        {
            if (!texture.isReadable) return;
            var fmt = texture.format;
            if (fmt != TextureFormat.RGBA32 && fmt != TextureFormat.ARGB32) return;

            int w = texture.width;
            int h = texture.height;
            var pixels = texture.GetPixels32();
            if (pixels == null || pixels.Length != w * h) return;

            bool modified = false;
            var copy = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) copy[i] = pixels[i];

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int idx = row + x;
                    if (pixels[idx].a != 0) continue;

                    int rSum = 0, gSum = 0, bSum = 0, count = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = y + dy;
                        if (ny < 0 || ny >= h) continue;
                        int nrow = ny * w;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx;
                            if (nx < 0 || nx >= w) continue;
                            var nb = pixels[nrow + nx];
                            if (nb.a > 0)
                            {
                                rSum += nb.r;
                                gSum += nb.g;
                                bSum += nb.b;
                                count++;
                            }
                        }
                    }

                    if (count > 0)
                    {
                        copy[idx] = new Color32((byte)(rSum / count), (byte)(gSum / count), (byte)(bSum / count), 0);
                        modified = true;
                    }
                }
            }

            if (modified)
            {
                texture.SetPixels32(copy);
                texture.Apply(false, false);
            }
        }
        catch { }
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

    private static void RegisterWithMapBGManager(GameObject customObj, MapBGManagerHD mapBGManager)
    {
        if (customObj == null || mapBGManager == null) return;

        try
        {
            // --- 1. Register to sprites list (visual) ---
            var mapSpriteHD = customObj.GetComponent<MapSpriteHD>();
            if (mapSpriteHD != null && mapBGManager.sprites != null)
            {
                mapBGManager.sprites.Add(mapSpriteHD);
                if (Plugin.Config.DetailedLogs.Value)
                    Plugin.Log.LogInfo($"[Custom Objects] ✓ Registered {customObj.name} in sprites list (total: {mapBGManager.sprites.Count})");
            }
        }
        catch (System.Exception ex)
        {
            Plugin.Log.LogError($"[Custom Objects] Failed to register {customObj.name}: {ex.Message}");
            if (Plugin.Config.DetailedLogs.Value)
            {
                Plugin.Log.LogError($"[Custom Objects] Stack trace: {ex.StackTrace}");
            }
        }
    }

    /// <summary>
    /// Returns the game's HD scale factor (world units → pixel conversion).
    /// HDScale is a static int on MapBGManagerHD. Falls back to 4 if unavailable.
    /// </summary>
    private static int _cachedHDScale = -1;
    private static int GetHDScale()
    {
        if (_cachedHDScale > 0) return _cachedHDScale;
        try
        {
            int scale = MapBGManagerHD.HDScale;
            if (scale > 0)
            {
                _cachedHDScale = scale;
                return _cachedHDScale;
            }
        }
        catch { }
        _cachedHDScale = 4;
        return _cachedHDScale;
    }

    /// <summary>
    /// Converts a DiscoveredObject's position to pixel-space Y for depth sorting.
    /// Prefers NativeY (directly in pixel coords). Falls back to Position.Y × HDScale.
    /// </summary>
    private static float GetPixelY(DiscoveredObject data, float worldY)
    {
        if (data.NativeY != 0) return data.NativeY;
        return worldY * GetHDScale();
    }
}

[HarmonyPatch(typeof(MapBGManagerHD), "RefleshObject")]
public static class S2CustomObjectRefleshPatch
{
    [HarmonyPostfix]
    public static void Postfix(int id, Vector2 pos, bool isVisible, int an, int eventMapNo, bool isInitVisible)
    {
        // Reserved for per-object diagnostic hooks
    }
}

[HarmonyPatch(typeof(MapBGManagerHD), "SetMap")]
public static class S2CustomObjectSetMapPatch
{
    [HarmonyPostfix]
    public static void Postfix(MapBGManagerHD __instance, GSD2::MAP map, GameObject obj)
    {
        S2CustomObjectInsertionPatch.SetMapBGManagerInstance(__instance);
        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[Custom Objects] Cached MapBGManagerHD instance from SetMap() Postfix");

        if (obj != null)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[Custom Objects] SetMap fired for: {obj.name}");

            S2CustomObjectInsertionPatch.TryCreateCustomObjects(obj);
        }
    }
}

// MapBGManagerHD.<Load>d__29.MoveNext calls Init() (not SetMap) after instantiating __instance.asset.
[HarmonyPatch(typeof(MapBGManagerHD), "Init")]
public static class S2CustomObjectInitPatch
{
    [HarmonyPostfix]
    public static void Postfix(MapBGManagerHD __instance)
    {
        if (__instance == null) return;
        S2CustomObjectInsertionPatch.SetMapBGManagerInstance(__instance);

        var obj = __instance.asset;
        if (obj != null)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[Custom Objects] MapBGManagerHD.Init fired for: {obj.name}");

            S2CustomObjectInsertionPatch.TryCreateCustomObjects(obj);
        }
    }
}

// MACHICON.EventInit() builds EVENTCON.ehuman from MACHIDAT.eventdata.mapeventdat[].eventobj.
// Hooking as a Prefix ensures injected EVENT_OBJ & EVENT_WK entries exist BEFORE ehuman is constructed.
[HarmonyPatch(typeof(MACHICON), "EventInit")]
public static class S2CustomObjectEventInitPatch
{
    [HarmonyPrefix]
    public static void Prefix(MACHICON __instance)
    {
        if (__instance == null || __instance.mdat == null) return;

        string mapId = MACHICON_OnMapInitPatch.CurrentMapId;
        if (string.IsNullOrEmpty(mapId))
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogWarning("[Custom Objects] EventInit Prefix fired but CurrentMapId is empty. Skipping injection.");
            return;
        }

        var customObjects = S2CustomObjectInsertionPatch.GetObjectsForMap(mapId);
        if ((customObjects == null || customObjects.Count == 0) && mapId.Length > 4 && mapId[4] == '_')
        {
            customObjects = S2CustomObjectInsertionPatch.GetObjectsForMap(mapId.Substring(0, 4));
        }

        if (customObjects != null && customObjects.Count > 0)
        {
            S2CustomObjectInsertionPatch.InjectNativeEventObjects(mapId, customObjects, __instance.mdat);
        }
    }
}

[HarmonyPatch(typeof(MapBGManagerHD), "SetNight")]
public static class S2CustomObjectSetNightPatch
{
    [HarmonyPostfix]
    public static void Postfix(MapBGManagerHD __instance)
    {
        if (__instance == null) return;
        S2CustomObjectInsertionPatch.SetMapBGManagerInstance(__instance);
        S2CustomObjectInsertionPatch.ApplyTimeOfDayState(__instance.IsNight);
    }
}

[HarmonyPatch(typeof(MapBGManagerHD), "ClearNight")]
public static class S2CustomObjectClearNightPatch
{
    [HarmonyPostfix]
    public static void Postfix(MapBGManagerHD __instance)
    {
        if (__instance == null) return;
        S2CustomObjectInsertionPatch.SetMapBGManagerInstance(__instance);
        S2CustomObjectInsertionPatch.ApplyTimeOfDayState(__instance.IsNight);
    }
}

[HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemText))]
public static class S2CustomObjectGetSystemTextPatch
{
    [HarmonyPrefix]
    public static bool Prefix(string id, int index, ref string __result)
    {
        if (S2CustomObjectInsertionPatch.TryGetCustomExamineText(index, out string customText))
        {
            __result = customText;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemTextEx))]
public static class S2CustomObjectGetSystemTextExPatch
{
    [HarmonyPrefix]
    public static bool Prefix(string id, int index, int gsd, ref string __result)
    {
        if (S2CustomObjectInsertionPatch.TryGetCustomExamineText(index, out string customText))
        {
            __result = customText;
            return false;
        }
        return true;
    }
}
