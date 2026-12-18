using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using BepInEx;

namespace PKCore.Patches
{
    /// <summary>
    /// Displays area thumbnails in the background of each save slot in the Save/Load window.
    /// Uses one pre-packed BC7 DDS sprite sheet per game (savethumbs_gsd1.dds / savethumbs_gsd2.dds)
    /// so all save-slot backdrops share a single Texture2D and uGUI batch with zero per-slot disk I/O
    /// or async AssetBundle loading. Unknown or unmapped locations default to Headquarters.
    /// </summary>
    [HarmonyPatch]
    public static class SaveSlotScreenshotPatch
    {
        private const string BACKDROP_OBJ_NAME = "PKCore_AreaScreenshotBackdrop";

        private const int TILE_WIDTH = 320;
        private const int TILE_HEIGHT = 224;
        private const int ATLAS_COLS = 6;

        private const int S1_TILE_COUNT = 35;
        private const int S1_HQ_TILE = 31; // toran_castle

        private const int S2_TILE_COUNT = 41;
        private const int S2_HQ_TILE = 15; // hp_hmap_15 (Headquarters)

        // Language-independent Suikoden I VillageManager.GetVillageNameID -> GSD1 atlas tile index
        private static readonly Dictionary<int, int> s_s1NameIdToTile = new Dictionary<int, int>
        {
            { 699,  20 }, // qlon_temple
            { 784,   8 }, // gregminster
            { 785,  22 }, // rockland
            { 786,  14 }, // lenankamp
            { 787,  23 }, // sarady
            { 789,  16 }, // mt_seifu
            { 790,  17 }, // mt_tigerwolf
            { 792,  27 }, // seika
            { 793,  10 }, // kaku
            { 794,  13 }, // kouan
            { 796,   7 }, // great_forest_village
            { 798,   5 }, // dwarves_trail
            { 799,  32 }, // village_of_the_dwarves
            { 800,   6 }, // dwarves_vault
            { 801,  33 }, // village_of_the_elves
            { 802,   1 }, // burnt_village_of_the_elves
            { 803,  19 }, // pannu_yakuta_castle
            { 804,   0 }, // antei
            { 805,  30 }, // teien
            { 806,  21 }, // rikon
            { 808,  29 }, // soniere_prison
            { 809,  24 }, // scarleticia_castle
            { 811,  34 }, // warriors_village
            { 813,  18 }, // neclords_castle
            { 814,   4 }, // dragons_den
            { 815,   3 }, // dragon_knights_fortress
            { 816,  12 }, // kirov
            { 817,  11 }, // kalekka
            { 818,  25 }, // secret_factory
            { 819,  15 }, // moravia_castle
            { 821,  28 }, // shasarazade_fortress
            { 2488, 31 }, // toran_castle
            { 2490, 31 }, // headquarters
            { 2491, 26 }, // seek_valley
        };

        // Fallback text-slug -> GSD1 atlas tile index (e.g. S1 save transfer slots or special area names)
        private static readonly Dictionary<string, int> s_s1SlugToTile = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "antei", 0 },
            { "burnt_village_of_the_elves", 1 },
            { "cave_of_the_past", 2 },
            { "dragon_knights_fortress", 3 },
            { "dragons_den", 4 },
            { "dwarves_trail", 5 },
            { "dwarves_vault", 6 },
            { "great_forest_village", 7 },
            { "gregminster", 8 },
            { "gregminster_palace", 9 },
            { "kaku", 10 },
            { "kalekka", 11 },
            { "kirov", 12 },
            { "kouan", 13 },
            { "lenankamp", 14 },
            { "moravia_castle", 15 },
            { "mt_seifu", 16 },
            { "mt_tigerwolf", 17 },
            { "neclords_castle", 18 },
            { "pannu_yakuta_castle", 19 },
            { "qlon_temple", 20 },
            { "rikon", 21 },
            { "rockland", 22 },
            { "sarady", 23 },
            { "scarleticia_castle", 24 },
            { "secret_factory", 25 },
            { "seek_valley", 26 },
            { "seika", 27 },
            { "shasarazade_fortress", 28 },
            { "soniere_prison", 29 },
            { "teien", 30 },
            { "toran_castle", 31 },
            { "headquarters", 31 },
            { "village_of_the_dwarves", 32 },
            { "village_of_the_elves", 33 },
            { "warriors_village", 34 },
        };

        // Language-independent Suikoden II savedata_c.GetMachiNameSID -> GSD2 atlas tile index
        // Tiles 0..28 correspond directly to Templeton hp_hmap_00..hp_hmap_28; tiles 29..40 are custom areas.
        private static readonly Dictionary<int, int> s_s2SidToTile = new Dictionary<int, int>
        {
            { 3036, 37 }, // tenzan_pass
            { 3037,  8 }, // kyaro_town (hp_hmap_08)
            { 3038, 11 }, // mercenary_fortress (hp_hmap_11)
            { 3039,  9 }, // toto_village (hp_hmap_09)
            { 3040, 10 }, // ryube_village (hp_hmap_10)
            { 3041, 33 }, // north_sparrow_pass
            { 3042,  0 }, // muse_city (hp_hmap_00)
            { 3043, 40 }, // white_deer_inn
            { 3044, 36 }, // sindar_ruins
            { 3045,  1 }, // coronet_town (hp_hmap_01)
            { 3046, 25 }, // muse_highland_checkpoint (hp_hmap_25)
            { 3047, 14 }, // kuskus_town (hp_hmap_14)
            { 3048, 13 }, // south_window_city (hp_hmap_13)
            { 3049, 34 }, // north_window
            { 3050, 12 }, // radat_town (hp_hmap_12)
            { 3051, 23 }, // cave_of_the_wind (hp_hmap_23)
            { 3052,  5 }, // greenhill_city (hp_hmap_05)
            { 3053,  4 }, // forest_village (hp_hmap_04)
            { 3054, 28 }, // path_to_matilda (hp_hmap_28)
            { 3055, 27 }, // muse_greenhill_checkpoint (hp_hmap_27)
            { 3056, 30 }, // banner_village
            { 3057, 35 }, // rokkaku_hamlet
            { 3058, 29 }, // banner_pass
            { 3059, 31 }, // gregminster
            { 3060, 21 }, // tinto_city (hp_hmap_21)
            { 3061, 38 }, // tinto_mines
            { 3062, 22 }, // crom_village (hp_hmap_22)
            { 3063, 20 }, // drakemouth_village (hp_hmap_20)
            { 3064, 19 }, // tigermouth_village (hp_hmap_19)
            { 3065, 39 }, // two_river_sewers
            { 3066, 18 }, // two_river_city (hp_hmap_18)
            { 3067, 17 }, // lakewest_town (hp_hmap_17)
            { 3068, 16 }, // kobold_village (hp_hmap_16)
            { 3069,  3 }, // rockaxe (hp_hmap_03)
            { 3070, 26 }, // muse_matilda_checkpoint (hp_hmap_26)
            { 3071,  6 }, // highway_village (hp_hmap_06)
            { 3072, 24 }, // rakutei_mountain (hp_hmap_24)
            { 3073,  2 }, // lrenouille (hp_hmap_02)
            { 3074,  7 }, // sajah_village (hp_hmap_07)
            { 3075, 15 }, // headquarters (hp_hmap_15)
        };

        // Fallback text-slug -> GSD2 atlas tile index
        private static readonly Dictionary<string, int> s_s2SlugToTile = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "muse_city", 0 },
            { "coronet_town", 1 },
            { "lrenouille", 2 },
            { "rockaxe", 3 },
            { "forest_village", 4 },
            { "greenhill_city", 5 },
            { "highway_village", 6 },
            { "sajah_village", 7 },
            { "kyaro_town", 8 },
            { "toto_village", 9 },
            { "ryube_village", 10 },
            { "mercenary_fortress", 11 },
            { "radat_town", 12 },
            { "south_window_city", 13 },
            { "kuskus_town", 14 },
            { "headquarters", 15 },
            { "kobold_village", 16 },
            { "lakewest_town", 17 },
            { "two_river_city", 18 },
            { "tigermouth_village", 19 },
            { "drakemouth_village", 20 },
            { "tinto_city", 21 },
            { "crom_village", 22 },
            { "cave_of_the_wind", 23 },
            { "rakutei_mountain", 24 },
            { "muse_highland_checkpoint", 25 },
            { "highland_checkpoint", 25 },
            { "muse_matilda_checkpoint", 26 },
            { "muse_greenhill_checkpoint", 27 },
            { "greenhill_checkpoint", 27 },
            { "path_to_matilda", 28 },
            { "forest_path", 28 },
            { "banner_pass", 29 },
            { "banner_village", 30 },
            { "gregminster", 31 },
            { "neclords_castle", 32 },
            { "north_sparrow_pass", 33 },
            { "north_window", 34 },
            { "rokkaku_hamlet", 35 },
            { "sindar_ruins", 36 },
            { "tenzan_pass", 37 },
            { "tinto_mines", 38 },
            { "two_river_sewers", 39 },
            { "white_deer_inn", 40 },
        };

        private static Texture2D s_gsd1Atlas;
        private static Texture2D s_gsd2Atlas;
        private static bool s_gsd1AtlasMissing;
        private static bool s_gsd2AtlasMissing;

        private static readonly Dictionary<int, Sprite> s_gsd1SpriteCache = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> s_gsd2SpriteCache = new Dictionary<int, Sprite>();
        private static readonly List<UnityEngine.Object> s_gcRoots = new List<UnityEngine.Object>();

        private static string GetSaveThumbsRoot()
        {
            return Path.Combine(Paths.GameRootPath, "PKCore", "Textures", "SaveThumbs");
        }

        [HarmonyPatch(typeof(UISaveLoad1), nameof(UISaveLoad1.Init))]
        [HarmonyPostfix]
        public static void UISaveLoad1_Init_Postfix(UISaveLoad1 __instance)
        {
            if (__instance == null || !Plugin.Config.EnhancedSaveWindow.Value)
                return;

            CleanupInvalidCache();
            GetAtlasTexture(isGsd1: true);
        }

        [HarmonyPatch(typeof(UISaveLoad2), nameof(UISaveLoad2.Init))]
        [HarmonyPostfix]
        public static void UISaveLoad2_Init_Postfix(UISaveLoad2 __instance)
        {
            if (__instance == null || !Plugin.Config.EnhancedSaveWindow.Value)
                return;

            CleanupInvalidCache();
            GetAtlasTexture(isGsd1: false);
        }

        private static void CleanupInvalidCache()
        {
            if (!IsTextureValid(s_gsd1Atlas))
            {
                s_gsd1Atlas = null;
                s_gsd1SpriteCache.Clear();
            }

            if (!IsTextureValid(s_gsd2Atlas))
            {
                s_gsd2Atlas = null;
                s_gsd2SpriteCache.Clear();
            }

            s_gsd1AtlasMissing = false;
            s_gsd2AtlasMissing = false;
        }

        private static bool IsTextureValid(Texture2D tex)
        {
            if (tex == null || tex.Pointer == IntPtr.Zero)
                return false;

            try
            {
                return tex.width > 0 && tex.height > 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsSpriteValid(Sprite sprite)
        {
            if (sprite == null || sprite.Pointer == IntPtr.Zero)
                return false;

            try
            {
                return IsTextureValid(sprite.texture);
            }
            catch
            {
                return false;
            }
        }

        private static Texture2D GetAtlasTexture(bool isGsd1)
        {
            ref Texture2D cached = ref (isGsd1 ? ref s_gsd1Atlas : ref s_gsd2Atlas);
            ref bool missing = ref (isGsd1 ? ref s_gsd1AtlasMissing : ref s_gsd2AtlasMissing);

            if (IsTextureValid(cached))
                return cached;

            if (missing)
                return null;

            string baseName = isGsd1 ? "savethumbs_gsd1" : "savethumbs_gsd2";
            string root = GetSaveThumbsRoot();
            string ddsPath = Path.Combine(root, baseName + ".dds");
            string pngPath = Path.Combine(root, baseName + ".png");

            try
            {
                Texture2D tex = null;
                if (File.Exists(ddsPath))
                {
                    tex = AssetLoader.LoadTextureFromFile(ddsPath, baseName, "SaveThumbAtlas");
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

                if (IsTextureValid(tex))
                {
                    tex.filterMode = FilterMode.Bilinear;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    UnityEngine.Object.DontDestroyOnLoad(tex);
                    s_gcRoots.Add(tex);

                    cached = tex;
                    if (Plugin.Config.DetailedLogs.Value)
                    {
                        Plugin.Log.LogInfo($"[SaveSlotScreenshot] Loaded atlas {baseName} ({tex.width}x{tex.height}).");
                    }
                    return tex;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[SaveSlotScreenshot] Failed loading atlas {baseName}: {ex.Message}");
            }

            missing = true;
            return null;
        }

        private static Sprite GetAtlasSprite(bool isGsd1, int tileIndex)
        {
            int maxTiles = isGsd1 ? S1_TILE_COUNT : S2_TILE_COUNT;
            int hqTile = isGsd1 ? S1_HQ_TILE : S2_HQ_TILE;

            if (tileIndex < 0 || tileIndex >= maxTiles)
                tileIndex = hqTile;

            var cache = isGsd1 ? s_gsd1SpriteCache : s_gsd2SpriteCache;
            if (cache.TryGetValue(tileIndex, out Sprite cached) && IsSpriteValid(cached))
                return cached;

            Texture2D atlas = GetAtlasTexture(isGsd1);
            if (!IsTextureValid(atlas))
                return null;

            int col = tileIndex % ATLAS_COLS;
            int row = tileIndex / ATLAS_COLS;

            int x = col * TILE_WIDTH;
            int y = atlas.height - (row + 1) * TILE_HEIGHT;

            if (x < 0 || y < 0 || x + TILE_WIDTH > atlas.width || y + TILE_HEIGHT > atlas.height)
            {
                if (tileIndex != hqTile)
                    return GetAtlasSprite(isGsd1, hqTile);
                return null;
            }

            Sprite sprite = Sprite.Create(
                atlas,
                new Rect(x, y, TILE_WIDTH, TILE_HEIGHT),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect
            );
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            UnityEngine.Object.DontDestroyOnLoad(sprite);
            s_gcRoots.Add(sprite);

            cache[tileIndex] = sprite;
            return sprite;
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

        // =====================================================================
        // Slot Hooks (Backdrop behind text & portraits inside UISaveLoadSlot)
        // =====================================================================

        [HarmonyPatch(typeof(UISaveLoadSlot), nameof(UISaveLoadSlot.UpdateItem))]
        [HarmonyPostfix]
        public static void UISaveLoadSlot_UpdateItem_Postfix(UISaveLoadSlot __instance, int index, SaveDataSlotInfo info)
        {
            if (__instance == null)
                return;

            if (!Plugin.Config.EnhancedSaveWindow.Value)
            {
                HideSlotBackdrop(__instance);
                return;
            }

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
            if (obj == null)
                return;

            try
            {
                UISaveLoadSlot slotInstance = obj.GetComponent<UISaveLoadSlot>();
                if (slotInstance == null) return;

                if (!Plugin.Config.EnhancedSaveWindow.Value)
                {
                    HideSlotBackdrop(slotInstance);
                    return;
                }

                UpdateSlotBackdrop(slotInstance, itemCount, info);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[SaveSlotScreenshot] Error in OnUpdateItem_Postfix for slot {itemCount}: {ex.Message}");
            }
        }

        private static void HideSlotBackdrop(UISaveLoadSlot slotInstance)
        {
            if (slotInstance == null) return;
            GameObject targetUI = slotInstance.objSet01 != null ? slotInstance.objSet01 : slotInstance.gameObject;
            if (targetUI == null) return;
            HideBackdrop(targetUI.transform.Find(BACKDROP_OBJ_NAME));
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

            int tileIndex = ResolveTileIndex(slotNo, isS1OrTransfer, mapText);
            Sprite sprite = GetAtlasSprite(isGsd1: isS1OrTransfer, tileIndex);

            if (!IsSpriteValid(sprite))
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
            backdropObj.transform.SetAsFirstSibling();

            backdropImage.sprite = sprite;
            backdropImage.color = new Color(1f, 1f, 1f, 0.70f);
            backdropObj.SetActive(true);
        }

        private static void HideBackdrop(Transform existingBackdrop)
        {
            if (existingBackdrop == null) return;
            existingBackdrop.gameObject.SetActive(false);
        }

        private static int ResolveTileIndex(int slotNo, bool isS1OrTransfer, string mapText)
        {
            try
            {
                if (isS1OrTransfer)
                {
                    // 1. Language-independent S1 numeric village name ID
                    if (UISaveLoad1.Inst != null && UISaveLoad1.Inst.saveDataList != null &&
                        UISaveLoad1.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                        slotInfo?.data?.party_data != null)
                    {
                        var pd = slotInfo.data.party_data;
                        int nameId = VillageManager.GetVillageNameID(pd.area_no, pd.vil_no) & 0xFFFF;
                        if (s_s1NameIdToTile.TryGetValue(nameId, out int tile))
                            return tile;
                    }

                    // 2. Text-slug fallback (covers S1 transfer screen & special names like Cave of the Past)
                    string slug = BuildLocationSlug(mapText);
                    if (!string.IsNullOrEmpty(slug) && s_s1SlugToTile.TryGetValue(slug, out int slugTile))
                        return slugTile;

                    // 3. Default to Headquarters (Toran Castle)
                    return S1_HQ_TILE;
                }
                else
                {
                    // 1. Language-independent S2 numeric town SID
                    if (UISaveLoad2.Inst != null && UISaveLoad2.Inst.saveDataList != null &&
                        UISaveLoad2.Inst.saveDataList.TryGetValue(slotNo, out var slotInfo) &&
                        slotInfo?.data2?.game_data != null)
                    {
                        var gd = slotInfo.data2.game_data;
                        int sid = savedata_c.GetMachiNameSID(gd.area_no, gd.town_no);
                        if (s_s2SidToTile.TryGetValue(sid, out int tile))
                            return tile;
                    }

                    // 2. Text-slug fallback
                    string slug = BuildLocationSlug(mapText);
                    if (!string.IsNullOrEmpty(slug) && s_s2SlugToTile.TryGetValue(slug, out int slugTile))
                        return slugTile;

                    // 3. Default to Headquarters (hp_hmap_15)
                    return S2_HQ_TILE;
                }
            }
            catch
            {
                return isS1OrTransfer ? S1_HQ_TILE : S2_HQ_TILE;
            }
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
