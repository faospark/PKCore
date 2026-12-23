using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;

namespace PKCore.Patches
{
    /// <summary>
    /// Displays mini party member portraits in Suikoden 1 & 2 save/load slot windows.
    /// Uses an ultra-fast, high-performance in-memory portrait cache.
    /// Prioritizes crisp modded custom textures from PKCore/Textures/ over native sprites.
    /// Works seamlessly on both Title Screen and Hotel/Inn save points in-game.
    /// </summary>
    [HarmonyPatch]
    public class SaveSlotPartyPortraitPatch
    {
        private static Dictionary<UISaveLoadSlot, GameObject> slotPortraitContainers = new Dictionary<UISaveLoadSlot, GameObject>();
        private static bool _monitorRegistered = false;
        private static bool _legacyPngCleaned = false;

        // Optimized static portrait cache keyed by "{game}_{charId}" to ensure 0ms lookup after initial load
        private struct PendingPortraitRequest
        {
            public string CacheKey;
            public int CharId;
            public int S1FaceId;
            public bool IsGSD1;
            public string ThumbBasePath;
        }

        private static Dictionary<string, Sprite> portraitCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> pendingLoadIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, List<Image>> pendingTargetImages = new Dictionary<string, List<Image>>(StringComparer.OrdinalIgnoreCase);
        private static Queue<PendingPortraitRequest> asyncQueue = new Queue<PendingPortraitRequest>();
        private static bool _asyncInFlight = false;
        private static float _asyncInFlightTimer = 0f;
        private static HashSet<string> missingPortraitCache = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static List<UnityEngine.Object> gcRoots = new List<UnityEngine.Object>();
        private static Ws_face_c _s1FaceLoader = null;

        /// <summary>
        /// Clears all portrait and container caches so portraits are guaranteed to reload freshly
        /// </summary>
        public static void ResetCache()
        {
            Cleanup();
            portraitCache.Clear();
            pendingLoadIds.Clear();
            pendingTargetImages.Clear();
            asyncQueue.Clear();
            _asyncInFlight = false;
            _asyncInFlightTimer = 0f;
            missingPortraitCache.Clear();
            gcRoots.Clear();
            _s1FaceLoader = null;
        }

        /// <summary>
        /// Cleans up destroyed UI containers and stale sprite instances, while keeping healthy
        /// in-memory thumbnails alive across save menu visits for 0ms re-open performance.
        /// </summary>
        public static void CleanupInvalidCache()
        {
            List<string> staleKeys = null;
            foreach (var kvp in portraitCache)
            {
                if (!IsSpriteValid(kvp.Value))
                {
                    if (staleKeys == null) staleKeys = new List<string>();
                    staleKeys.Add(kvp.Key);
                }
            }
            if (staleKeys != null)
            {
                foreach (var k in staleKeys) portraitCache.Remove(k);
            }

            pendingLoadIds.Clear();
            pendingTargetImages.Clear();
            asyncQueue.Clear();
            _asyncInFlight = false;
            _asyncInFlightTimer = 0f;
            missingPortraitCache.Clear();
            Cleanup();
            _s1FaceLoader = null;
        }

        private static bool IsSpriteValid(Sprite sprite)
        {
            if (sprite == null || sprite.Pointer == IntPtr.Zero)
                return false;

            try
            {
                Texture2D tex = sprite.texture;
                if (tex == null || tex.Pointer == IntPtr.Zero)
                    return false;

                return tex.width > 0 && tex.height > 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Hook into UISaveLoad1.Init to attach our monitor component and refresh stale caches
        /// </summary>
        [HarmonyPatch(typeof(UISaveLoad1), nameof(UISaveLoad1.Init))]
        [HarmonyPostfix]
        public static void Init_GSD1_Postfix(UISaveLoad1 __instance)
        {
            if (__instance == null)
                return;

            if (!Plugin.Config.EnhancedSaveWindow.Value)
            {
                Cleanup();
                return;
            }

            CleanupLegacyPngThumbnails();
            CleanupInvalidCache();
            AttachMonitor(__instance.gameObject);
        }

        /// <summary>
        /// Hook into UISaveLoad2.Init to attach our monitor component and refresh stale caches
        /// </summary>
        [HarmonyPatch(typeof(UISaveLoad2), nameof(UISaveLoad2.Init))]
        [HarmonyPostfix]
        public static void Init_GSD2_Postfix(UISaveLoad2 __instance)
        {
            if (__instance == null)
                return;

            if (!Plugin.Config.EnhancedSaveWindow.Value)
            {
                Cleanup();
                return;
            }

            CleanupLegacyPngThumbnails();
            CleanupInvalidCache();
            AttachMonitor(__instance.gameObject);
        }

        private static void AttachMonitor(GameObject go)
        {
            if (!_monitorRegistered)
            {
                Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<SaveSlotPortraitMonitor>();
                _monitorRegistered = true;

                // Also listen for scene transitions / soft resets to clear stale portrait textures
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += (Action<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode>)OnSceneLoaded;
            }

            var monitor = go.GetComponent<SaveSlotPortraitMonitor>();
            if (monitor == null)
            {
                monitor = go.AddComponent<SaveSlotPortraitMonitor>();
            }
        }

        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            CleanupInvalidCache();
        }

        /// <summary>
        /// Monitor component running on UISaveLoad GameObject to keep slot containers updated & active
        /// </summary>
        public class SaveSlotPortraitMonitor : MonoBehaviour
        {
            public static SaveSlotPortraitMonitor Instance { get; private set; }

            private float _timer = 0f;
            private const float UPDATE_INTERVAL = 0.5f;

            public SaveSlotPortraitMonitor(IntPtr ptr) : base(ptr)
            {
                Instance = this;
            }

            private void Awake()
            {
                Instance = this;
            }

            private void OnDestroy()
            {
                if (Instance == this)
                {
                    Instance = null;
                }
            }

            private void Update()
            {
                ProcessNextAsyncPortrait(this);

                _timer += Time.deltaTime;
                if (_timer >= UPDATE_INTERVAL)
                {
                    _timer = 0f;
                    CheckAndRefreshSlots();
                }
            }

            private void CheckAndRefreshSlots()
            {
                // Iterate tracked slot containers directly instead of allocating via GetComponentsInChildren every 0.5s
                foreach (var kvp in slotPortraitContainers)
                {
                    var slot = kvp.Key;
                    var container = kvp.Value;
                    if (slot == null || container == null) continue;

                    if (container.layer != slot.gameObject.layer)
                    {
                        container.layer = slot.gameObject.layer;
                        int childCount = container.transform.childCount;
                        for (int i = 0; i < childCount; i++)
                        {
                            Transform child = container.transform.GetChild(i);
                            if (child != null) child.gameObject.layer = container.layer;
                        }
                    }

                    if (!container.activeSelf && slot.gameObject.activeInHierarchy)
                    {
                        container.SetActive(true);
                    }
                }
            }
        }

        /// <summary>
        /// Hook into UISaveLoadSlot.UpdateItem to catch when each slot is populated
        /// </summary>
        [HarmonyPatch(typeof(UISaveLoadSlot), nameof(UISaveLoadSlot.UpdateItem))]
        [HarmonyPostfix]
        public static void UpdateItem_Postfix(UISaveLoadSlot __instance, int index, SaveDataSlotInfo info)
        {
            if (__instance == null)
                return;

            FixEmptySlotNumberText(__instance);

            if (!Plugin.Config.EnhancedSaveWindow.Value)
            {
                if (slotPortraitContainers.TryGetValue(__instance, out GameObject oldContainer) && oldContainer != null)
                    oldContainer.SetActive(false);
                return;
            }

            try
            {
                GameObject set01 = __instance.objSet01;
                GameObject targetUI = set01 != null ? set01 : __instance.gameObject;
                ProcessSaveSlot(__instance, index, targetUI);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Error in UpdateItem_Postfix for slot {index}: {ex.Message}");
            }
        }

        /// <summary>
        /// Hook into UISaveLoadBase.OnUpdateItem to handle virtualization during scrolling
        /// </summary>
        [HarmonyPatch(typeof(UISaveLoadBase), nameof(UISaveLoadBase.OnUpdateItem))]
        [HarmonyPostfix]
        public static void OnUpdateItem_Postfix(UISaveLoadBase __instance, int itemCount, SaveDataSlotInfo info, GameObject obj)
        {
            if (obj == null)
                return;

            try
            {
                UISaveLoadSlot slotInstance = obj.GetComponent<UISaveLoadSlot>();
                if (slotInstance == null) return;

                FixEmptySlotNumberText(slotInstance);

                if (!Plugin.Config.EnhancedSaveWindow.Value)
                {
                    if (slotPortraitContainers.TryGetValue(slotInstance, out GameObject oldContainer) && oldContainer != null)
                        oldContainer.SetActive(false);
                    return;
                }

                GameObject set01 = slotInstance.objSet01;
                GameObject targetUI = set01 != null ? set01 : slotInstance.gameObject;

                ProcessSaveSlot(slotInstance, itemCount, targetUI);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Error in OnUpdateItem_Postfix for slot {itemCount}: {ex.Message}");
            }
        }

        private static void FixEmptySlotNumberText(UISaveLoadSlot slotInstance)
        {
            try
            {
                var txtNoEmpty = slotInstance?.txtNoEmpty;
                if (txtNoEmpty == null) return;

                RectTransform rect = txtNoEmpty.GetComponent<RectTransform>();
                if (rect != null)
                {
                    float oldWidth = rect.sizeDelta.x;
                    if (oldWidth < 220f)
                    {
                        float deltaW = 220f - oldWidth;
                        rect.sizeDelta = new Vector2(220f, rect.sizeDelta.y);
                        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x + deltaW * rect.pivot.x, rect.anchoredPosition.y);
                    }
                    rect.localScale = Vector3.one;
                }

                if (slotInstance.txtNo != null && slotInstance.txtNo.fontSize > 0f)
                {
                    txtNoEmpty.fontSize = slotInstance.txtNo.fontSize;
                }
                txtNoEmpty.enableAutoSizing = false;
                txtNoEmpty.enableWordWrapping = false;
                txtNoEmpty.characterWidthAdjustment = 0f;
                txtNoEmpty.overflowMode = TMPro.TextOverflowModes.Overflow;
            }
            catch { }
        }

        private static bool IsS1TransferSlot(int slotNo)
        {
            if (UISaveLoad2.Inst == null)
                return false;

            if (UISaveLoad2.Inst.funcType == UISaveLoadBase.FuncType.Select)
                return true;

            if (UISaveLoad2.Inst.saveDataList != null &&
                UISaveLoad2.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                slotInfo != null &&
                slotInfo.data1 != null &&
                slotInfo.data2 == null)
            {
                return true;
            }

            return false;
        }

        private const string STATS_OBJ_NAME = "PKCore_SlotStatsText";
        private const string MAP_SHADOW_OBJ_NAME = "PKCore_MapTextShadow";

        private struct SaveSlotStats
        {
            public bool Valid;
            public int Stars;
            public long Potch;
            public int CastleLevel;
        }

        private static SaveSlotStats GetSaveSlotStats(int slotNo, bool isGSD1)
        {
            var stats = new SaveSlotStats();
            try
            {
                if (isGSD1)
                {
                    if (UISaveLoad1.Inst != null && UISaveLoad1.Inst.saveDataList != null &&
                        UISaveLoad1.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                        slotInfo?.data != null)
                    {
                        var data = slotInfo.data;
                        int stars = 0;
                        if (data.member_flag != null)
                        {
                            // Matches native Event_c.get_member_sum (0x1813D4270):
                            // indices 0..107 (0x6C), bit 0x01 set and bit 0x02 (dead/departed) clear.
                            int max = Math.Min(data.member_flag.Length, 108);
                            for (int i = 0; i < max; i++)
                            {
                                byte f = data.member_flag[i];
                                if ((f & 0x01) != 0 && (f & 0x02) == 0)
                                    stars++;
                            }
                        }

                        stats.Stars = Math.Min(stars, 108);
                        stats.Potch = data.party_data != null ? data.party_data.mochi_kin : 0;
                        stats.CastleLevel = data.shiro_data != null ? data.shiro_data.level : 0;
                        stats.Valid = true;
                    }
                }
                else
                {
                    if (UISaveLoad2.Inst != null && UISaveLoad2.Inst.saveDataList != null &&
                        UISaveLoad2.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                        slotInfo?.data2 != null)
                    {
                        var data = slotInfo.data2;
                        int stars = 0;
                        if (data.chara_flag != null)
                        {
                            // Matches native G2_SYS.Mem108Chk(1) -> G2_SYS.G2_cha_flag(2, i):
                            // indices 1..122 excluding non-Star slots (74..84, 122), bit 0x04 set.
                            int max = Math.Min(data.chara_flag.Length, 123);
                            for (int i = 1; i < max; i++)
                            {
                                if ((i >= 74 && i <= 84) || i == 122)
                                    continue;
                                if ((data.chara_flag[i] & 0x04) != 0)
                                    stars++;
                            }
                        }

                        stats.Stars = Math.Min(stars, 108);
                        stats.Potch = data.party_data != null ? (long)data.party_data.gold : 0;
                        stats.CastleLevel = data.game_data != null ? data.game_data.base_lv : 0;
                        stats.Valid = true;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"[SaveSlotPortrait] Error reading slot stats for slot {slotNo}: {ex.Message}");
            }
            return stats;
        }

        private static void UpdateSlotStatsText(UISaveLoadSlot slotInstance, GameObject slotUI, RectTransform txtLvRect, RectTransform txtNameRect, RectTransform diffRect, int slotNo, bool useGsd1)
        {
            if (slotUI == null || txtLvRect == null) return;

            Transform existing = slotUI.transform.Find(STATS_OBJ_NAME);
            var stats = GetSaveSlotStats(slotNo, useGsd1);

            if (!stats.Valid)
            {
                if (existing != null) existing.gameObject.SetActive(false);
                return;
            }

            var refTmp = slotInstance.set?.txtLv ?? slotInstance.set?.txtName;
            TMPro.TextMeshProUGUI statsTmp;
            RectTransform statsRect;

            if (existing != null)
            {
                statsTmp = existing.GetComponent<TMPro.TextMeshProUGUI>();
                statsRect = existing.GetComponent<RectTransform>();
            }
            else
            {
                GameObject statsObj = new GameObject(STATS_OBJ_NAME);
                statsObj.layer = slotUI.layer;
                statsObj.transform.SetParent(slotUI.transform, false);

                statsRect = statsObj.AddComponent<RectTransform>();
                statsTmp = statsObj.AddComponent<TMPro.TextMeshProUGUI>();
                statsTmp.raycastTarget = false;
                statsTmp.enableWordWrapping = false;
                statsTmp.enableAutoSizing = false;
            }

            if (statsTmp == null || statsRect == null) return;

            // Match the exact native Save/Load menu TMP font, shader material, style, weight, and color
            if (refTmp != null)
            {
                statsTmp.font = refTmp.font;
                if (refTmp.fontSharedMaterial != null)
                    statsTmp.fontSharedMaterial = refTmp.fontSharedMaterial;
                statsTmp.fontSize = refTmp.fontSize;
                statsTmp.fontStyle = refTmp.fontStyle;
                statsTmp.fontWeight = refTmp.fontWeight;
                statsTmp.color = refTmp.color;
                statsTmp.characterSpacing = refTmp.characterSpacing;
                statsTmp.lineSpacing = 32f;
            }
            else
            {
                statsTmp.fontSize = 26f;
                statsTmp.color = Color.white;
                statsTmp.lineSpacing = 32f;
            }

            statsTmp.alignment = TMPro.TextAlignmentOptions.TopRight;

            // Position vertically stacked 3-line block cleanly inside the black box to the left of the area thumbnail
            if (diffRect != null)
            {
                statsRect.anchorMin = diffRect.anchorMin;
                statsRect.anchorMax = diffRect.anchorMax;
                statsRect.pivot = new Vector2(1f, 1f);
                statsRect.sizeDelta = new Vector2(360f, 150f);
                float rightEdgeX = diffRect.anchoredPosition.x + diffRect.sizeDelta.x * (1f - diffRect.pivot.x);
                float topY = diffRect.anchoredPosition.y - 56f;
                statsRect.anchoredPosition = new Vector2(rightEdgeX - 322f, topY);
            }
            else
            {
                statsRect.anchorMin = txtLvRect.anchorMin;
                statsRect.anchorMax = txtLvRect.anchorMax;
                statsRect.pivot = new Vector2(0f, 1f);
                statsRect.sizeDelta = new Vector2(360f, 150f);
                float lvRightX = txtLvRect.anchoredPosition.x + txtLvRect.sizeDelta.x * (1f - txtLvRect.pivot.x);
                statsRect.anchoredPosition = new Vector2(lvRightX + 40f, txtLvRect.anchoredPosition.y - 10f);
            }

            var font = statsTmp.font;
            bool hasStar = FontHasGlyph(font, '\u2605'); // ★

            string starLine = hasStar
                ? $"\u2605 {stats.Stars}/108"
                : $"{stats.Stars}/108";
            bool isFullStars = stats.Stars >= 108;
            if (isFullStars)
                starLine = $"<color=#FFD700>{starLine}</color>";

            string potchLabel = GetLocalizedPotchLabel(useGsd1);
            string potchLine = $"{stats.Potch:N0} {potchLabel}";
            string hqLine = stats.CastleLevel > 0 ? GetLocalizedHqLevelText(stats.CastleLevel) : null;

            statsTmp.richText = isFullStars;
            statsTmp.text = hqLine != null
                ? $"{starLine}\n{potchLine}\n{hqLine}"
                : $"{starLine}\n{potchLine}";
            statsTmp.gameObject.layer = slotUI.layer;
            statsTmp.gameObject.SetActive(true);
            statsRect.SetAsLastSibling();
        }

        private static string GetLocalizedPotchLabel(bool useGsd1)
        {
            try
            {
                string raw = useGsd1
                    ? TextMasterData.GetSystemText("message", 982)
                    : TextMasterData.GetSystemText("message", 3090);

                if (!string.IsNullOrWhiteSpace(raw))
                {
                    string trimmed = raw.Trim();
                    if (trimmed.Length > 0 && char.IsLower(trimmed[0]))
                    {
                        trimmed = char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1);
                    }
                    return trimmed;
                }
            }
            catch { }

            return "Potch";
        }

        private static string GetLocalizedHqLevelText(int level)
        {
            try
            {
                return TextMasterData.CurrentLanguage switch
                {
                    TextMasterData.Lang.Japanese => $"本拠地 Lv.{level}",
                    TextMasterData.Lang.French => $"QG Niv.{level}",
                    TextMasterData.Lang.Italian => $"QG Lv.{level}",
                    TextMasterData.Lang.German => $"HQ Lv.{level}",
                    TextMasterData.Lang.Spanish => $"CG Nv.{level}",
                    TextMasterData.Lang.ChineseZhHant => $"據點 Lv.{level}",
                    TextMasterData.Lang.ChineseZhHans => $"据点 Lv.{level}",
                    _ => $"HQ Lv.{level}"
                };
            }
            catch
            {
                return $"HQ Lv.{level}";
            }
        }

        private static bool FontHasGlyph(TMPro.TMP_FontAsset font, char ch)
        {
            if (font == null) return false;
            try
            {
                return font.HasCharacter(ch, true, true);
            }
            catch
            {
                return false;
            }
        }

        private static void ProcessSaveSlot(UISaveLoadSlot slotInstance, int slotNo, GameObject slotUI)
        {
            try
            {
                bool useGsd1 = GameDetection.IsGSD1() || (UISaveLoad1.Inst != null && UISaveLoad2.Inst == null) || IsS1TransferSlot(slotNo);
                int[] characterIds = GetPartyCharacterIds(slotNo, useGsd1);
                if (characterIds == null || characterIds.Length == 0)
                {
                    if (slotPortraitContainers.TryGetValue(slotInstance, out GameObject oldContainer) && oldContainer != null)
                    {
                        oldContainer.SetActive(false);
                        UnityEngine.Object.Destroy(oldContainer);
                        slotPortraitContainers.Remove(slotInstance);
                    }
                    DestroyDuplicateContainers(slotUI, null);
                    return;
                }

                CreateOrUpdatePortraits(slotInstance, slotNo, slotUI, characterIds, useGsd1);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Error processing slot {slotNo}: {ex.Message}");
            }
        }

        /// <summary>
        /// Multi-stage party character ID resolver (In-Memory -> Native Save Path -> Decrypted File Fallback)
        /// </summary>
        private static int[] GetPartyCharacterIds(int slotNo, bool isGSD1)
        {
            try
            {
                bool isGSD2 = !isGSD1 && (GameDetection.IsGSD2() || UISaveLoad2.Inst != null);

                // In S2's S1 save-transfer window, skip empty slots immediately
                if (isGSD1 && UISaveLoad2.Inst != null && UISaveLoad2.Inst.saveDataList != null)
                {
                    if (UISaveLoad2.Inst.saveDataList.TryGetValue(slotNo, out var s2SlotInfo) && s2SlotInfo != null && !s2SlotInfo.isExist)
                        return null;
                }

                if (isGSD1)
                {
                    // Stage 1: In-Memory lookup from UISaveLoad1.Inst.saveDataList
                    if (UISaveLoad1.Inst != null && UISaveLoad1.Inst.saveDataList != null)
                    {
                        if (UISaveLoad1.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) && slotInfo != null)
                        {
                            var tmpSave = slotInfo.data;
                            if (tmpSave != null && tmpSave.party_data != null && tmpSave.party_data.chara_code != null)
                            {
                                var chaNoArray = tmpSave.party_data.chara_code;
                                var narabi = tmpSave.party_data.narabi;
                                int maxMembers = Math.Min(Math.Min((int)tmpSave.party_data.player_kazu, chaNoArray.Length), 6);
                                List<int> ids = new List<int>();
                                for (int i = 0; i < maxMembers; i++)
                                {
                                    int codeIdx = i;
                                    if (narabi != null && i < narabi.Length)
                                    {
                                        int narabiIdx = narabi[i];
                                        if (narabiIdx < 0 || narabiIdx >= chaNoArray.Length)
                                            continue;
                                        codeIdx = narabiIdx;
                                    }

                                    int charId = chaNoArray[codeIdx];
                                    if (charId > 0 && charId < 255)
                                    {
                                        ids.Add(charId);
                                    }
                                }
                                if (ids.Count > 0)
                                {
                                    return ids.ToArray();
                                }
                            }
                        }
                    }

                    // Stage 2: Native save file path via SaveDataManager.TmpSavePath
                    try
                    {
                        string nativePath = SaveDataManager.TmpSavePath(slotNo);
                        if (!string.IsNullOrEmpty(nativePath) && File.Exists(nativePath))
                        {
                            int[] ids = ParseSaveFilePartyData(nativePath);
                            if (ids != null && ids.Length > 0)
                                return ids;
                        }
                    }
                    catch { }

                    // Stage 3: Decrypted SuikodenFix JSON path fallback
                    try
                    {
                        string gameDir = Path.GetDirectoryName(Application.dataPath);
                        string fixPath = Path.Combine(gameDir, "SuikodenFix", "Decrypted", "gsd1", $"Data{slotNo}.json");
                        if (File.Exists(fixPath))
                        {
                            int[] ids = ParseSaveFilePartyData(fixPath);
                            if (ids != null && ids.Length > 0)
                                return ids;
                        }
                    }
                    catch { }
                }
                else if (isGSD2)
                {
                    // Stage 1: Primary In-Memory lookup from UISaveLoad2.Inst.saveDataList
                    if (UISaveLoad2.Inst != null && UISaveLoad2.Inst.saveDataList != null)
                    {
                        if (UISaveLoad2.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) && slotInfo != null)
                        {
                            var tmpSave = slotInfo.data2;
                            if (tmpSave != null && tmpSave.party_data != null && tmpSave.party_data.party_cha_no != null)
                            {
                                var chaNoArray = tmpSave.party_data.party_cha_no;
                                int count = chaNoArray.Length;
                                List<int> ids = new List<int>();
                                for (int i = 0; i < count && i < 8; i++)
                                {
                                    int charId = chaNoArray[i];
                                    if (charId > 0 && charId < 255)
                                    {
                                        ids.Add(charId);
                                    }
                                }
                                if (ids.Count > 0)
                                {
                                    return ids.ToArray();
                                }
                            }
                        }
                    }

                    // Stage 2: Try native save file path via GSD2SaveData.TmpSavePath
                    try
                    {
                        string nativePath = GSD2SaveData.TmpSavePath(slotNo);
                        if (!string.IsNullOrEmpty(nativePath) && File.Exists(nativePath))
                        {
                            int[] ids = ParseSaveFilePartyData(nativePath);
                            if (ids != null && ids.Length > 0)
                                return ids;
                        }
                    }
                    catch { }

                    // Stage 3: Decrypted SuikodenFix JSON path fallback
                    try
                    {
                        string gameDir = Path.GetDirectoryName(Application.dataPath);
                        string fixPath = Path.Combine(gameDir, "SuikodenFix", "Decrypted", "gsd2", $"Data{slotNo}.json");
                        if (File.Exists(fixPath))
                        {
                            int[] ids = ParseSaveFilePartyData(fixPath);
                            if (ids != null && ids.Length > 0)
                                return ids;
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Error fetching party IDs for slot {slotNo}: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Parse party character IDs from JSON save file
        /// </summary>
        private static int[] ParseSaveFilePartyData(string filePath)
        {
            try
            {
                string jsonContent = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
                if (!string.IsNullOrEmpty(SystemSave.HEADER) && jsonContent.StartsWith(SystemSave.HEADER))
                {
                    string encryptedContent = jsonContent.Substring(SystemSave.HEADER.Length);
                    jsonContent = Encrypter.Decrypt(encryptedContent, SystemSave.ENCRYPT_PASSWORD);
                }

                if (string.IsNullOrEmpty(jsonContent))
                    return null;

                using (JsonDocument doc = JsonDocument.Parse(jsonContent))
                {
                    JsonElement root = doc.RootElement;
                    if (!root.TryGetProperty("party_data", out JsonElement partyData))
                        return null;

                    if (partyData.TryGetProperty("party_cha_no", out JsonElement partyChaNo))
                    {
                        List<int> characterIds = new List<int>();
                        int index = 0;
                        foreach (JsonElement element in partyChaNo.EnumerateArray())
                        {
                            if (index < 8)
                            {
                                int id = element.GetInt32();
                                if (id > 0 && id < 255)
                                    characterIds.Add(id);
                                index++;
                            }
                        }
                        return characterIds.ToArray();
                    }

                    if (partyData.TryGetProperty("chara_code", out JsonElement charaCodeElem))
                    {
                        List<int> charaCodes = new List<int>();
                        foreach (JsonElement element in charaCodeElem.EnumerateArray())
                            charaCodes.Add(element.GetInt32());

                        List<int> narabi = null;
                        if (partyData.TryGetProperty("narabi", out JsonElement narabiElem))
                        {
                            narabi = new List<int>();
                            foreach (JsonElement element in narabiElem.EnumerateArray())
                                narabi.Add(element.GetInt32());
                        }

                        int playerKazu = charaCodes.Count;
                        if (partyData.TryGetProperty("player_kazu", out JsonElement kazuElem))
                            playerKazu = kazuElem.GetInt32();

                        int maxMembers = Math.Min(Math.Min(playerKazu, charaCodes.Count), 6);
                        List<int> characterIds = new List<int>();
                        for (int i = 0; i < maxMembers; i++)
                        {
                            int codeIdx = i;
                            if (narabi != null && i < narabi.Count)
                            {
                                int narabiIdx = narabi[i];
                                if (narabiIdx < 0 || narabiIdx >= charaCodes.Count)
                                    continue;
                                codeIdx = narabiIdx;
                            }

                            int id = charaCodes[codeIdx];
                            if (id > 0 && id < 255)
                                characterIds.Add(id);
                        }
                        return characterIds.ToArray();
                    }

                    return null;
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Render larger party & convoy portraits replacing the party member text names & box in the save slot
        /// </summary>
        private static void CreateOrUpdatePortraits(UISaveLoadSlot slotInstance, int slotNo, GameObject slotUI, int[] characterIds, bool useGsd1)
        {
            try
            {
                // Hide the entire original party member box ("1..6" labels, names, and thin border frame)
                RectTransform partyRootRect = null;
                var partyTexts = slotInstance.set?.partySet?.party;
                if (partyTexts != null && partyTexts.Length > 0)
                {
                    Transform firstTxt = null;
                    for (int i = 0; i < partyTexts.Length; i++)
                    {
                        var txt = partyTexts[i];
                        if (txt == null) continue;
                        if (firstTxt == null) firstTxt = txt.transform;
                        txt.gameObject.SetActive(false);
                    }

                    // Walk up to the direct child of slotUI (objSet01) that wraps the entire party grid + frame
                    if (firstTxt != null)
                    {
                        Transform t = firstTxt;
                        while (t != null && t.parent != null && t.parent != slotUI.transform)
                        {
                            t = t.parent;
                        }

                        if (t != null && t.parent == slotUI.transform && t != slotUI.transform)
                        {
                            partyRootRect = t.GetComponent<RectTransform>();
                            t.gameObject.SetActive(false);
                        }
                    }
                }

                RectTransform txtLvRect = slotInstance.set?.txtLv != null
                    ? slotInstance.set.txtLv.GetComponent<RectTransform>()
                    : slotUI.transform.Find("Txt_Lv")?.GetComponent<RectTransform>();

                RectTransform txtNameRect = slotInstance.set?.txtName != null
                    ? slotInstance.set.txtName.GetComponent<RectTransform>()
                    : slotUI.transform.Find("Txt_Name")?.GetComponent<RectTransform>();

                var txtMapComp = slotInstance.set?.txtMap;
                RectTransform txtMapRect = txtMapComp != null
                    ? txtMapComp.GetComponent<RectTransform>()
                    : slotUI.transform.Find("Txt_Map")?.GetComponent<RectTransform>();

                RectTransform diffRect = slotInstance.set?.txtDifficulty != null
                    ? slotInstance.set.txtDifficulty.GetComponent<RectTransform>()
                    : null;

                // Right-align location name (txtMap) cleanly inside the bottom-right thumbnail bounds with a crisp drop shadow
                if (txtMapRect != null && diffRect != null)
                {
                    txtMapRect.anchorMin = diffRect.anchorMin;
                    txtMapRect.anchorMax = diffRect.anchorMax;
                    txtMapRect.pivot = new Vector2(1f, 0.5f);
                    float rightEdgeX = diffRect.anchoredPosition.x + diffRect.sizeDelta.x * (1f - diffRect.pivot.x);
                    float mapHeight = txtMapRect.sizeDelta.y > 0f ? txtMapRect.sizeDelta.y : 44f;
                    txtMapRect.sizeDelta = new Vector2(276f, mapHeight);
                    txtMapRect.anchoredPosition = new Vector2(rightEdgeX - 4f, diffRect.anchoredPosition.y - 178f);
                    txtMapRect.localScale = Vector3.one;
                    if (txtMapComp != null)
                    {
                        float maxFontSize = slotInstance.set?.txtLv != null
                            ? slotInstance.set.txtLv.fontSize
                            : (txtMapComp.fontSize > 0f ? txtMapComp.fontSize : 28f);
                        txtMapComp.alignment = TMPro.TextAlignmentOptions.MidlineRight;
                        txtMapComp.enableWordWrapping = false;
                        txtMapComp.enableAutoSizing = true;
                        txtMapComp.characterWidthAdjustment = 0f;
                        txtMapComp.lineSpacingAdjustment = 0f;
                        txtMapComp.fontSizeMax = maxFontSize;
                        txtMapComp.fontSizeMin = 12f;
                        txtMapComp.overflowMode = TMPro.TextOverflowModes.Ellipsis;
                        UpdateLocationTextShadow(txtMapComp, txtMapRect);
                    }
                    txtMapRect.SetAsLastSibling();
                }

                // Update Stars of Destiny, Castle Level, and Potch vertically stacked beside the area thumbnail
                UpdateSlotStatsText(slotInstance, slotUI, txtLvRect, txtNameRect, diffRect, slotNo, useGsd1);

                GameObject container = null;
                RectTransform containerRect = null;
                if (slotPortraitContainers.TryGetValue(slotInstance, out GameObject existingContainer) && existingContainer != null)
                {
                    container = existingContainer;
                    containerRect = container.GetComponent<RectTransform>();
                }
                else if (slotUI != null)
                {
                    Transform orphaned = slotUI.transform.Find("PartyPortraits");
                    if (orphaned != null)
                    {
                        container = orphaned.gameObject;
                        containerRect = container.GetComponent<RectTransform>();
                        slotPortraitContainers[slotInstance] = container;
                    }
                }

                if (container != null)
                {
                    DestroyDuplicateContainers(slotUI, container);
                    for (int i = container.transform.childCount - 1; i >= 0; i--)
                    {
                        var child = container.transform.GetChild(i).gameObject;
                        child.SetActive(false);
                        UnityEngine.Object.Destroy(child);
                    }
                }
                else
                {
                    container = new GameObject("PartyPortraits");
                    container.layer = slotUI.layer;
                    container.transform.SetParent(slotUI.transform, false);

                    containerRect = container.AddComponent<RectTransform>();
                    containerRect.sizeDelta = new Vector2(620f, 76f);

                    slotPortraitContainers[slotInstance] = container;
                }

                // Position larger portrait row centered in the empty space underneath Riou / LVL
                if (containerRect != null)
                {
                    if (txtNameRect != null)
                    {
                        containerRect.anchorMin = txtNameRect.anchorMin;
                        containerRect.anchorMax = txtNameRect.anchorMax;
                        containerRect.pivot = new Vector2(0f, 0.5f);
                        float nameLeftX = txtNameRect.anchoredPosition.x - txtNameRect.sizeDelta.x * txtNameRect.pivot.x;
                        containerRect.anchoredPosition = new Vector2(nameLeftX, txtNameRect.anchoredPosition.y - 96f);
                    }
                    else if (txtLvRect != null)
                    {
                        containerRect.anchorMin = txtLvRect.anchorMin;
                        containerRect.anchorMax = txtLvRect.anchorMax;
                        containerRect.pivot = new Vector2(0f, 0.5f);
                        containerRect.anchoredPosition = new Vector2(40f, txtLvRect.anchoredPosition.y - 96f);
                    }
                    else
                    {
                        containerRect.anchorMin = new Vector2(0, 0.5f);
                        containerRect.anchorMax = new Vector2(0, 0.5f);
                        containerRect.pivot = new Vector2(0, 0.5f);
                        containerRect.anchoredPosition = new Vector2(40f, -54f);
                    }
                }

                container.transform.SetAsLastSibling();

                int createdCount = 0;
                for (int i = 0; i < characterIds.Length && i < 8; i++)
                {
                    int charId = characterIds[i];
                    if (charId <= 0 || charId >= 255)
                        continue;

                    if (CreatePortraitImage(slotInstance, container, createdCount, charId, useGsd1, isConvoy: !useGsd1 && i >= 6))
                    {
                        createdCount++;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Error creating portraits for slot {slotNo}: {ex.Message}");
            }
        }

        private static void UpdateLocationTextShadow(TMPro.TextMeshProUGUI txtMapComp, RectTransform txtMapRect)
        {
            if (txtMapComp == null || txtMapRect == null || txtMapRect.parent == null) return;
            try
            {
                Transform parent = txtMapRect.parent;
                Transform existing = parent.Find(MAP_SHADOW_OBJ_NAME);
                TMPro.TextMeshProUGUI shadowTmp;
                RectTransform shadowRect;

                if (existing != null)
                {
                    shadowTmp = existing.GetComponent<TMPro.TextMeshProUGUI>();
                    shadowRect = existing.GetComponent<RectTransform>();
                }
                else
                {
                    GameObject shadowObj = new GameObject(MAP_SHADOW_OBJ_NAME);
                    shadowObj.layer = txtMapComp.gameObject.layer;
                    shadowObj.transform.SetParent(parent, false);

                    shadowRect = shadowObj.AddComponent<RectTransform>();
                    shadowTmp = shadowObj.AddComponent<TMPro.TextMeshProUGUI>();
                    shadowTmp.raycastTarget = false;
                }

                if (shadowTmp == null || shadowRect == null) return;

                shadowRect.anchorMin = txtMapRect.anchorMin;
                shadowRect.anchorMax = txtMapRect.anchorMax;
                shadowRect.pivot = txtMapRect.pivot;
                shadowRect.sizeDelta = txtMapRect.sizeDelta;
                shadowRect.anchoredPosition = txtMapRect.anchoredPosition + new Vector2(2.5f, -2.5f);
                shadowRect.localScale = Vector3.one;

                shadowTmp.font = txtMapComp.font;
                if (txtMapComp.fontSharedMaterial != null)
                    shadowTmp.fontSharedMaterial = txtMapComp.fontSharedMaterial;
                shadowTmp.fontSize = txtMapComp.fontSize;
                shadowTmp.fontStyle = txtMapComp.fontStyle;
                shadowTmp.fontWeight = txtMapComp.fontWeight;
                shadowTmp.characterSpacing = txtMapComp.characterSpacing;
                shadowTmp.alignment = txtMapComp.alignment;
                shadowTmp.enableWordWrapping = txtMapComp.enableWordWrapping;
                shadowTmp.enableAutoSizing = txtMapComp.enableAutoSizing;
                shadowTmp.characterWidthAdjustment = 0f;
                shadowTmp.lineSpacingAdjustment = 0f;
                shadowTmp.fontSizeMax = txtMapComp.fontSizeMax;
                shadowTmp.fontSizeMin = txtMapComp.fontSizeMin;
                shadowTmp.overflowMode = txtMapComp.overflowMode;
                shadowTmp.richText = txtMapComp.richText;
                shadowTmp.color = new Color(0f, 0f, 0f, 0.95f);
                shadowTmp.text = txtMapComp.text;
                shadowTmp.gameObject.layer = txtMapComp.gameObject.layer;
                shadowTmp.gameObject.SetActive(txtMapComp.gameObject.activeSelf && !string.IsNullOrEmpty(txtMapComp.text));

                shadowRect.SetAsLastSibling();
            }
            catch { }
        }

        private static bool CreatePortraitImage(UISaveLoadSlot slotInstance, GameObject container, int index, int characterId, bool useGsd1, bool isConvoy = false)
        {
            try
            {
                GameObject portraitObj = new GameObject($"Portrait_{index}_{characterId}");
                portraitObj.layer = container.layer;
                portraitObj.transform.SetParent(container.transform, false);

                RectTransform portraitRect = portraitObj.AddComponent<RectTransform>();
                portraitRect.anchorMin = new Vector2(0, 0.5f);
                portraitRect.anchorMax = new Vector2(0, 0.5f);
                portraitRect.pivot = new Vector2(0, 0.5f);

                // Larger 66x66 portraits (72px step) with a 10px separator before S2 convoy slots (index 6-7)
                float convoyGap = isConvoy ? 10f : 0f;
                portraitRect.anchoredPosition = new Vector2(index * 72f + convoyGap, 0);
                portraitRect.sizeDelta = new Vector2(66f, 66f);

                Image portraitImage = portraitObj.AddComponent<Image>();
                portraitImage.raycastTarget = false;

                MonoBehaviour runner = (MonoBehaviour)SaveSlotPortraitMonitor.Instance ?? slotInstance;
                Sprite sprite = GetOrLoadPortraitSprite(characterId, runner, portraitImage, useGsd1);
                if (IsSpriteValid(sprite))
                {
                    portraitImage.sprite = sprite;
                    portraitImage.preserveAspect = true;
                    portraitImage.color = Color.white;
                }
                else
                {
                    // Transparent while waiting for async load to avoid blank white square
                    portraitImage.color = Color.clear;
                }

                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Error creating portrait image for character {characterId}: {ex.Message}");
                return false;
            }
        }

        private static Sprite LoadThumbnailSprite(string thumbBasePath)
        {
            try
            {
                string ddsPath = thumbBasePath + ".dds";
                string pngPath = thumbBasePath + ".png";

                string activePath = null;
                if (File.Exists(ddsPath)) activePath = ddsPath;
                else if (File.Exists(pngPath)) activePath = pngPath;

                if (activePath == null) return null;

                Texture2D thumbTex = null;
                if (activePath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
                {
                    thumbTex = AssetLoader.LoadTextureFromFile(activePath, Path.GetFileNameWithoutExtension(activePath), "SaveSlotPartyThumbnail");
                }
                else
                {
                    byte[] pngBytes = File.ReadAllBytes(activePath);
                    if (pngBytes != null && pngBytes.Length > 0)
                    {
                        thumbTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!ImageConversion.LoadImage(thumbTex, pngBytes))
                        {
                            UnityEngine.Object.Destroy(thumbTex);
                            thumbTex = null;
                        }
                    }
                }

                if (thumbTex != null && thumbTex.Pointer != IntPtr.Zero)
                {
                    thumbTex.filterMode = FilterMode.Bilinear;
                    thumbTex.wrapMode = TextureWrapMode.Clamp;
                    thumbTex.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    UnityEngine.Object.DontDestroyOnLoad(thumbTex);
                    gcRoots.Add(thumbTex);

                    Sprite thumbSprite = Sprite.Create(
                        thumbTex,
                        new Rect(0, 0, thumbTex.width, thumbTex.height),
                        new Vector2(0.5f, 0.5f),
                        100f,
                        0,
                        SpriteMeshType.FullRect
                    );
                    thumbSprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    UnityEngine.Object.DontDestroyOnLoad(thumbSprite);
                    gcRoots.Add(thumbSprite);

                    return thumbSprite;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Failed to load thumbnail {thumbBasePath}: {ex.Message}");
            }
            return null;
        }

        private static Rect CalculateFaceCropRect(int width, int height)
        {
            if (width <= 0 || height <= 0) return Rect.zero;
            int cropSize = Mathf.Min(width, height);
            float posX = (width - cropSize) * 0.5f;
            float posY = height > width ? (height - cropSize) : 0f; // Top square for face
            return new Rect(posX, posY, cropSize, cropSize);
        }

        private static Rect CalculateFaceCropRect(Sprite sprite)
        {
            if (sprite == null) return Rect.zero;
            Rect r = sprite.rect;
            int cropSize = Mathf.Min((int)r.width, (int)r.height);
            float posX = r.x + (r.width - cropSize) * 0.5f;
            float posY = r.height > r.width ? (r.y + (r.height - cropSize)) : r.y;
            return new Rect(posX, posY, cropSize, cropSize);
        }

        /// <summary>
        /// Self-cleaning routine that removes legacy .png thumbnail files from s1savethumb/s2savethumb caches.
        /// </summary>
        public static void CleanupLegacyPngThumbnails()
        {
            if (_legacyPngCleaned)
                return;
            _legacyPngCleaned = true;

            int deletedCount = 0;
            string[] cacheFolders = { "s1savethumb", "s2savethumb" };
            foreach (string folder in cacheFolders)
            {
                try
                {
                    string thumbDir = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Cache", folder);
                    if (!Directory.Exists(thumbDir))
                        continue;

                    string[] pngFiles = Directory.GetFiles(thumbDir, "thumb_*.png", SearchOption.TopDirectoryOnly);
                    foreach (string pngFile in pngFiles)
                    {
                        try
                        {
                            File.Delete(pngFile);
                            deletedCount++;
                        }
                        catch { }
                    }

                    // Also remove any previously generated BC1 (DXT1) DDS thumbnails so they regenerate as BC3 (DXT5)
                    string[] ddsFiles = Directory.GetFiles(thumbDir, "thumb_*.dds", SearchOption.TopDirectoryOnly);
                    foreach (string ddsFile in ddsFiles)
                    {
                        try
                        {
                            using (FileStream fs = File.OpenRead(ddsFile))
                            {
                                if (fs.Length >= 88)
                                {
                                    fs.Seek(84, SeekOrigin.Begin);
                                    byte[] fourCc = new byte[4];
                                    if (fs.Read(fourCc, 0, 4) == 4 && BitConverter.ToUInt32(fourCc, 0) == 0x31545844u)
                                    {
                                        fs.Close();
                                        File.Delete(ddsFile);
                                        deletedCount++;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            if (deletedCount > 0)
            {
                Plugin.Log.LogInfo($"[SaveSlotPortrait] Cleaned up {deletedCount} legacy PNG thumbnail(s) from cache.");
            }
        }

        private static byte[] EncodeTextureToDdsBc3Bytes(Texture2D tex)
        {
            if (tex == null || tex.Pointer == IntPtr.Zero) return null;

            tex.Compress(false);
            byte[] rawDxt5 = tex.GetRawTextureData();
            if (rawDxt5 == null || rawDxt5.Length == 0) return null;

            const int headerSize = 128;
            byte[] ddsBytes = new byte[headerSize + rawDxt5.Length];

            // Standard 128-byte DDS header for DXT5 (BC3)
            Buffer.BlockCopy(BitConverter.GetBytes(0x20534444u), 0, ddsBytes, 0, 4);   // "DDS "
            Buffer.BlockCopy(BitConverter.GetBytes(124u), 0, ddsBytes, 4, 4);          // dwSize
            Buffer.BlockCopy(BitConverter.GetBytes(0x00081007u), 0, ddsBytes, 8, 4);   // dwFlags (CAPS|HEIGHT|WIDTH|PIXELFORMAT|LINEARSIZE)
            Buffer.BlockCopy(BitConverter.GetBytes((uint)tex.height), 0, ddsBytes, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((uint)tex.width), 0, ddsBytes, 16, 4);
            uint linearSize = (uint)(((tex.width + 3) / 4) * ((tex.height + 3) / 4) * 16);
            Buffer.BlockCopy(BitConverter.GetBytes(linearSize), 0, ddsBytes, 20, 4);   // dwPitchOrLinearSize
            Buffer.BlockCopy(BitConverter.GetBytes(1u), 0, ddsBytes, 28, 4);           // dwMipMapCount
            Buffer.BlockCopy(BitConverter.GetBytes(32u), 0, ddsBytes, 76, 4);          // ddspf.dwSize
            Buffer.BlockCopy(BitConverter.GetBytes(0x4u), 0, ddsBytes, 80, 4);         // ddspf.dwFlags (DDPF_FOURCC)
            Buffer.BlockCopy(BitConverter.GetBytes(0x35545844u), 0, ddsBytes, 84, 4);  // ddspf.dwFourCC ("DXT5")
            Buffer.BlockCopy(BitConverter.GetBytes(0x1000u), 0, ddsBytes, 108, 4);     // dwCaps (DDSCAPS_TEXTURE)

            Buffer.BlockCopy(rawDxt5, 0, ddsBytes, headerSize, rawDxt5.Length);
            return ddsBytes;
        }

        private static byte[] CreateThumbnailDdsBc3Bytes(Texture2D sourceTex, Rect cropRect, int targetSize = 128)
        {
            if (sourceTex == null || sourceTex.Pointer == IntPtr.Zero) return null;

            targetSize = (targetSize + 3) & ~3; // Ensure multiple of 4 for BC3
            int cropX = Mathf.Clamp((int)cropRect.x, 0, sourceTex.width - 1);
            int cropY = Mathf.Clamp((int)cropRect.y, 0, sourceTex.height - 1);
            int cropW = Mathf.Clamp((int)cropRect.width, 1, sourceTex.width - cropX);
            int cropH = Mathf.Clamp((int)cropRect.height, 1, sourceTex.height - cropY);

            // Fast CPU path: if texture is readable
            try
            {
                Color[] rawPixels = sourceTex.GetPixels(cropX, cropY, cropW, cropH);
                if (rawPixels != null && rawPixels.Length == cropW * cropH)
                {
                    Texture2D thumb = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
                    Color[] scaled = new Color[targetSize * targetSize];

                    for (int y = 0; y < targetSize; y++)
                    {
                        float v = (float)y / (targetSize - 1) * (cropH - 1);
                        int y0 = (int)v;
                        int y1 = Mathf.Min(y0 + 1, cropH - 1);
                        float dy = v - y0;

                        for (int x = 0; x < targetSize; x++)
                        {
                            float u = (float)x / (targetSize - 1) * (cropW - 1);
                            int x0 = (int)u;
                            int x1 = Mathf.Min(x0 + 1, cropW - 1);
                            float dx = u - x0;

                            Color c00 = rawPixels[y0 * cropW + x0];
                            Color c10 = rawPixels[y0 * cropW + x1];
                            Color c01 = rawPixels[y1 * cropW + x0];
                            Color c11 = rawPixels[y1 * cropW + x1];

                            Color top = Color.Lerp(c00, c10, dx);
                            Color bot = Color.Lerp(c01, c11, dx);
                            scaled[y * targetSize + x] = Color.Lerp(top, bot, dy);
                        }
                    }

                    thumb.SetPixels(scaled);
                    thumb.Apply(false, false);
                    byte[] dds = EncodeTextureToDdsBc3Bytes(thumb);
                    UnityEngine.Object.Destroy(thumb);
                    return dds;
                }
            }
            catch
            {
                // Unreadable / compressed texture fallback
            }

            RenderTexture rt = null;
            RenderTexture prevRt = RenderTexture.active;
            Texture2D readTex = null;
            try
            {
                rt = RenderTexture.GetTemporary(targetSize, targetSize, 0, RenderTextureFormat.ARGB32);

                float scaleX = (float)cropW / sourceTex.width;
                float scaleY = (float)cropH / sourceTex.height;
                float offsetX = (float)cropX / sourceTex.width;
                float offsetY = (float)cropY / sourceTex.height;

                Graphics.Blit(sourceTex, rt, new Vector2(scaleX, scaleY), new Vector2(offsetX, offsetY));

                RenderTexture.active = rt;
                readTex = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
                readTex.ReadPixels(new Rect(0, 0, targetSize, targetSize), 0, 0);
                readTex.Apply(false, false);

                return EncodeTextureToDdsBc3Bytes(readTex);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] RenderTexture blit fallback failed: {ex.Message}");
            }
            finally
            {
                RenderTexture.active = prevRt;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (readTex != null) UnityEngine.Object.Destroy(readTex);
            }

            return null;
        }

        private static bool SaveThumbnail(Texture2D sourceTex, Rect cropRect, string thumbBasePath, int targetSize = 128)
        {
            if (sourceTex == null || sourceTex.Pointer == IntPtr.Zero) return false;

            try
            {
                string dir = Path.GetDirectoryName(thumbBasePath);
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string ddsPath = thumbBasePath + ".dds";
                byte[] ddsBytes = CreateThumbnailDdsBc3Bytes(sourceTex, cropRect, targetSize);
                if (ddsBytes != null && ddsBytes.Length > 0)
                {
                    File.WriteAllBytes(ddsPath, ddsBytes);

                    string legacyPngPath = thumbBasePath + ".png";
                    if (File.Exists(legacyPngPath))
                    {
                        try { File.Delete(legacyPngPath); } catch { }
                    }

                    return true;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotPortrait] Failed saving thumbnail to {thumbBasePath}: {ex.Message}");
            }
            return false;
        }

        /// <summary>
        /// Fast portrait loader with persistent disk thumbnails and custom texture prioritization
        /// </summary>
        public static Sprite GetOrLoadPortraitSprite(int charId, MonoBehaviour runner, Image targetImage = null, bool? forceGsd1 = null)
        {
            if (charId < 0 || charId >= 255) return null;

            bool isGSD1 = forceGsd1 ?? (GameDetection.IsGSD1() || (UISaveLoad1.Inst != null && UISaveLoad2.Inst == null));
            bool isGSD2 = !isGSD1 && (GameDetection.IsGSD2() || UISaveLoad2.Inst != null);
            string gameKey = isGSD1 ? "GSD1" : (isGSD2 ? "GSD2" : GameDetection.GetCurrentGame());
            string cacheKey = $"{gameKey}_{charId}";

            // 0. Instant Cache Hit for Known Missing Portraits (0ms)
            if (missingPortraitCache.Contains(cacheKey))
                return null;

            // 1. Instant Cache Hit in RAM (0ms)
            if (portraitCache.TryGetValue(cacheKey, out Sprite cachedSprite))
            {
                if (IsSpriteValid(cachedSprite))
                    return cachedSprite;
                else
                    portraitCache.Remove(cacheKey);
            }

            // 2. Resolve Portrait ID for this character
            string portraitId = null;
            int s1FaceId = -1;
            if (isGSD1)
            {
                try
                {
                    s1FaceId = Ws_face_c.CharacterIDConvertToFaceIDStatic((ushort)charId);
                }
                catch { }

                portraitId = s1FaceId >= 0 ? $"fp_gsd1_{s1FaceId:D3}" : $"fp_gsd1_{charId:D3}";
            }
            else
            {
                portraitId = $"fp_{charId:D3}";
            }

            string thumbDir = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Cache", isGSD1 ? "s1savethumb" : "s2savethumb");
            string thumbBasePath = Path.Combine(thumbDir, $"thumb_{portraitId}");

            // 3. Fast Disk Thumbnail Hit (.dds first, then .png)
            Sprite diskThumb = LoadThumbnailSprite(thumbBasePath);
            if (IsSpriteValid(diskThumb))
            {
                portraitCache[cacheKey] = diskThumb;
                return diskThumb;
            }

            // 4. Priority 1: Check Custom External Texture via CustomTexturePatch
            Texture2D customTex = CustomTexturePatch.LoadCustomTexture(portraitId);
            if (customTex == null && isGSD1)
            {
                // Try alternate unpadded or fallback naming
                customTex = CustomTexturePatch.LoadCustomTexture($"fp_gsd1_{charId}");
            }
            if (customTex == null && isGSD2)
            {
                customTex = CustomTexturePatch.LoadCustomTexture($"fp_gsd2_{charId:D3}");
            }

            if (customTex != null && customTex.Pointer != IntPtr.Zero)
            {
                Rect crop = CalculateFaceCropRect(customTex.width, customTex.height);
                SaveThumbnail(customTex, crop, thumbBasePath);

                Sprite generatedThumb = LoadThumbnailSprite(thumbBasePath);
                if (IsSpriteValid(generatedThumb))
                {
                    portraitCache[cacheKey] = generatedThumb;
                    return generatedThumb;
                }

                Sprite fallbackSprite = CreateSquareFaceSprite(customTex);
                if (IsSpriteValid(fallbackSprite))
                {
                    portraitCache[cacheKey] = fallbackSprite;
                    return fallbackSprite;
                }
            }

            // 5. Priority 2: Enqueue for throttled 1-per-frame Native Loader (GSD1 & GSD2)
            if ((isGSD1 || isGSD2) && runner != null)
            {
                if (isGSD1 && s1FaceId < 0)
                {
                    missingPortraitCache.Add(cacheKey);
                    return null;
                }

                if (targetImage != null && targetImage.Pointer != IntPtr.Zero)
                {
                    if (!pendingTargetImages.TryGetValue(cacheKey, out var imgList))
                    {
                        imgList = new List<Image>();
                        pendingTargetImages[cacheKey] = imgList;
                    }
                    imgList.Add(targetImage);
                }

                if (!pendingLoadIds.Contains(cacheKey))
                {
                    pendingLoadIds.Add(cacheKey);
                    asyncQueue.Enqueue(new PendingPortraitRequest
                    {
                        CacheKey = cacheKey,
                        CharId = charId,
                        S1FaceId = s1FaceId,
                        IsGSD1 = isGSD1,
                        ThumbBasePath = thumbBasePath
                    });
                }
            }
            else if (runner == null && !pendingLoadIds.Contains(cacheKey))
            {
                missingPortraitCache.Add(cacheKey);
            }

            return null;
        }

        private static void ProcessNextAsyncPortrait(MonoBehaviour runner)
        {
            if (runner == null || runner.Pointer == IntPtr.Zero)
                return;

            if (_asyncInFlight)
            {
                _asyncInFlightTimer += Time.deltaTime;
                if (_asyncInFlightTimer < 5.0f)
                    return;

                // Safety timeout if a native coroutine never invoked its callback
                _asyncInFlight = false;
                _asyncInFlightTimer = 0f;
            }

            if (asyncQueue.Count == 0)
                return;

            PendingPortraitRequest req = asyncQueue.Dequeue();
            if (portraitCache.TryGetValue(req.CacheKey, out Sprite cached) && IsSpriteValid(cached))
            {
                pendingLoadIds.Remove(req.CacheKey);
                if (pendingTargetImages.TryGetValue(req.CacheKey, out var cachedWaiters))
                {
                    pendingTargetImages.Remove(req.CacheKey);
                    ApplySpriteToTargets(cachedWaiters, cached);
                }
                return;
            }

            _asyncInFlight = true;
            _asyncInFlightTimer = 0f;

            try
            {
                Action<Sprite> callback = (Sprite loadedSprite) =>
                {
                    _asyncInFlight = false;
                    _asyncInFlightTimer = 0f;
                    pendingLoadIds.Remove(req.CacheKey);
                    pendingTargetImages.TryGetValue(req.CacheKey, out var waitingImages);
                    pendingTargetImages.Remove(req.CacheKey);

                    if (IsSpriteValid(loadedSprite))
                    {
                        Rect crop = CalculateFaceCropRect(loadedSprite);
                        SaveThumbnail(loadedSprite.texture, crop, req.ThumbBasePath);

                        Sprite generatedThumb = LoadThumbnailSprite(req.ThumbBasePath);
                        Sprite finalSprite = IsSpriteValid(generatedThumb) ? generatedThumb : loadedSprite;

                        finalSprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                        UnityEngine.Object.DontDestroyOnLoad(finalSprite);
                        gcRoots.Add(finalSprite);
                        portraitCache[req.CacheKey] = finalSprite;

                        ApplySpriteToTargets(waitingImages, finalSprite);
                    }
                    else
                    {
                        missingPortraitCache.Add(req.CacheKey);
                    }
                };

                Il2CppSystem.Collections.IEnumerator coroutine = null;
                if (req.IsGSD1)
                {
                    if (_s1FaceLoader == null || _s1FaceLoader.Pointer == IntPtr.Zero)
                    {
                        _s1FaceLoader = Ws_face_c.CreateInstance(runner.transform);
                    }
                    if (_s1FaceLoader != null && _s1FaceLoader.Pointer != IntPtr.Zero)
                    {
                        coroutine = _s1FaceLoader.GetFaceSprite((short)req.S1FaceId, callback);
                    }
                }
                else
                {
                    Sprite syncSprite = ImageLoader.LoadImage(req.CharId);
                    if (IsSpriteValid(syncSprite))
                    {
                        callback(syncSprite);
                        return;
                    }
                    coroutine = ImageLoader.LoadAsyncImage(req.CharId, callback);
                }

                if (coroutine != null)
                {
                    runner.StartCoroutine(coroutine);
                }
                else
                {
                    _asyncInFlight = false;
                    pendingLoadIds.Remove(req.CacheKey);
                    pendingTargetImages.Remove(req.CacheKey);
                    missingPortraitCache.Add(req.CacheKey);
                }
            }
            catch
            {
                _asyncInFlight = false;
                pendingLoadIds.Remove(req.CacheKey);
                pendingTargetImages.Remove(req.CacheKey);
                missingPortraitCache.Add(req.CacheKey);
            }
        }

        private static void ApplySpriteToTargets(List<Image> targets, Sprite sprite)
        {
            if (targets == null || !IsSpriteValid(sprite)) return;

            foreach (var img in targets)
            {
                if (img != null && img.Pointer != IntPtr.Zero)
                {
                    img.sprite = sprite;
                    img.preserveAspect = true;
                    img.color = Color.white;
                    if (!img.gameObject.activeSelf)
                        img.gameObject.SetActive(true);
                }
            }
        }

        /// <summary>
        /// Crop 1:1 square face region from custom texture for sharp, non-distorted rendering
        /// </summary>
        private static Sprite CreateSquareFaceSprite(Texture2D sourceTex)
        {
            if (sourceTex == null || sourceTex.Pointer == IntPtr.Zero) return null;

            int width = sourceTex.width;
            int height = sourceTex.height;
            if (width <= 0 || height <= 0) return null;

            int cropSize = Mathf.Min(width, height);
            float posX = (width - cropSize) * 0.5f;
            float posY = height > width ? (height - cropSize) : 0f; // Top square for face

            Rect cropRect = new Rect(posX, posY, cropSize, cropSize);
            Sprite sprite = Sprite.Create(
                sourceTex,
                cropRect,
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect
            );
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            UnityEngine.Object.DontDestroyOnLoad(sprite);
            gcRoots.Add(sprite);
            return sprite;
        }

        private static void DestroyDuplicateContainers(GameObject slotUI, GameObject keepContainer)
        {
            if (slotUI == null || slotUI.transform == null) return;
            for (int i = slotUI.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = slotUI.transform.GetChild(i);
                if (child == null) continue;
                if (child.gameObject.name == "PartyPortraits" && child.gameObject != keepContainer)
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }
        }

        /// <summary>
        /// Cleanup containers on menu close
        /// </summary>
        public static void Cleanup()
        {
            foreach (var container in slotPortraitContainers.Values)
            {
                if (container != null)
                {
                    container.SetActive(false);
                    UnityEngine.Object.Destroy(container);
                }
            }
            slotPortraitContainers.Clear();
        }
    }
}
