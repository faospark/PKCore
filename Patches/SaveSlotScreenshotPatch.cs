using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using BepInEx;
using EventOverlayClass;

namespace PKCore.Patches
{
    /// <summary>
    /// Displays area thumbnails in the background of each save slot in the Save/Load window.
    /// Priority:
    ///   1. Custom texture from PKCore/Textures/ ("savethumb_<location_slug>" or "savethumb_hp_hmap_XX") — supports both S1 & S2.
    ///   2. Suikoden II built-in Templeton World Map thumbnails ("gsd2/hd/honprg/csr/hp_hmap_XX").
    /// Rendered behind slot text and party portraits (SetAsFirstSibling) for a clean backdrop look.
    /// </summary>
    [HarmonyPatch]
    public static class SaveSlotScreenshotPatch
    {
        private const string BACKDROP_OBJ_NAME = "PKCore_AreaScreenshotBackdrop";
        private const int HQ_TOWN_INDEX = 15; // 0x0F in EventOverlayClass.town

        private static bool _monitorRegistered = false;
        private static bool _townMapBuilt = false;
        private static TextMasterData.Lang _townMapLanguage = TextMasterData.Lang.Max;

        // Language-independent Suikoden I VillageManager.GetVillageNameID -> canonical thumbnail slug
        private static readonly Dictionary<int, string> s_s1NameIdToSlug = new Dictionary<int, string>
        {
            { 699,  "qlon_temple" },
            { 784,  "gregminster" },
            { 785,  "rockland" },
            { 786,  "lenankamp" },
            { 787,  "sarady" },
            { 788,  "kwaba" },
            { 789,  "mt_seifu" },
            { 790,  "mt_tigerwolf" },
            { 791,  "floating_garden" },
            { 792,  "seika" },
            { 793,  "kaku" },
            { 794,  "kouan" },
            { 795,  "garan" },
            { 796,  "great_forest_village" },
            { 797,  "pirates_fortress" },
            { 798,  "dwarves_trail" },
            { 799,  "village_of_the_dwarves" },
            { 800,  "dwarves_vault" },
            { 801,  "village_of_the_elves" },
            { 802,  "burnt_village_of_the_elves" },
            { 803,  "pannu_yakuta_castle" },
            { 804,  "antei" },
            { 805,  "teien" },
            { 806,  "rikon" },
            { 807,  "liukans_hermitage" },
            { 808,  "soniere_prison" },
            { 809,  "scarleticia_castle" },
            { 810,  "northern_checkpoint" },
            { 811,  "warriors_village" },
            { 812,  "lorimar" },
            { 813,  "neclords_castle" },
            { 814,  "dragons_den" },
            { 815,  "dragon_knights_fortress" },
            { 816,  "kirov" },
            { 817,  "kalekka" },
            { 818,  "secret_factory" },
            { 819,  "moravia_castle" },
            { 820,  "village_of_the_hidden_rune" },
            { 821,  "shasarazade_fortress" },
            { 2487, "magicians_island" },
            { 2488, "toran_castle" },
            { 2490, "headquarters" },
            { 2491, "seek_valley" },
        };

        // Language-independent Suikoden II savedata_c.GetMachiNameSID -> canonical thumbnail slug
        private static readonly Dictionary<int, string> s_s2SidToSlug = new Dictionary<int, string>
        {
            { 3036, "tenzan_pass" },
            { 3037, "kyaro_town" },
            { 3038, "mercenary_fortress" },
            { 3039, "toto_village" },
            { 3040, "ryube_village" },
            { 3041, "north_sparrow_pass" },
            { 3042, "muse_city" },
            { 3043, "white_deer_inn" },
            { 3044, "sindar_ruins" },
            { 3045, "coronet_town" },
            { 3046, "muse_highland_checkpoint" },
            { 3047, "kuskus_town" },
            { 3048, "south_window_city" },
            { 3049, "north_window" },
            { 3050, "radat_town" },
            { 3051, "cave_of_the_wind" },
            { 3052, "greenhill_city" },
            { 3053, "forest_village" },
            { 3054, "path_to_matilda" },
            { 3055, "muse_greenhill_checkpoint" },
            { 3056, "banner_village" },
            { 3057, "rokkaku_hamlet" },
            { 3058, "banner_pass" },
            { 3059, "gregminster" },
            { 3060, "tinto_city" },
            { 3061, "tinto_mines" },
            { 3062, "crom_village" },
            { 3063, "drakemouth_village" },
            { 3064, "tigermouth_village" },
            { 3065, "two_river_sewers" },
            { 3066, "two_river_city" },
            { 3067, "lakewest_town" },
            { 3068, "kobold_village" },
            { 3069, "rockaxe" },
            { 3070, "muse_matilda_checkpoint" },
            { 3071, "highway_village" },
            { 3072, "rakutei_mountain" },
            { 3073, "lrenouille" },
            { 3074, "sajah_village" },
            { 3075, "headquarters" },
        };

        // Normalized town name -> Templeton hp_hmap_XX index
        private static readonly Dictionary<string, int> s_townNameToIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Loaded Templeton sprites keyed by hmap index
        private static readonly Dictionary<int, Sprite> s_hmapSpriteCache = new Dictionary<int, Sprite>();
        private static readonly HashSet<int> s_failedHmapIndices = new HashSet<int>();
        private static readonly Dictionary<int, string> s_townIndexToName = new Dictionary<int, string>();
        private static readonly HashSet<string> s_loggedResolutions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Loaded custom texture sprites keyed by slug
        private static readonly Dictionary<string, Sprite> s_customSpriteCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> s_missingCustomKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static readonly List<UnityEngine.Object> s_gcRoots = new List<UnityEngine.Object>();

        // Strictly sequential async ResourceLoader queue (1 active load at a time)
        // Suikoden HD's ResourceLoader collides when multiple assets from the same bundle are requested concurrently!
        private sealed class PendingLoad
        {
            public int Index;
            public readonly List<PendingTarget> Targets = new List<PendingTarget>();
        }

        private struct PendingTarget
        {
            public GameObject BackdropObj;
            public Image BackdropImage;
        }

        private static readonly Dictionary<int, PendingLoad> s_pendingByIndex = new Dictionary<int, PendingLoad>();
        private static readonly Queue<int> s_loadQueue = new Queue<int>();
        private static int s_activeLoadIndex = -1;
        private static ResourceLoader s_activeLoader = null;
        // Track which hmap index each slot currently expects so recycled slots never get stale async sprites
        private static readonly Dictionary<IntPtr, int> s_slotExpectedIndex = new Dictionary<IntPtr, int>();

        private static string GetSaveThumbsDir(bool isGsd1)
        {
            return Path.Combine(Paths.GameRootPath, "PKCore", "Textures", "SaveThumbs", isGsd1 ? "gsd1" : "gsd2");
        }

        private static void EnsureSaveThumbsFolders()
        {
            try
            {
                Directory.CreateDirectory(GetSaveThumbsDir(isGsd1: true));
                Directory.CreateDirectory(GetSaveThumbsDir(isGsd1: false));
            }
            catch { }
        }

        [HarmonyPatch(typeof(UISaveLoad1), nameof(UISaveLoad1.Init))]
        [HarmonyPostfix]
        public static void UISaveLoad1_Init_Postfix(UISaveLoad1 __instance)
        {
            if (__instance == null || !Plugin.Config.ShowSaveSlotScreenshots.Value)
                return;

            EnsureSaveThumbsFolders();
            CleanupInvalidCache();
        }

        [HarmonyPatch(typeof(UISaveLoad2), nameof(UISaveLoad2.Init))]
        [HarmonyPostfix]
        public static void UISaveLoad2_Init_Postfix(UISaveLoad2 __instance)
        {
            if (__instance == null || !Plugin.Config.ShowSaveSlotScreenshots.Value)
                return;

            EnsureSaveThumbsFolders();
            CleanupInvalidCache();
            EnsureTownMapBuilt();
            AttachMonitor(__instance.gameObject);
        }

        private static void AttachMonitor(GameObject go)
        {
            if (!_monitorRegistered)
            {
                if (!Il2CppInterop.Runtime.Injection.ClassInjector.IsTypeRegisteredInIl2Cpp<SaveSlotScreenshotMonitor>())
                {
                    Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<SaveSlotScreenshotMonitor>();
                }
                _monitorRegistered = true;
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += (Action<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode>)OnSceneLoaded;
            }

            if (go.GetComponent<SaveSlotScreenshotMonitor>() == null)
            {
                go.AddComponent<SaveSlotScreenshotMonitor>();
            }
        }

        private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            CleanupInvalidCache();
        }

        private static void CleanupInvalidCache()
        {
            List<int> staleHmap = null;
            foreach (var kvp in s_hmapSpriteCache)
            {
                if (!IsSpriteValid(kvp.Value))
                {
                    staleHmap ??= new List<int>();
                    staleHmap.Add(kvp.Key);
                }
            }
            if (staleHmap != null)
            {
                foreach (int k in staleHmap)
                    s_hmapSpriteCache.Remove(k);
            }

            List<string> staleCustom = null;
            foreach (var kvp in s_customSpriteCache)
            {
                if (!IsSpriteValid(kvp.Value))
                {
                    staleCustom ??= new List<string>();
                    staleCustom.Add(kvp.Key);
                }
            }
            if (staleCustom != null)
            {
                foreach (string k in staleCustom)
                    s_customSpriteCache.Remove(k);
            }

            s_missingCustomKeys.Clear();
            s_pendingByIndex.Clear();
            s_loadQueue.Clear();
            s_activeLoadIndex = -1;
            s_activeLoader = null;
            s_slotExpectedIndex.Clear();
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

        private static void EnsureTownMapBuilt()
        {
            TextMasterData.Lang currentLang = TextMasterData.CurrentLanguage;
            if (_townMapBuilt && _townMapLanguage == currentLang && s_townNameToIndex.Count > 0)
                return;

            try
            {
                // Populate real SID_HONPRG message IDs into town_dt.town_data (idempotent)
                town_dt.idp_init_town_dt();

                var data = town_dt.town_data;
                if (data == null || data.Length == 0)
                    return;

                s_townNameToIndex.Clear();
                s_townIndexToName.Clear();
                for (int i = 0; i < data.Length; i++)
                {
                    var entry = data[i];
                    if (entry == null) continue;

                    string name = null;
                    try
                    {
                        name = string_h.SID_HONPRG(entry.name);
                    }
                    catch { }

                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    string normalized = NormalizeLocationName(name);
                    if (!string.IsNullOrEmpty(normalized))
                    {
                        s_townIndexToName[i] = normalized;
                        if (!s_townNameToIndex.ContainsKey(normalized))
                        {
                            s_townNameToIndex[normalized] = i;
                        }
                    }
                }

                _townMapBuilt = true;
                _townMapLanguage = currentLang;
                if (Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogInfo($"[SaveSlotScreenshot] Built Templeton map lookup ({s_townNameToIndex.Count} locations).");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotScreenshot] Failed to build Templeton map lookup: {ex.Message}");
            }
        }

        private static string NormalizeLocationName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            return raw.Replace("\r", "").Replace("\n", " ").Trim();
        }

        private static string BuildLocationSlug(string locationName)
        {
            if (string.IsNullOrWhiteSpace(locationName)) return null;
            var sb = new StringBuilder();
            bool lastUnderscore = true;
            for (int i = 0; i < locationName.Length; i++)
            {
                char c = locationName[i];
                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(char.ToLowerInvariant(c));
                    lastUnderscore = false;
                }
                else if ((c == ' ' || c == '-' || c == '_') && !lastUnderscore)
                {
                    sb.Append('_');
                    lastUnderscore = true;
                }
            }
            string result = sb.ToString().TrimEnd('_');
            return result.Length > 0 ? result : null;
        }

        private static Sprite TryLoadCustomSprite(string slug, bool isGsd1)
        {
            if (string.IsNullOrEmpty(slug))
                return null;

            string cacheKey = $"{(isGsd1 ? "gsd1" : "gsd2")}_{slug}";
            if (s_customSpriteCache.TryGetValue(cacheKey, out Sprite cached))
            {
                if (IsSpriteValid(cached))
                    return cached;
                s_customSpriteCache.Remove(cacheKey);
            }

            if (s_missingCustomKeys.Contains(cacheKey))
                return null;

            try
            {
                Texture2D tex = null;
                string folder = GetSaveThumbsDir(isGsd1);
                string ddsPath = Path.Combine(folder, slug + ".dds");
                string pngPath = Path.Combine(folder, slug + ".png");

                if (File.Exists(ddsPath))
                {
                    tex = AssetLoader.LoadTextureFromFile(ddsPath, cacheKey, "SaveThumb");
                }
                else if (File.Exists(pngPath))
                {
                    byte[] bytes = File.ReadAllBytes(pngPath);
                    if (bytes != null && bytes.Length > 0)
                    {
                        tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!ImageConversion.LoadImage(tex, bytes))
                        {
                            UnityEngine.Object.Destroy(tex);
                            tex = null;
                        }
                    }
                }

                if (tex != null && tex.Pointer != IntPtr.Zero && tex.width > 0 && tex.height > 0)
                {
                    tex.filterMode = FilterMode.Bilinear;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    UnityEngine.Object.DontDestroyOnLoad(tex);
                    s_gcRoots.Add(tex);

                    Sprite sprite = Sprite.Create(
                        tex,
                        new Rect(0, 0, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f),
                        100f,
                        0,
                        SpriteMeshType.FullRect
                    );
                    sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    UnityEngine.Object.DontDestroyOnLoad(sprite);
                    s_gcRoots.Add(sprite);

                    s_customSpriteCache[cacheKey] = sprite;
                    return sprite;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[SaveSlotScreenshot] Failed loading custom save thumb {cacheKey}: {ex.Message}");
            }

            s_missingCustomKeys.Add(cacheKey);
            return null;
        }

        private static void TryExportTempletonSprite(int hmapIdx, Sprite sprite)
        {
            if (!IsSpriteValid(sprite))
                return;

            try
            {
                string folder = GetSaveThumbsDir(isGsd1: false);
                string baseName = $"hp_hmap_{hmapIdx:D2}";
                string pngPath = Path.Combine(folder, baseName + ".png");
                string ddsPath = Path.Combine(folder, baseName + ".dds");

                if (File.Exists(pngPath) || File.Exists(ddsPath))
                    return;

                Texture2D sourceTex = sprite.texture;
                Rect rect = sprite.textureRect;
                int cropX = Mathf.Clamp(Mathf.RoundToInt(rect.x), 0, sourceTex.width - 1);
                int cropY = Mathf.Clamp(Mathf.RoundToInt(rect.y), 0, sourceTex.height - 1);
                int cropW = Mathf.Clamp(Mathf.RoundToInt(rect.width), 1, sourceTex.width - cropX);
                int cropH = Mathf.Clamp(Mathf.RoundToInt(rect.height), 1, sourceTex.height - cropY);

                RenderTexture rt = null;
                RenderTexture prevRt = RenderTexture.active;
                Texture2D readTex = null;
                try
                {
                    rt = RenderTexture.GetTemporary(cropW, cropH, 0, RenderTextureFormat.ARGB32);

                    float scaleX = (float)cropW / sourceTex.width;
                    float scaleY = (float)cropH / sourceTex.height;
                    float offsetX = (float)cropX / sourceTex.width;
                    float offsetY = (float)cropY / sourceTex.height;

                    Graphics.Blit(sourceTex, rt, new Vector2(scaleX, scaleY), new Vector2(offsetX, offsetY));

                    RenderTexture.active = rt;
                    readTex = new Texture2D(cropW, cropH, TextureFormat.RGBA32, false);
                    readTex.ReadPixels(new Rect(0, 0, cropW, cropH), 0, 0);
                    readTex.Apply(false, false);

                    byte[] pngBytes = ImageConversion.EncodeToPNG(readTex);
                    if (pngBytes != null && pngBytes.Length > 0)
                    {
                        Directory.CreateDirectory(folder);
                        File.WriteAllBytes(pngPath, pngBytes);
                        s_townIndexToName.TryGetValue(hmapIdx, out string townName);
                        Plugin.Log.LogInfo($"[SaveSlotScreenshot] Exported {baseName}.png (town='{townName ?? "?"}', sprite='{sprite.name}', {cropW}x{cropH})");
                    }
                }
                finally
                {
                    RenderTexture.active = prevRt;
                    if (rt != null) RenderTexture.ReleaseTemporary(rt);
                    if (readTex != null) UnityEngine.Object.Destroy(readTex);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[SaveSlotScreenshot] Failed exporting hp_hmap_{hmapIdx:D2}.png: {ex.Message}");
            }
        }

        // =====================================================================
        // Async ResourceLoader Monitor
        // =====================================================================

        public class SaveSlotScreenshotMonitor : MonoBehaviour
        {
            public SaveSlotScreenshotMonitor(IntPtr ptr) : base(ptr) { }

            private void Update()
            {
                // 1. Check currently active sequential load
                if (s_activeLoader != null)
                {
                    if (s_activeLoader.IsLoading)
                        return;

                    int idx = s_activeLoadIndex;
                    ResourceLoader finishedLoader = s_activeLoader;
                    s_activeLoader = null;
                    s_activeLoadIndex = -1;

                    s_pendingByIndex.TryGetValue(idx, out PendingLoad pending);
                    s_pendingByIndex.Remove(idx);

                    Sprite sprite = null;
                    try
                    {
                        if (finishedLoader.Asset != null)
                        {
                            sprite = finishedLoader.Asset.TryCast<Sprite>();
                        }
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning($"[SaveSlotScreenshot] Failed casting hp_hmap_{idx:D2} to Sprite: {ex.Message}");
                    }

                    if (IsSpriteValid(sprite))
                    {
                        sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                        UnityEngine.Object.DontDestroyOnLoad(sprite);
                        s_gcRoots.Add(sprite);
                        if (sprite.texture != null)
                        {
                            sprite.texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                            UnityEngine.Object.DontDestroyOnLoad(sprite.texture);
                            s_gcRoots.Add(sprite.texture);
                        }

                        s_hmapSpriteCache[idx] = sprite;
                        TryExportTempletonSprite(idx, sprite);

                        if (pending != null)
                        {
                            for (int t = 0; t < pending.Targets.Count; t++)
                            {
                                var target = pending.Targets[t];
                                if (target.BackdropObj == null || target.BackdropObj.Pointer == IntPtr.Zero ||
                                    target.BackdropImage == null || target.BackdropImage.Pointer == IntPtr.Zero)
                                    continue;

                                if (s_slotExpectedIndex.TryGetValue(target.BackdropObj.Pointer, out int expected) && expected != idx)
                                    continue;

                                target.BackdropImage.sprite = sprite;
                                target.BackdropImage.color = new Color(1f, 1f, 1f, 0.70f);
                                target.BackdropObj.SetActive(true);
                            }
                        }
                    }
                    else
                    {
                        s_failedHmapIndices.Add(idx);
                    }
                }

                // 2. Start next queued load (strictly 1 at a time)
                while (s_activeLoader == null && s_loadQueue.Count > 0)
                {
                    int nextIdx = s_loadQueue.Dequeue();
                    if (s_hmapSpriteCache.ContainsKey(nextIdx) || s_failedHmapIndices.Contains(nextIdx))
                    {
                        s_pendingByIndex.Remove(nextIdx);
                        continue;
                    }

                    string assetPath = $"gsd2/hd/honprg/csr/hp_hmap_{nextIdx.ToString().PadLeft(2, '0')}";
                    try
                    {
                        s_activeLoadIndex = nextIdx;
                        s_activeLoader = ResourceLoader.LoadAssetFile<Sprite>(assetPath);
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning($"[SaveSlotScreenshot] Failed starting load for {assetPath}: {ex.Message}");
                        s_failedHmapIndices.Add(nextIdx);
                        s_pendingByIndex.Remove(nextIdx);
                        s_activeLoadIndex = -1;
                        s_activeLoader = null;
                    }
                }
            }
        }

        // =====================================================================
        // Slot Hooks (Backdrop behind text & portraits inside UISaveLoadSlot)
        // =====================================================================

        [HarmonyPatch(typeof(UISaveLoadSlot), nameof(UISaveLoadSlot.UpdateItem))]
        [HarmonyPostfix]
        public static void UISaveLoadSlot_UpdateItem_Postfix(UISaveLoadSlot __instance, int index, SaveDataSlotInfo info)
        {
            if (!Plugin.Config.ShowSaveSlotScreenshots.Value || __instance == null)
                return;

            try
            {
                UpdateSlotBackdrop(__instance, index, info);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotScreenshot] Error in UpdateItem_Postfix for slot {index}: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(UISaveLoadBase), nameof(UISaveLoadBase.OnUpdateItem))]
        [HarmonyPostfix]
        public static void UISaveLoadBase_OnUpdateItem_Postfix(UISaveLoadBase __instance, int itemCount, SaveDataSlotInfo info, GameObject obj)
        {
            if (!Plugin.Config.ShowSaveSlotScreenshots.Value || obj == null)
                return;

            try
            {
                UISaveLoadSlot slotInstance = obj.GetComponent<UISaveLoadSlot>();
                if (slotInstance == null) return;

                UpdateSlotBackdrop(slotInstance, itemCount, info);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotScreenshot] Error in OnUpdateItem_Postfix for slot {itemCount}: {ex.Message}");
            }
        }

        private static bool IsS1SaveWindowOrTransfer(int slotNo)
        {
            if (UISaveLoad2.Inst == null)
                return true;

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

        private static void UpdateSlotBackdrop(UISaveLoadSlot slotInstance, int slotNo, SaveDataSlotInfo info)
        {
            GameObject targetUI = slotInstance.objSet01 != null ? slotInstance.objSet01 : slotInstance.gameObject;
            if (targetUI == null) return;

            Transform existingBackdrop = targetUI.transform.Find(BACKDROP_OBJ_NAME);

            bool hasData = info != null ? (info.isDataExist && !info.isInvalidData) : (slotInstance.m_IsDataExist && !slotInstance.m_IsInvalidData);
            if (!hasData)
            {
                HideBackdrop(existingBackdrop);
                return;
            }

            bool isS1OrTransfer = IsS1SaveWindowOrTransfer(slotNo);
            string mapText = NormalizeLocationName(slotInstance.set?.txtMap?.text);

            // 1. Priority 1: Dedicated SaveThumbs/{gsd1|gsd2}/<location_slug>.(dds|png)
            // Resolve via language-independent numeric save-data IDs first so every language works!
            string canonicalSlug = ResolveCanonicalSlug(slotNo, isS1OrTransfer);
            Sprite customSprite = TryLoadCustomSprite(canonicalSlug, isGsd1: isS1OrTransfer);
            if (!IsSpriteValid(customSprite) && isS1OrTransfer && canonicalSlug == "headquarters")
            {
                customSprite = TryLoadCustomSprite("toran_castle", isGsd1: true);
            }
            if (!IsSpriteValid(customSprite))
            {
                string textSlug = BuildLocationSlug(mapText);
                if (!string.IsNullOrEmpty(textSlug) && !string.Equals(textSlug, canonicalSlug, StringComparison.OrdinalIgnoreCase))
                {
                    customSprite = TryLoadCustomSprite(textSlug, isGsd1: isS1OrTransfer);
                }
            }

            // 2. Priority 2 (S2 only): SaveThumbs/gsd2/hp_hmap_XX.(dds|png) override, then built-in Templeton sprite
            int hmapIdx = -1;
            if (!IsSpriteValid(customSprite) && !isS1OrTransfer)
            {
                EnsureTownMapBuilt();
                hmapIdx = ResolveTempletonIndex(slotInstance, slotNo, mapText);
                string resKey = $"{mapText}|{hmapIdx}";
                if (Plugin.Config.DetailedLogs.Value && !string.IsNullOrEmpty(mapText) && s_loggedResolutions.Add(resKey))
                {
                    s_townIndexToName.TryGetValue(hmapIdx, out string mappedTown);
                    Plugin.Log.LogInfo($"[SaveSlotScreenshot] Resolved '{mapText}' -> hp_hmap_{hmapIdx:D2} (town_dt='{mappedTown ?? "none"}')");
                }
                if (hmapIdx >= 0)
                {
                    customSprite = TryLoadCustomSprite($"hp_hmap_{hmapIdx:D2}", isGsd1: false);
                }
            }

            if (!IsSpriteValid(customSprite) && (hmapIdx < 0 || s_failedHmapIndices.Contains(hmapIdx)))
            {
                HideBackdrop(existingBackdrop);
                return;
            }

            GameObject backdropObj;
            Image backdropImage;

            if (existingBackdrop != null)
            {
                backdropObj = existingBackdrop.gameObject;
                backdropImage = backdropObj.GetComponent<Image>();
            }
            else
            {
                backdropObj = CreateBackdropWidget(slotInstance, targetUI, out backdropImage);
            }

            if (backdropObj == null || backdropImage == null)
                return;

            backdropObj.layer = targetUI.layer;
            // Always keep behind text and party portraits
            backdropObj.transform.SetAsFirstSibling();

            if (IsSpriteValid(customSprite))
            {
                s_slotExpectedIndex[backdropObj.Pointer] = -1;
                backdropImage.sprite = customSprite;
                backdropImage.color = new Color(1f, 1f, 1f, 0.70f);
                backdropObj.SetActive(true);
                return;
            }

            s_slotExpectedIndex[backdropObj.Pointer] = hmapIdx;

            if (s_hmapSpriteCache.TryGetValue(hmapIdx, out Sprite cached) && IsSpriteValid(cached))
            {
                backdropImage.sprite = cached;
                backdropImage.color = new Color(1f, 1f, 1f, 0.70f);
                backdropObj.SetActive(true);
                return;
            }

            backdropObj.SetActive(false);
            RequestTempletonSprite(hmapIdx, backdropObj, backdropImage);
        }

        private static void HideBackdrop(Transform existingBackdrop)
        {
            if (existingBackdrop == null) return;
            s_slotExpectedIndex[existingBackdrop.gameObject.Pointer] = -1;
            existingBackdrop.gameObject.SetActive(false);
        }

        private static string ResolveCanonicalSlug(int slotNo, bool isS1OrTransfer)
        {
            try
            {
                if (isS1OrTransfer)
                {
                    if (UISaveLoad1.Inst != null && UISaveLoad1.Inst.saveDataList != null &&
                        UISaveLoad1.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                        slotInfo?.data?.party_data != null)
                    {
                        var pd = slotInfo.data.party_data;
                        int nameId = VillageManager.GetVillageNameID(pd.area_no, pd.vil_no) & 0xFFFF;
                        if (s_s1NameIdToSlug.TryGetValue(nameId, out string slug))
                            return slug;
                    }
                }
                else
                {
                    if (UISaveLoad2.Inst != null && UISaveLoad2.Inst.saveDataList != null &&
                        UISaveLoad2.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                        slotInfo?.data2?.game_data != null)
                    {
                        var gd = slotInfo.data2.game_data;
                        int sid = savedata_c.GetMachiNameSID(gd.area_no, gd.town_no);
                        if (s_s2SidToSlug.TryGetValue(sid, out string slug))
                            return slug;
                    }
                }
            }
            catch { }
            return null;
        }

        private static int ResolveTempletonIndex(UISaveLoadSlot slotInstance, int slotNo, string normalized)
        {
            // 1. Direct exact match against Templeton's localized town_dt names
            if (!string.IsNullOrEmpty(normalized) && s_townNameToIndex.TryGetValue(normalized, out int exactIdx))
            {
                return exactIdx;
            }

            // 2. Check if this save's location is the player's Headquarters (by language-independent SID or custom HQ name)
            if (UISaveLoad2.Inst != null && UISaveLoad2.Inst.saveDataList != null &&
                UISaveLoad2.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                slotInfo?.data2?.game_data != null)
            {
                var gd = slotInfo.data2.game_data;
                try
                {
                    if (savedata_c.GetMachiNameSID(gd.area_no, gd.town_no) == 3075)
                        return HQ_TOWN_INDEX;
                }
                catch { }

                string hqName = NormalizeLocationName(gd.base_name);
                string mHqName = NormalizeLocationName(gd.m_base_name);

                if (!string.IsNullOrEmpty(normalized))
                {
                    if ((!string.IsNullOrEmpty(hqName) && normalized.IndexOf(hqName, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (!string.IsNullOrEmpty(mHqName) && normalized.IndexOf(mHqName, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        normalized.IndexOf("Headquarters", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return HQ_TOWN_INDEX;
                    }
                }
            }

            // 3. Partial / contains fallback (e.g. "Muse-Highland Checkpoint" -> "Highland Checkpoint")
            if (!string.IsNullOrEmpty(normalized) && normalized.Length >= 3)
            {
                foreach (var kvp in s_townNameToIndex)
                {
                    if (kvp.Key.Length < 3) continue;
                    if (normalized.IndexOf(kvp.Key, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        kvp.Key.IndexOf(normalized, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return kvp.Value;
                    }
                }
            }

            return -1;
        }

        private static void RequestTempletonSprite(int hmapIdx, GameObject backdropObj, Image backdropImage)
        {
            if (UISaveLoad2.Inst != null)
            {
                AttachMonitor(UISaveLoad2.Inst.gameObject);
            }

            var target = new PendingTarget
            {
                BackdropObj = backdropObj,
                BackdropImage = backdropImage
            };

            if (s_pendingByIndex.TryGetValue(hmapIdx, out PendingLoad existing))
            {
                existing.Targets.Add(target);
                return;
            }

            var pending = new PendingLoad { Index = hmapIdx };
            pending.Targets.Add(target);
            s_pendingByIndex[hmapIdx] = pending;
            s_loadQueue.Enqueue(hmapIdx);
        }

        private static GameObject CreateBackdropWidget(UISaveLoadSlot slotInstance, GameObject parentUI, out Image backdropImage)
        {
            GameObject backdropObj = new GameObject(BACKDROP_OBJ_NAME);
            backdropObj.layer = parentUI.layer;
            backdropObj.transform.SetParent(parentUI.transform, false);

            // Place behind all text & portraits, sized cleanly across the right side of the slot body
            RectTransform rect = backdropObj.AddComponent<RectTransform>();
            RectTransform diffRect = slotInstance.set?.txtDifficulty != null
                ? slotInstance.set.txtDifficulty.GetComponent<RectTransform>()
                : null;

            if (diffRect != null)
            {
                rect.anchorMin = diffRect.anchorMin;
                rect.anchorMax = diffRect.anchorMax;
                rect.pivot = new Vector2(1f, 0.5f);
                rect.sizeDelta = new Vector2(390f, 218f);
                float rightEdgeX = diffRect.anchoredPosition.x + diffRect.sizeDelta.x * (1f - diffRect.pivot.x);
                rect.anchoredPosition = new Vector2(rightEdgeX + 12f, diffRect.anchoredPosition.y - 110f);
            }
            else
            {
                rect.anchorMin = new Vector2(1f, 0.5f);
                rect.anchorMax = new Vector2(1f, 0.5f);
                rect.pivot = new Vector2(1f, 0.5f);
                rect.sizeDelta = new Vector2(390f, 218f);
                rect.anchoredPosition = new Vector2(-6f, -34f);
            }

            backdropImage = backdropObj.AddComponent<Image>();
            backdropImage.preserveAspect = true;
            backdropImage.raycastTarget = false;
            backdropImage.color = new Color(1f, 1f, 1f, 0.70f);

            backdropObj.transform.SetAsFirstSibling();
            return backdropObj;
        }
    }
}
